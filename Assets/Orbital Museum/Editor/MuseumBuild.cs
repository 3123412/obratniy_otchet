using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace OrbitalMuseum
{
    public static class MuseumBuild
    {
        const string Root = "Assets/Orbital Museum";
        const string ScenePath = Root + "/Orbital Museum.unity";

        [Serializable] sealed class Palette { public Entry[] materials; }
        [Serializable] sealed class Entry { public string name; public float r,g,b,metal,rough,glow; }

        [MenuItem("Museum/Rebuild exhibition scene")]
        public static void Rebuild()
        {
            var original = SceneManager.GetSceneByPath(ScenePath);
            bool useSingle = Application.isBatchMode || (original.IsValid() && original.isLoaded && SceneManager.sceneCount==1);
            if (original.IsValid() && original.isLoaded)
            {
                if (original.isDirty)
                    throw new InvalidOperationException("Save or close Orbital Museum before rebuilding it.");
                if (!useSingle) EditorSceneManager.CloseScene(original,true);
            }
            var previous = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,useSingle?NewSceneMode.Single:NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            try
            {
                var art = AssetDatabase.LoadAssetAtPath<GameObject>(Root+"/OrbitalMuseum.fbx");
                if (!art) throw new FileNotFoundException("Missing the Blender exhibition export.");
                var museum = (GameObject)PrefabUtility.InstantiatePrefab(art,scene);
                museum.name = "Exhibition";
                PrefabUtility.UnpackPrefabInstance(museum,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
                ApplyPalette(museum);

                var parts=museum.GetComponentsInChildren<Transform>();
                Transform Part(string name) =>
                    parts.FirstOrDefault(part=>part.name==name)
                    ?? throw new InvalidOperationException("Missing exhibition object: "+name);

                var a=Part("Sputnik_1");
                var b=Part("Lunokhod_1");
                var c=Part("RD_0120");
                var archive=Part("Archive_Console");
                Part("Rover_Solar_Lid");
                Part("Guide_Drone");
                for (int i=0;i<3;i++) Part("MissionToken"+i);
                var right=Vector3.ProjectOnPlane(c.position-a.position,Vector3.up).normalized;
                var front=Vector3.ProjectOnPlane(archive.position-c.position,Vector3.up);
                front=(front-Vector3.Dot(front,right)*right).normalized;
                if (Mathf.Abs(Vector3.Distance(a.position,c.position)-11.97f)>.7f ||
                    front.sqrMagnitude<.9f)
                    throw new InvalidOperationException($"Unexpected hall coordinates: {a.position}, {b.position}, {c.position}, {archive.position}.");

                MakeLighting(museum.transform,a,b,c,right,front);
                var logic=new GameObject("Tour director");
                var serialized=new SerializedObject(logic.AddComponent<MuseumTour>());
                serialized.FindProperty("museum").objectReferenceValue=museum.transform;
                serialized.FindProperty("interfaceFont").objectReferenceValue=AssetDatabase.LoadAssetAtPath<Font>(
                    "Assets/VRTemplateAssets/Fonts/Inter/Inter-Regular.ttf");
                serialized.FindProperty("ambience").objectReferenceValue=AssetDatabase.LoadAssetAtPath<AudioClip>(Root+"/Cabin ambience.wav");
                serialized.FindProperty("panelShader").objectReferenceValue=Shader.Find("Universal Render Pipeline/Unlit")
                    ?? throw new InvalidOperationException("Missing the URP unlit shader.");
                var clips=AssetDatabase.FindAssets("t:AudioClip",new[] {Root+"/Voice"})
                    .Select(guid=>AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(guid)))
                    .OrderBy(clip=>clip.name,StringComparer.Ordinal).ToArray();
                if (clips.Length!=15)
                    throw new InvalidOperationException("Expected 15 recorded guide clips.");
                var narration=serialized.FindProperty("narration");
                narration.arraySize=clips.Length;
                for (int i=0;i<clips.Length;i++)
                    narration.GetArrayElementAtIndex(i).objectReferenceValue=clips[i];
                if (!serialized.FindProperty("interfaceFont").objectReferenceValue)
                    throw new FileNotFoundException("Missing the project’s Inter typeface.");
                serialized.ApplyModifiedPropertiesWithoutUndo();
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene,ScenePath);
                EditorBuildSettings.scenes=new[] { new EditorBuildSettingsScene(ScenePath,true) }
                    .Concat(EditorBuildSettings.scenes.Where(entry=>entry.path!=ScenePath)).ToArray();
                AssetDatabase.SaveAssets();
                Debug.Log($"Exhibition generated: {museum.GetComponentsInChildren<MeshRenderer>().Length} renderers, 3 exhibits. Layout {a.position}, {b.position}, {c.position}.");
            }
            finally
            {
                if (!useSingle)
                {
                    if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                    EditorSceneManager.CloseScene(scene,true);
                }
            }
        }

        static void ApplyPalette(GameObject museum)
        {
            const string folder = Root + "/Materials";
            if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder(Root,"Materials");
            var palette=JsonUtility.FromJson<Palette>(File.ReadAllText(Root+"/Palette.json"));
            var byName=new Dictionary<string,Material>();
            foreach (var color in palette.materials)
            {
                string path=folder+"/"+SafeName(color.name)+".mat";
                var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!mat)
                {
                    mat=new Material(Shader.Find("Universal Render Pipeline/Lit"));
                    AssetDatabase.CreateAsset(mat,path);
                }
                Color linear=new Color(color.r,color.g,color.b,1);
                mat.SetColor("_BaseColor",linear.gamma);
                mat.SetFloat("_Metallic",Mathf.Min(.64f,color.metal*.85f));
                mat.SetFloat("_Smoothness",1-color.rough);
                if (color.glow>0)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor",linear*Mathf.Min(color.glow,2.1f));
                }
                mat.enableInstancing=true;
                EditorUtility.SetDirty(mat);
                byName.Add(SafeName(color.name),mat);
            }
            foreach (var renderer in museum.GetComponentsInChildren<MeshRenderer>())
            {
                var slots=renderer.sharedMaterials;
                for (int i=0;i<slots.Length;i++)
                {
                    string key=slots[i] ? SafeName(slots[i].name) : "";
                    if (!byName.TryGetValue(key,out var replacement))
                    {
                        replacement=byName.FirstOrDefault(item=>SafeName(renderer.name).EndsWith(item.Key,StringComparison.Ordinal)).Value;
                        if (!replacement)
                            throw new InvalidOperationException($"No palette entry for {renderer.name}: {key}");
                    }
                    slots[i]=replacement;
                }
                renderer.sharedMaterials=slots;
            }
        }

        static string SafeName(string name) => new string(name.Where(char.IsLetterOrDigit).ToArray());

        static void MakeLighting(Transform museum,Transform a,Transform b,Transform c,
            Vector3 right,Vector3 front)
        {
            RenderSettings.ambientMode=AmbientMode.Trilight;
            RenderSettings.ambientSkyColor=new Color(.65f,.73f,.86f);
            RenderSettings.ambientEquatorColor=new Color(.48f,.53f,.62f);
            RenderSettings.ambientGroundColor=new Color(.29f,.30f,.35f);
            RenderSettings.ambientIntensity=1f;
            var rig=new GameObject("Gallery lighting").transform;
            var sunlight=new GameObject("Soft orbital key").AddComponent<Light>();
            sunlight.transform.SetParent(rig);
            sunlight.type=LightType.Directional;
            sunlight.transform.rotation=Quaternion.LookRotation((-front-right*.47f-Vector3.up*.83f).normalized);
            sunlight.color=new Color(.86f,.91f,1);
            sunlight.intensity=.73f;
            sunlight.shadows=LightShadows.Soft;
            foreach (var exhibit in new[] {a,b,c})
            {
                var ground=new Vector3(exhibit.position.x,0,exhibit.position.z);
                Spot("Museum warm key",ground+front*2.7f-right*1.1f+Vector3.up*5.45f,
                    ground+Vector3.up*1.65f,new Color(1,.77f,.56f),5.2f,9f,72f);
                Spot("Museum cool rim",ground-front*2.8f+right*1.6f+Vector3.up*5.4f,
                    ground+Vector3.up*1.65f,new Color(.50f,.73f,1),3.35f,8f,65f);
            }
            Transform architecture=museum.Find("Architecture");
            if (architecture)
                GameObjectUtility.SetStaticEditorFlags(architecture.gameObject,StaticEditorFlags.BatchingStatic);

            void Spot(string name,Vector3 p,Vector3 aim,Color color,float power,float reach,float angle)
            {
                var light=new GameObject(name).AddComponent<Light>();
                light.transform.SetParent(rig);
                light.transform.SetPositionAndRotation(p,Quaternion.LookRotation(aim-p,Vector3.up));
                light.type=LightType.Spot;
                light.color=color;
                light.intensity=power;
                light.range=reach;
                light.spotAngle=angle;
                light.innerSpotAngle=angle*.55f;
            }
        }

        [MenuItem("Museum/Build Windows OpenXR")]
        public static void BuildWindows()
        {
            Rebuild();
            string path=Environment.GetEnvironmentVariable("ORBITAL_MUSEUM_BUILD");
            if (string.IsNullOrEmpty(path))
                path=Path.GetFullPath("../Orbital Museum/Windows PC VR/Obratny Otschet.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var target=NamedBuildTarget.Standalone;
            var backend=PlayerSettings.GetScriptingBackend(target);
            var title=PlayerSettings.productName;
            try
            {
                PlayerSettings.SetScriptingBackend(target,ScriptingImplementation.Mono2x);
                PlayerSettings.productName="Обратный отсчёт";
                var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    target=BuildTarget.StandaloneWindows64,
                    options=BuildOptions.StrictMode,
                    locationPathName=path,
                    scenes=new[] { ScenePath }
                });
                if (report.summary.result!=BuildResult.Succeeded)
                    throw new InvalidOperationException($"Windows build: {report.summary.result}, {report.summary.totalErrors} errors.");
                Debug.Log($"MUSEUM BUILD SUCCEEDED: {report.summary.outputPath} ({report.summary.totalSize} bytes)");
            }
            finally
            {
                PlayerSettings.SetScriptingBackend(target,backend);
                PlayerSettings.productName=title;
            }
        }
    }
}
