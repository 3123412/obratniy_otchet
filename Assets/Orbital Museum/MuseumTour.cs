using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using CommonUsages = UnityEngine.XR.CommonUsages;
using InputDevice = UnityEngine.XR.InputDevice;
using InputDevices = UnityEngine.XR.InputDevices;

namespace OrbitalMuseum
{
    public sealed class MuseumTour : MonoBehaviour
    {
        [SerializeField] Transform museum;
        [SerializeField] Font interfaceFont;
        [SerializeField] AudioClip ambience;
        [SerializeField] Shader panelShader;
        [SerializeField] AudioClip[] narration;

        static readonly Color Ink = new Color(.028f, .039f, .054f);
        static readonly Color Slate = new Color(.082f, .115f, .152f);
        static readonly Color Ivory = new Color(1f, .94f, .82f);
        static readonly Color Muted = new Color(.66f, .72f, .76f);
        static readonly Color Amber = new Color(1f, .57f, .25f);
        static readonly Color Cyan = new Color(.23f, .80f, 1f);
        static readonly Color Success = new Color(.47f, 1f, .75f);
        const int InteractionLayer = 8;

        static readonly string[] Titles = { "Спутник-1", "Луноход-1", "РД-0120" };
        static readonly string[] Fragments = { "СИГНАЛ", "ЭНЕРГИЯ", "ТЯГА" };
        static readonly string[] StopClips = { "welcome", "sputnik", "lunokhod", "engine", "archive" };
        const int Solved = 3;
        const int Collected = 4;
        static readonly string[] Introductions =
        {
            "Первый искусственный спутник Земли передавал короткие радиосигналы. Настройте приёмник и поймайте импульс.",
            "На Луне нет розеток. Разверните крышку с солнечными батареями, зарядите аппарат и проверьте его ход.",
            "Этот двигатель работал на второй ступени «Энергии». Посмотрите на условную схему и найдите деталь, которая разгоняет поток газов."
        };
        static readonly string[] Finished =
        {
            "Сигнал принят. По радиометкам с Земли следили за полётом спутника.",
            "Ход проверен. Восемь колёс с сетчатым ободом помогали аппарату двигаться по рыхлому грунту.",
            "Сопло направляет и разгоняет поток газов. Реакция на истечение этого потока толкает ракету в противоположную сторону."
        };
        static readonly string[] Questions =
        {
            "Зачем «Спутнику» четыре антенны?",
            "Зачем «Луноходу» сетчатые колёса?",
            "Где летал РД-0120?",
            "На каких частотах был сигнал?",
            "Как «Луноход» попал на Луну?",
            "Почему тяга направлена вверх?"
        };
        static readonly string[] Answers =
        {
            "Четыре штыревые антенны снаружи сферы излучали сигнал передатчиков. Приёмники на Земле регистрировали чередующиеся импульсы.",
            "Сетка делала обод легче. Поперечные грунтозацепы цеплялись за рыхлый грунт, а колёса могли работать независимо.",
            "КБХА разработало РД-0120 для второй ступени «Энергии». «Энергия» летала в 1987 году с «Полюсом» и в 1988 году с «Бураном».",
            "Спутник передавал короткие импульсы примерно на 20 и 40 МГц. Панель показывает один из двух рабочих диапазонов.",
            "Луноход доставила станция «Луна-17». После посадки в Море Дождей аппарат съехал с платформы и начал движение по командам с Земли.",
            "Сопло направляет и разгоняет поток газов. Если газ выходит вниз, тяга направлена вверх. На стенде поток показан условно."
        };

        readonly int[] state = new int[3];
        readonly Transform[] exhibits = new Transform[3];
        readonly Transform[] tokens = new Transform[3];
        readonly Quaternion[] tokenRotations = new Quaternion[3];
        readonly Collider[] tokenColliders = new Collider[3];
        readonly Board[] stations = new Board[3];
        readonly Vector3[] viewingPoints = new Vector3[5];
        readonly List<Transform> wheels = new();
        readonly List<Transform> flow = new();
        readonly List<LineRenderer> waves = new();
        readonly Dictionary<Collider, Control> controls = new();
        readonly Dictionary<string, Material> uiMaterials = new();
        readonly Dictionary<string, AudioClip> voiceBank = new();
        Transform lid, guide, player, lens;
        Quaternion lidClosed, lidOpen, guideFacingOffset;
        Vector3 roverHome, front, right, guideTarget;
        Quaternion[] wheelHome;
        Camera view;
        XRInputSubsystem xrInput;
        LineRenderer pointer, scope, safeRoute, craterRoute;
        AudioSource cue, bed, voice;
        AudioClip blip, pickup;
        TMP_FontAsset font;
        Board welcome, archive, pause;
        TextMeshPro desktopHelp;
        Control hovered;
        bool xr, pressed, menuPressed, paused, archived;
        int tourStop;
        float heading, tilt, turnLock, roverMovement, timeline, lastPulse;

        sealed class Control
        {
            public readonly MeshRenderer Render;
            public readonly Action Action;
            public Control(MeshRenderer render, Action action)
            {
                Render = render;
                Action = action;
            }
        }

        sealed class Board
        {
            public Transform Root;
            public TextMeshPro Eyebrow, Title, Body, Status;
            public Transform Buttons;
            public string VoiceKey;
        }

        void Awake()
        {
            font = TMP_FontAsset.CreateFontAsset(interfaceFont);
            font.TryAddCharacters("«»—↑→↓✓·/°0123456789 АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдеёжзийклмнопрстуфхцчшщъыьэюя");
            foreach (var clip in narration)
                if (clip) voiceBank.Add(clip.name,clip);
            var modelParts = museum.GetComponentsInChildren<Transform>(true);
            Transform Find(string name) => Array.Find(modelParts, part => part.name == name);
            exhibits[0] = Find("Sputnik_1");
            exhibits[1] = Find("Lunokhod_1");
            exhibits[2] = Find("RD_0120");
            lid = Find("Rover_Solar_Lid");
            guide = Find("Guide_Drone");
            for (int i=0;i<tokens.Length;i++)
            {
                int id=i;
                var token=Find("MissionToken"+i);
                tokens[i]=token;
                tokenRotations[i]=token.rotation;
                token.gameObject.layer=InteractionLayer;
                var hit=token.gameObject.AddComponent<BoxCollider>();
                Vector3 scale=token.lossyScale;
                hit.size=new Vector3(.33f/Mathf.Abs(scale.x),.33f/Mathf.Abs(scale.y),.33f/Mathf.Abs(scale.z));
                tokenColliders[i]=hit;
                controls.Add(hit,new Control(null,() => Collect(id)));
                token.gameObject.SetActive(false);
            }
            var optics = Array.Find(guide.GetComponentsInChildren<MeshRenderer>(),
                renderer => renderer.name.Contains("Cyan"));
            if (optics)
            {
                var authoredForward = Vector3.ProjectOnPlane(optics.bounds.center-guide.position,Vector3.up);
                guideFacingOffset = Quaternion.Inverse(Quaternion.LookRotation(authoredForward)) * guide.rotation;
            }
            else guideFacingOffset = Quaternion.identity;
            Vector3 row = exhibits[2].position - exhibits[0].position;
            row.y = 0;
            right = row.normalized;
            Vector3 entry = Find("Archive_Console").position - exhibits[2].position;
            entry.y = 0;
            front = (entry - Vector3.Dot(entry, right) * right).normalized;
            roverHome = exhibits[1].position;
            lidOpen = lid.localRotation;
            lidClosed = lidOpen * Quaternion.AngleAxis(58f, Vector3.right);
            // Choose the closing direction from the height of the raised lid.
            Vector3 lidCenter = lid.GetComponentInChildren<Renderer>().bounds.center;
            Quaternion open = lid.localRotation;
            lid.localRotation = lidClosed;
            if (lid.GetComponentInChildren<Renderer>().bounds.center.y > lidCenter.y)
                lidClosed = open * Quaternion.AngleAxis(-58f, Vector3.right);
            lid.localRotation = lidClosed;
            foreach (Transform part in modelParts)
                if (part.name.StartsWith("Wheel_", StringComparison.Ordinal))
                    wheels.Add(part);
            wheelHome = wheels.ConvertAll(wheel => wheel.localRotation).ToArray();

            var rig = new GameObject("Visitor");
            player = rig.transform;
            var eye = new GameObject("Visitor camera", typeof(Camera), typeof(AudioListener));
            lens = eye.transform;
            lens.SetParent(player, false);
            view = eye.GetComponent<Camera>();
            view.nearClipPlane = .035f;
            view.farClipPlane = 110;
            view.fieldOfView = 63;
            view.backgroundColor = new Color(.013f,.02f,.034f);
            view.clearFlags = CameraClearFlags.SolidColor;
            eye.tag = "MainCamera";
            cue = eye.AddComponent<AudioSource>();
            cue.ignoreListenerPause = false;
            voice=eye.AddComponent<AudioSource>();
            voice.playOnAwake=false;
            voice.volume=.89f;
            bed = eye.AddComponent<AudioSource>();
            bed.clip = ambience;
            bed.loop = true;
            bed.volume = .21f;
            if (bed.clip) bed.Play();
            blip = MakeTone("Radio acquisition", .105f, 860f, 0f);
            pickup = MakeTone("Archive acquisition", .47f, 392f, 196f);
            pointer = Line("Controller pointer", Cyan, .0055f);
            pointer.positionCount = 2;
            pointer.enabled = false;

            Vector3 origin = Ground(roverHome);
            viewingPoints[0] = origin - right * 7f + front * 5.05f;
            viewingPoints[4] = origin + right * 7.1f + front * 5.22f;
            for (int i = 0; i < stations.Length; i++)
            {
                Vector3 p = Ground(exhibits[i].position);
                viewingPoints[i+1] = p + front * 4.96f + right * .32f;
                stations[i] = MakeBoard("Станция " + (i+1), p + front * 2.82f + right * 1.69f + Vector3.up*1.42f,
                    Quaternion.LookRotation(-front, Vector3.up));
                DrawStation(i);
            }
            welcome = MakeBoard("Вход", viewingPoints[0] - front*1.70f + Vector3.up*1.43f,
                Quaternion.LookRotation(-front, Vector3.up));
            DrawWelcome();
            archive = MakeBoard("Архив", viewingPoints[4] - front*1.7f + Vector3.up*1.42f, 
                Quaternion.LookRotation(-front, Vector3.up));
            DrawArchive();
            pause = MakeBoard("Пауза", Vector3.zero, Quaternion.identity, false);
            Copy(pause, "ЭКСКУРСИЯ ПРИОСТАНОВЛЕНА", "Пауза",
                "Мир, гид, таймеры и звук остановлены. Можно продолжить с этого места или начать заново.",
                "B/Y на контроллере · Esc на клавиатуре", Amber);
            Button(pause, 0, "Продолжить экскурсию", () => SetPaused(false));
            Button(pause, 1, "Начать заново", Restart);
            pause.Root.gameObject.SetActive(false);
            CreateDemonstrations();
            GoTo(0);
            guide.position = guideTarget;
        }

        void PlayVoice(string key)
        {
            if (string.IsNullOrEmpty(key) || !voiceBank.TryGetValue(key,out var clip)) return;
            voice.clip=clip;
            voice.Play();
        }

        void Update()
        {
            InputDevice head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            InputDevice hand = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            InputDevice other = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            bool headset = XRSettings.isDeviceActive;
            if (headset != xr)
            {
                xr = headset;
                xrInput = null;
                if (xr)
                {
                    var inputs = new List<XRInputSubsystem>();
                    SubsystemManager.GetSubsystems(inputs);
                    xrInput = inputs.Find(input => input.running);
                    xrInput?.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor);
                }
                if (desktopHelp) desktopHelp.gameObject.SetActive(!xr);
                TrackView(head);
                GoTo(tourStop);
            }
            TrackView(head);
            Keyboard keys = Keyboard.current;
            bool menu = Read(hand, CommonUsages.secondaryButton) || Read(other, CommonUsages.secondaryButton)
                || Read(hand, CommonUsages.menuButton) || Read(other, CommonUsages.menuButton);
            if ((menu && !menuPressed) || (keys != null && keys.escapeKey.wasPressedThisFrame))
                SetPaused(!paused);
            menuPressed = menu;
            if (!paused)
            {
                MoveVisitor(keys, hand, other);
                AnimateExhibits(Time.deltaTime);
            }
            PointAndClick(hand, other);
        }

        void TrackView(InputDevice head)
        {
            if (xr)
            {
                bool floorOrigin = xrInput?.GetTrackingOriginMode() == TrackingOriginModeFlags.Floor;
                lens.localPosition = head.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 p)
                    ? p+(floorOrigin?Vector3.zero:Vector3.up*1.65f) : Vector3.up*1.65f;
                if (head.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion q))
                    lens.localRotation = q;
                return;
            }
            lens.localPosition = Vector3.up * 1.62f;
            if (!paused && Mouse.current != null && Mouse.current.rightButton.isPressed)
            {
                Vector2 delta = Mouse.current.delta.ReadValue() * .11f;
                heading += delta.x;
                tilt = Mathf.Clamp(tilt - delta.y, -79, 79);
            }
            player.rotation = Quaternion.Euler(0,heading,0);
            lens.localRotation = Quaternion.Euler(tilt,0,0);
        }

        static bool Read(InputDevice device, InputFeatureUsage<bool> key) =>
            device.TryGetFeatureValue(key, out bool value) && value;

        void MoveVisitor(Keyboard keys, InputDevice hand, InputDevice other)
        {
            Vector2 move = Vector2.zero;
            if (xr)
            {
                other.TryGetFeatureValue(CommonUsages.primary2DAxis, out move);
                hand.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 turn);
                if (Mathf.Abs(turn.x) < .33f) turnLock = 0;
                if (Mathf.Abs(turn.x) > .72f && turnLock == 0)
                {
                    turnLock = Mathf.Sign(turn.x);
                    Vector3 eyes = lens.position;
                    player.RotateAround(new Vector3(eyes.x, player.position.y, eyes.z), Vector3.up, turnLock*30);
                    heading = player.eulerAngles.y;
                }
            }
            else if (keys != null)
            {
                move.x = (keys.dKey.isPressed ? 1 : 0) - (keys.aKey.isPressed ? 1 : 0);
                move.y = (keys.wKey.isPressed ? 1 : 0) - (keys.sKey.isPressed ? 1 : 0);
                if (keys.digit1Key.wasPressedThisFrame) GoTo(1);
                if (keys.digit2Key.wasPressedThisFrame) GoTo(2);
                if (keys.digit3Key.wasPressedThisFrame) GoTo(3);
                if (keys.digit4Key.wasPressedThisFrame) GoTo(4);
            }
            if (move.sqrMagnitude < .04f) return;
            Vector3 forward = Vector3.ProjectOnPlane(lens.forward,Vector3.up).normalized;
            Vector3 next = player.position + (forward*move.y + Vector3.Cross(Vector3.up,forward)*move.x)
                * (Time.deltaTime * (xr ? 1.22f : 2.5f));
            Vector3 origin = Ground(roverHome);
            float lateral = Mathf.Clamp(Vector3.Dot(next-origin,right),-9.08f,9.08f);
            float depth = Mathf.Clamp(Vector3.Dot(next-origin,front),-4.1f,7.77f);
            next = origin + right*lateral + front*depth;
            foreach (Transform exhibit in exhibits)
            {
                if ((Ground(exhibit.position)-next).sqrMagnitude < 3.75f) return;
            }
            player.position = next;
            for (int i=0;i<viewingPoints.Length;i++)
            {
                if (i==tourStop || (viewingPoints[i]-next).sqrMagnitude>1.05f) continue;
                SelectStop(i);
                break;
            }
        }

        void PointAndClick(InputDevice hand, InputDevice other)
        {
            Ray ray = new Ray(lens.position, lens.forward);
            bool click;
            if (xr)
            {
                if (!hand.isValid) hand = other;
                if (hand.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 p)
                    && hand.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion q))
                    ray = new Ray(player.TransformPoint(p), player.rotation*q*Vector3.forward);
                click = Read(hand, CommonUsages.triggerButton) || Read(hand, CommonUsages.primaryButton);
            }
            else
            {
                Mouse mouse = Mouse.current;
                if (mouse != null) ray = view.ScreenPointToRay(mouse.position.ReadValue());
                click = mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.leftButton.isPressed);
            }
            Control target = null;
            Vector3 end = ray.GetPoint(6);
            if (Physics.Raycast(ray, out RaycastHit hit, 12, 1<<InteractionLayer))
            {
                end = hit.point;
                controls.TryGetValue(hit.collider,out target);
                if (paused && !hit.collider.transform.IsChildOf(pause.Root)) target = null;
            }
            if (hovered != target)
            {
                if (hovered?.Render) hovered.Render.sharedMaterial = Surface(Slate);
                hovered = target;
                if (hovered?.Render) hovered.Render.sharedMaterial = Surface(new Color(.19f,.32f,.42f));
            }
            pointer.enabled = xr;
            pointer.SetPosition(0,ray.origin);
            pointer.SetPosition(1,end);
            if (click && !pressed && target!=null)
            {
                if (!paused) cue.PlayOneShot(blip,.24f);
                target.Action();
            }
            pressed = click;
        }

        void GoTo(int stop)
        {
            SelectStop(stop);
            Vector3 destination = viewingPoints[stop];
            Board board = CurrentBoard();
            Vector3 focus = stop is >0 and <4
                ? Vector3.Lerp(exhibits[stop-1].position,board.Root.position,.59f)
                : board.Root.position;
            Vector3 towards = focus-destination;
            towards.y = 0;
            player.SetPositionAndRotation(destination, Quaternion.LookRotation(towards,Vector3.up));
            heading = player.eulerAngles.y;
            tilt = 2f;
            if (xr)
                player.position -= Vector3.ProjectOnPlane(lens.position-player.position,Vector3.up);
        }

        Board CurrentBoard() => tourStop switch { 0=>welcome, 4=>archive, _=>stations[tourStop-1] };

        void SelectStop(int stop)
        {
            tourStop=stop;
            var board=CurrentBoard();
            UpdateBoardVisibility();
            guideTarget=stop is >0 and <4
                ? board.Root.position+right*.57f-front*.31f+Vector3.up*.91f
                : board.Root.position-right*1.10f-front*.25f+Vector3.up*.34f;
            if (stop==4) DrawArchive();
            PlayVoice(board.VoiceKey ?? StopClips[stop]);
        }

        void UpdateBoardVisibility()
        {
            for (int i=0;i<stations.Length;i++)
                stations[i].Root.gameObject.SetActive(!paused && tourStop==i+1);
            welcome.Root.gameObject.SetActive(!paused && tourStop==0);
            archive.Root.gameObject.SetActive(!paused && tourStop==4);
        }

        void DrawStation(int i, string feedback = null)
        {
            Board b = stations[i];
            ClearButtons(b);
            bool done = state[i]==Collected;
            bool ready = state[i]==Solved;
            string instruction = feedback ?? ((i,state[i]) switch
            {
                (_,Collected) => Finished[i],
                (0,1) => "Приёмник включён. Найдите частоту с устойчивыми короткими импульсами.",
                (1,1) => "Панель раскрыта. Зарядите аккумуляторы.",
                (1,2) => "Заряд набран. Найдите безопасный маршрут по краю кратера.",
                (2,1) => "Газы движутся вниз. Какая часть двигателя их направляет и разгоняет?",
                (2,2) => "Сопло найдено. Поток уходит вниз. В какую сторону он толкает ракету?",
                _ => Introductions[i]
            });
            if (ready) instruction="Испытание пройдено. Возьмите медальон у стенда или нажмите «Забрать жетон».";
            Copy(b, "ЭКСПЕДИЦИЯ   /   0"+(i+1), Titles[i], instruction,
                StationProgress(i), ready || done ? Success : Amber);
            b.VoiceKey=ready ? "reward_"+(i+1) : StopClips[i+1];
            if (done)
                Button(b, 0, i == 2 ? "Перейти в архив  →" : "Следующая станция  →", () => GoTo(i+2));
            else if (ready)
                Button(b,0,"Забрать жетон «"+Fragments[i]+"»",() => Collect(i));
            else if (i==0)
            {
                if (state[i]==0)
                    Button(b, 0, "Включить радиоприёмник", () =>
                    {
                        state[i]=1;
                        DrawStation(i,"Приёмник включён. Найдите частоту с устойчивыми короткими импульсами.");
                    });
                else
                {
                    Button(b, 0, "19,990 МГц", () => DrawStation(i,"Этот канал занят шумом. Проверьте другую частоту."));
                    Button(b, 1, "20,005 МГц", () => Solve(i));
                }
            }
            else if (i==1)
            {
                if (state[i]==0)
                    Button(b, 0, "Открыть солнечную панель", () =>
                    {
                        state[i]=1;
                        DrawStation(i,"Солнечные элементы под крышкой преобразуют свет в электричество. Зарядите аккумуляторы от панели.");
                    });
                else if (state[i]==1)
                    Button(b, 0, "Зарядить аккумуляторы", () =>
                    {
                        state[i]=2;
                        DrawStation(i,"Впереди кратер. На стенде два пути. Выберите маршрут, где колёса сохранят сцепление.");
                    });
                else
                {
                    Button(b,0,"Срезать через кратер",() => DrawStation(i,"Прямой спуск слишком крут. Выберите обход по краю."));
                    Button(b,1,"Обойти по ровному краю",() => { roverMovement=.001f; Solve(i); });
                }
            }
            else
            {
                if (state[i]==0)
                    Button(b, 0, "Показать принцип работы", () =>
                    {
                        state[i]=1;
                        DrawStation(i,"Газы движутся вниз. Какая часть двигателя их направляет и разгоняет?");
                    });
                else if (state[i]==1)
                {
                    Button(b, 0, "Верхняя опора", () => DrawStation(i,"Опора крепит двигатель. Посмотрите, где поток выходит наружу."));
                    Button(b, 1, "Сопло", () =>
                    {
                        state[i]=2;
                        DrawStation(i,"Сопло найдено. Поток уходит вниз. В какую сторону он толкает ракету?");
                    });
                }
                else
                {
                    Button(b,0,"Вверх, против потока",() => Solve(i));
                    Button(b,1,"Вниз, по потоку",() => DrawStation(i,"Поток выходит вниз. Тяга направлена в противоположную сторону."));
                }
            }
            Button(b, 2, "Спросить Кедра", () => DrawQuestions(b,i+1));
        }

        void DrawQuestions(Board board, int stop, int question = -1, int page = 0)
        {
            ClearButtons(board);
            Copy(board, "КЕДР  /  ВИРТУАЛЬНЫЙ ГИД", "Вопросы о музее",
                question < 0 ? "Выберите вопрос. Ответ появится здесь." : Answers[question],
                "ВОПРОСЫ   "+(page+1)+" / 2", Cyan);
            for (int i=0;i<3;i++)
            {
                int id=i+3*page;
                Button(board,i,Questions[id],() => DrawQuestions(board,stop,id,page));
            }
            Button(board,3,page==0 ? "Ещё вопросы  →" : "←  Первые вопросы",() => DrawQuestions(board,stop,-1,1-page));
            AddControl(board.Buttons,new Vector3(.596f,-.548f,-.079f),new Vector3(.31f,.082f,.032f),"Назад",.038f,() =>
            {
                if (stop==0) DrawWelcome();
                else if (stop==4) DrawArchive();
                else DrawStation(stop-1);
            });
            board.VoiceKey=question < 0 ? StopClips[stop] : "answer_"+(question+1);
            if(question>=0) PlayVoice(board.VoiceKey);
        }

        void DrawWelcome()
        {
            ClearButtons(welcome);
            welcome.VoiceKey=StopClips[0];
            Copy(welcome,"МУЗЕЙ КОСМОНАВТИКИ","Обратный отсчёт",
                "Пройдите три испытания, заберите три жетона и внесите их в архив. Гид Кедр подскажет на каждой станции.",
                "·  СИГНАЛ    ·  ЭНЕРГИЯ    ·  ТЯГА",Amber);
            Button(welcome,0,"Начать экспедицию  →",() => GoTo(1));
            Button(welcome,1,"Задать вопрос Кедру",() => DrawQuestions(welcome,0));
        }

        void Solve(int i)
        {
            if (state[i]>=Solved) return;
            state[i]=Solved;
            DrawStation(i);
            PlayVoice(stations[i].VoiceKey);
        }

        void Collect(int i)
        {
            if (state[i]!=Solved) return;
            state[i] = Collected;
            cue.PlayOneShot(pickup,.28f);
            DrawStation(i);
            for (int j=0;j<stations.Length;j++)
                if (stations[j].Title.text==Titles[j]) stations[j].Status.text=StationProgress(j);
            DrawArchive();
        }

        int CompletedCount() => Array.FindAll(state,value=>value==Collected).Length;
        string Score() => CompletedCount() + " / 3";
        string StationProgress(int i) => (state[i]==Collected ? "✓  "+Fragments[i]+"  /  " : "ЖЕТОНЫ  ")+Score();

        void DrawArchive()
        {
            if (archive==null) return;
            ClearButtons(archive);
            if (archived)
            {
                archive.VoiceKey="finished";
                Copy(archive,"МАРШРУТ ЗАВЕРШЁН  /  "+Score(),"Архив собран",
                    "Сигнал, энергия и тяга. Три записи сохранены. Вы прошли путь от первого сигнала с орбиты до запуска «Энергии».",
                    "✓  СИГНАЛ   ✓  ЭНЕРГИЯ   ✓  ТЯГА",Success);
                Button(archive,0,"Начать экскурсию заново",Restart);
            }
            else
            {
                archive.VoiceKey="archive";
                string inventory = "";
                for (int i=0;i<state.Length;i++)
                    inventory += (i==0 ? "" : "     ") + (state[i]==Collected ? "✓ " : "· ") + Fragments[i];
                int missing=Array.FindIndex(state,x=>x!=Collected);
                Copy(archive,"КОНЕЦ МАРШРУТА  /  "+Score(),"Архив полёта",
                    missing<0 ? "Все три записи на месте. Подтвердите сбор, чтобы завершить экскурсию."
                        : "Завершите оставшиеся задания у экспонатов, затем подтвердите сбор.",
                    inventory,Amber);
                if (missing<0)
                    Button(archive,0,"Внести жетоны в архив",() =>
                    {
                        archived=true;
                        cue.PlayOneShot(pickup,.33f);
                        DrawArchive();
                        PlayVoice(archive.VoiceKey);
                    });
                else
                    Button(archive,0,"Вернуться: "+Titles[missing],() => GoTo(missing+1));
                Button(archive,2,"Спросить Кедра",() => DrawQuestions(archive,4));
            }
        }

        void SetPaused(bool value)
        {
            paused=value;
            Time.timeScale=value ? 0 : 1;
            AudioListener.pause=value;
            pause.Root.gameObject.SetActive(value);
            UpdateBoardVisibility();
            if (!value) return;
            Vector3 towards=Vector3.ProjectOnPlane(lens.forward,Vector3.up).normalized;
            if (towards.sqrMagnitude<.1f) towards=player.forward;
            pause.Root.SetPositionAndRotation(lens.position+towards*1.72f-Vector3.up*.12f,
                Quaternion.LookRotation(towards,Vector3.up));
            Physics.SyncTransforms();
        }

        void Restart()
        {
            Time.timeScale=1;
            AudioListener.pause=false;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        void OnDestroy()
        {
            if (paused)
            {
                Time.timeScale=1;
                AudioListener.pause=false;
            }
        }

        void CreateDemonstrations()
        {
            for (int i=0;i<3;i++)
            {
                var line=Line("Sputnik · radio wave",Cyan,.014f);
                line.loop=true;
                line.positionCount=68;
                line.enabled=false;
                waves.Add(line);
            }
            scope=Line("Receiver · oscilloscope",Cyan,.006f);
            scope.positionCount=96;
            scope.enabled=false;
            Vector3 terrain=Ground(roverHome)+Vector3.up*.65f;
            safeRoute=Line("Lunar route · around the crater",Cyan,.023f);
            safeRoute.positionCount=4;
            safeRoute.SetPositions(new[] { terrain+front*.30f,terrain+front*.66f+right*.29f,
                terrain+front*1.12f+right*.53f,terrain+front*1.52f+right*.47f });
            safeRoute.enabled=false;
            craterRoute=Line("Lunar route · over the crater",Amber,.023f);
            craterRoute.positionCount=3;
            craterRoute.SetPositions(new[] { terrain+front*.30f,terrain+front*.83f-right*.52f,
                terrain+front*1.51f-right*.71f });
            craterRoute.enabled=false;
            for (int i=0;i<18;i++)
            {
                GameObject dot=GameObject.CreatePrimitive(PrimitiveType.Sphere);
                dot.name="Flow tracer";
                Destroy(dot.GetComponent<Collider>());
                dot.transform.localScale=Vector3.one*(i<9?.074f:.085f);
                dot.GetComponent<MeshRenderer>().sharedMaterial=Surface(i<9?Cyan:Amber);
                dot.SetActive(false);
                flow.Add(dot.transform);
            }
            desktopHelp=Text("Desktop controls",lens,new Vector3(0,-.254f,.49f),.043f,.69f,.016f,Muted);
            desktopHelp.alignment=TextAlignmentOptions.Center;
            desktopHelp.text="WASD  ·  ПКМ осмотр  ·  ЛКМ выбор  ·  1–4 станции  ·  Esc пауза";
            desktopHelp.gameObject.SetActive(!XRSettings.isDeviceActive);
        }

        void AnimateExhibits(float dt)
        {
            timeline+=dt;
            bed.volume=Mathf.MoveTowards(bed.volume,voice.isPlaying ? .08f : .21f,dt*.8f);
            UpdateTokens();
            guide.position=Vector3.MoveTowards(guide.position,guideTarget+Vector3.up*(Mathf.Sin(timeline*2)*.07f),dt*2.7f);
            Vector3 look=lens.position-guide.position;
            look.y=0;
            if (look.sqrMagnitude>.0001f)
                guide.rotation=Quaternion.RotateTowards(guide.rotation,Quaternion.LookRotation(look)*guideFacingOffset,dt*110f);
            for (int i=0;i<waves.Count;i++)
            {
                var wave=waves[i];
                wave.enabled=state[0]>=Solved;
                if (!wave.enabled) continue;
                float phase=Mathf.Repeat(timeline*.58f-i/3f,1);
                float radius=.77f+phase*1.67f;
                float height=exhibits[0].position.y+.22f*Mathf.Sin(phase*Mathf.PI);
                wave.widthMultiplier=Mathf.Lerp(1.7f,.28f,phase);
                for (int j=0;j<wave.positionCount;j++)
                {
                    float a=2*Mathf.PI*j/wave.positionCount;
                    wave.SetPosition(j,new Vector3(exhibits[0].position.x+radius*Mathf.Cos(a),height,
                        exhibits[0].position.z+radius*Mathf.Sin(a)));
                }
            }
            scope.enabled=state[0]>=Solved && tourStop==1;
            if (scope.enabled)
            {
                for (int i=0;i<scope.positionCount;i++)
                {
                    float p=i/(scope.positionCount-1f);
                    float envelope=Mathf.Sin(p*22-timeline*4)>.37f?.022f:.0025f;
                    scope.SetPosition(i,stations[0].Root.TransformPoint(new Vector3(
                        -.77f+p*1.53f,.075f+Mathf.Sin(p*280f-timeline*18f)*envelope,-.075f)));
                }
                if (!voice.isPlaying && timeline-lastPulse>1.3f && Vector3.Distance(lens.position,exhibits[0].position)<6)
                {
                    cue.PlayOneShot(blip,.12f);
                    lastPulse=timeline;
                }
            }
            if (state[1]>0)
                lid.localRotation=Quaternion.RotateTowards(lid.localRotation,lidOpen,dt*34);
            safeRoute.enabled=tourStop==2 && state[1]>=2;
            craterRoute.enabled=tourStop==2 && state[1]==2;
            if (roverMovement>0 && roverMovement<3)
            {
                roverMovement=Mathf.Min(3,roverMovement+dt);
                float offset=Mathf.Sin(roverMovement*Mathf.PI/3)*.52f;
                exhibits[1].position=roverHome+front*offset*.73f-right*offset*.68f;
                for (int i=0;i<wheels.Count;i++)
                    wheels[i].localRotation=wheelHome[i]*Quaternion.AngleAxis(offset*175f,Vector3.right);
            }
            for (int i=0;i<flow.Count;i++)
            {
                var dot=flow[i];
                dot.gameObject.SetActive(state[2]>0);
                if (state[2]==0) continue;
                float p=Mathf.Repeat(timeline*.53f+i/9f,1);
                Vector3 column=exhibits[2].position+front*1.02f+right*.91f;
                dot.position=i<9
                    ? column + right*(.45f-.50f*p) + Vector3.up*(3.74f-.98f*p)
                    : column + right*(.04f+.40f*p*p)+Vector3.up*(2.70f-2.27f*p);
            }
        }

        void UpdateTokens()
        {
            for (int i=0;i<tokens.Length;i++)
            {
                bool claim=tourStop==i+1 && state[i]==Solved;
                bool display=tourStop==4 && state[i]==Collected && archive.Title.text!="Вопросы о музее";
                tokens[i].gameObject.SetActive(claim || display);
                tokenColliders[i].enabled=claim;
                if (claim)
                {
                    tokens[i].position=stations[i].Root.TransformPoint(new Vector3(-1.18f,-.25f,-.11f))
                        +Vector3.up*(Mathf.Sin(timeline*3.1f)*.047f);
                    tokens[i].localScale=Vector3.one*1.5f;
                    tokens[i].rotation=Quaternion.AngleAxis(Mathf.Sin(timeline*1.65f)*45,Vector3.up)*tokenRotations[i];
                }
                else if (display)
                {
                    tokens[i].position=archive.Root.TransformPoint(new Vector3((i-1)*.39f,-.393f,-.151f));
                    tokens[i].localScale=Vector3.one*.64f;
                    tokens[i].rotation=tokenRotations[i];
                }
            }
        }

        Board MakeBoard(string name, Vector3 position, Quaternion rotation, bool showPause = true)
        {
            var root=new GameObject(name).transform;
            root.SetPositionAndRotation(position,rotation);
            Box("Panel",root,Vector3.zero,new Vector3(1.82f,1.27f,.10f),Ink);
            Box("Top rule",root,new Vector3(0,.622f,-.062f),new Vector3(1.82f,.014f,.02f),Amber);
            if (showPause)
                AddControl(root,new Vector3(.66f,.523f,-.079f),new Vector3(.28f,.092f,.032f),
                    "Пауза",.036f,() => SetPaused(true));
            var buttons=new GameObject("Controls").transform;
            buttons.SetParent(root,false);
            var board=new Board
            {
                Root=root, Buttons=buttons,
                Eyebrow=Text("Section",root,new Vector3(0,.525f,-.059f),.123f,1.61f,.042f,Amber),
                Title=Text("Heading",root,new Vector3(0,.415f,-.060f),.141f,1.61f,.076f,Ivory),
                Body=Text("Guide text",root,new Vector3(0,.224f,-.060f),.209f,1.61f,.048f,Ivory),
                Status=Text("Progress",root,new Vector3(0,-.544f,-.062f),.103f,1.61f,.036f,Amber)
            };
            if (showPause)
                AddControl(root,new Vector3(.336f,.523f,-.079f),new Vector3(.294f,.092f,.032f),
                    "Слушать",.036f,() => PlayVoice(board.VoiceKey));
            return board;
        }

        static void Copy(Board board,string eyebrow,string title,string body,string status,Color tint)
        {
            board.Eyebrow.text=eyebrow;
            board.Title.text=title;
            board.Body.text=body;
            board.Status.text=status;
            board.Status.color=tint;
        }

        void ClearButtons(Board board)
        {
            foreach (Transform t in board.Buttons)
            {
                var box=t.GetComponent<Collider>();
                if (box) controls.Remove(box);
                t.gameObject.SetActive(false);
                Destroy(t.gameObject);
            }
        }

        void Button(Board board,int row,string caption,Action action)
        {
            AddControl(board.Buttons,new Vector3(0,.030f-row*.129f,-.078f),
                new Vector3(1.60f,.109f,.032f),caption,.043f,action);
        }

        void AddControl(Transform parent,Vector3 position,Vector3 size,string caption,float textSize,Action action)
        {
            var tile=Box("Выбор",parent,position,size,Slate,true);
            controls.Add(tile.GetComponent<Collider>(),new Control(tile.GetComponent<MeshRenderer>(),action));
            float margin=size.x>.5f?.12f:.052f;
            var text=Text("Label",parent,position,size.y,size.x-margin,textSize,Ivory);
            text.transform.SetParent(tile.transform,true);
            text.transform.position=tile.transform.position-tile.transform.forward*.020f;
            text.text=caption;
        }

        TextMeshPro Text(string name,Transform parent,Vector3 at,float height,float width,float size,Color color)
        {
            var go=new GameObject(name,typeof(RectTransform));
            go.transform.SetParent(parent,false);
            go.transform.localPosition=at;
            var label=go.AddComponent<TextMeshPro>();
            label.font=font;
            label.fontSize=size*10;
            label.color=color;
            label.rectTransform.sizeDelta=new Vector2(width,height);
            label.alignment=TextAlignmentOptions.MidlineLeft;
            label.textWrappingMode=TextWrappingModes.Normal;
            label.richText=false;
            return label;
        }

        GameObject Box(string name,Transform parent,Vector3 at,Vector3 dimensions,Color color,bool interact=false)
        {
            var box=GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name=name;
            box.transform.SetParent(parent,false);
            box.transform.localPosition=at;
            box.transform.localScale=dimensions;
            if (interact) box.layer=InteractionLayer;
            else Destroy(box.GetComponent<Collider>());
            box.GetComponent<MeshRenderer>().sharedMaterial=Surface(color);
            return box;
        }

        Material Surface(Color color)
        {
            string key=ColorUtility.ToHtmlStringRGBA(color);
            if (uiMaterials.TryGetValue(key,out Material result)) return result;
            result=new Material(panelShader);
            result.color=color;
            uiMaterials.Add(key,result);
            return result;
        }

        LineRenderer Line(string name,Color color,float width)
        {
            var line=new GameObject(name).AddComponent<LineRenderer>();
            line.sharedMaterial=Surface(color);
            line.startWidth=width;
            line.endWidth=width;
            line.numCapVertices=2;
            line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            return line;
        }

        static Vector3 Ground(Vector3 p) => new Vector3(p.x,0,p.z);

        static AudioClip MakeTone(string name,float seconds,float hz,float interval)
        {
            const int sampleRate=24000;
            var signal=new float[Mathf.CeilToInt(seconds*sampleRate)];
            for (int i=0;i<signal.Length;i++)
            {
                float t=i/(float)sampleRate;
                float blend=Mathf.Max(0,1-t/seconds);
                float phase=t*(hz+(t>seconds*.37f?interval:0));
                signal[i]=Mathf.Sin(phase*2*Mathf.PI)*Mathf.Min(1,t*280f)*blend*.31f;
            }
            var clip=AudioClip.Create(name,signal.Length,1,sampleRate,false);
            clip.SetData(signal,0);
            return clip;
        }
    }
}
