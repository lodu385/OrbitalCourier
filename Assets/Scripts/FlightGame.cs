using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OrbitalCourier
{
    public sealed class FlightGame : MonoBehaviour
    {
        private FlightSimulation simulation;
        private CampaignProgress campaign;
        private Transform routeRoot;
        private bool captureMode;
        private readonly MotionFilter motionFilter = new();
        private readonly MotionPreview motionPreview = new();
        private FuturiftRuntime futurift;
        private VestRuntime vest;
        private VrRuntime vr;
        private SpaceWorld world;
        private FlightHud hud;
        private GameObject[] objects;
        private FlightAudio sounds;
        private Vector2 look;
        private string message = "";
        private float messageTime, flash;
        private int lastSector;
        private bool resultSaved;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private bool shipCaptureActive;
#endif

        private void Awake()
        {
            Application.targetFrameRate = 90;
            bool vrCheck = Array.IndexOf(Environment.GetCommandLineArgs(), "--vr-check") >= 0;
            bool vrCheckPreview = false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            vrCheckPreview = Array.IndexOf(Environment.GetCommandLineArgs(), "--vr-check-capture") >= 0;
#endif
            if (vrCheck || vrCheckPreview)
            {
                // Переходим в тестовую сцену до создания адаптера кресла, кампании и интерфейса игры
                // Поэтому даже при запуске с аргументом --futurift кресло останется без команд
                VrCheckScene.Create(gameObject, vrCheckPreview);
                enabled = false;
                return;
            }
            world = new SpaceWorld(transform);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            var args = Environment.GetCommandLineArgs();
            captureMode = Array.IndexOf(args, "--smoke-capture") >= 0 || Array.IndexOf(args, "--ship-capture") >= 0
                || Array.IndexOf(args, "--vr-layout-capture") >= 0;
            if (captureMode) Application.runInBackground = true;
#endif
            bool hardwareCheck = Array.IndexOf(Environment.GetCommandLineArgs(), "--futurift-check") >= 0;
            futurift = FuturiftRuntime.Create(gameObject, captureMode);
            captureMode |= hardwareCheck;
            vest = VestRuntime.Create(gameObject, captureMode);
            campaign = captureMode ? new CampaignProgress() : CampaignProgress.Load();
            sounds = new FlightAudio(gameObject);
            hud = new FlightHud(transform, sounds, PrimaryAction, SecondaryAction, Quit, SelectMission);
            vr = VrRuntime.Create(gameObject, world.Camera, hud, captureMode);
            world.VrMode = vr != null;
            PrepareMission(Math.Min(campaign.CompletedCount, MissionDefinition.Count - 1));
        }

        private void Start()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            var args = Environment.GetCommandLineArgs();
            int vrLayoutIndex = Array.IndexOf(args, "--vr-layout-capture");
            if (vrLayoutIndex >= 0 && vrLayoutIndex + 1 < args.Length)
            {
                world.VrMode = true;
                hud.ConfigureVr(world.Camera, world.Camera.transform.parent);
                hud.SetLabStatus("VR: ПРОВЕРКА РАЗМЕЩЕНИЯ UI БЕЗ ШЛЕМА | FUTURIFT: ВЫКЛЮЧЕН");
                StartCoroutine(CaptureSmoke(args[vrLayoutIndex + 1]));
                return;
            }
            int shipIndex = Array.IndexOf(args, "--ship-capture");
            if (shipIndex >= 0 && shipIndex + 1 < args.Length)
            {
                shipCaptureActive = true;
                StartCoroutine(CaptureShip(args[shipIndex + 1]));
                return;
            }
            int captureIndex = Array.IndexOf(args, "--smoke-capture");
            if (captureIndex >= 0 && captureIndex + 1 < args.Length)
                StartCoroutine(CaptureSmoke(args[captureIndex + 1]));
#endif
        }

        private void Update()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (shipCaptureActive) return;
#endif
            var keyboard = Keyboard.current;
            var gamepad = Gamepad.current;
            if (vr != null && vr.Step(simulation.Mission.Phase != MissionPhase.Flying && (futurift == null || !futurift.Moving)))
                simulation.Mission.Pause();
            if (keyboard?.escapeKey.wasPressedThisFrame == true || gamepad?.startButton.wasPressedThisFrame == true || vr?.PausePressed == true)
            {
                if (simulation.Mission.Phase == MissionPhase.Flying) simulation.Mission.Pause();
                else if (simulation.Mission.Phase == MissionPhase.Paused && (vr == null || vr.Ready)) simulation.Mission.Resume();
            }
            if (simulation.Mission.Phase != MissionPhase.Flying && simulation.Mission.Phase != MissionPhase.Paused
                && keyboard?.spaceKey.wasPressedThisFrame == true) PrimaryAction();
            if ((simulation.Mission.Phase == MissionPhase.Lost || simulation.Mission.Phase == MissionPhase.Delivered)
                && keyboard?.rKey.wasPressedThisFrame == true) StartRun();

            vest?.Step(simulation.Mission.Phase, vr == null || vr.Ready, sounds.Impact);
            bool wasFlying = simulation.Mission.Phase == MissionPhase.Flying;
            Vector2 input = simulation.Mission.Phase == MissionPhase.Flying ? ReadMovement() : Vector2.zero;
            if (simulation.Mission.Phase == MissionPhase.Flying)
            {
                if (vr?.FireRay is Ray muzzle) simulation.Fire(muzzle);
                simulation.Step(input, Time.deltaTime);
                if (Mouse.current?.rightButton.isPressed == true)
                {
                    look += Mouse.current.delta.ReadValue() * .06f;
                    look.x = Mathf.Clamp(look.x, -40, 40); look.y = Mathf.Clamp(look.y, -20, 25);
                }
                else look = Vector2.MoveTowards(look, Vector2.zero, 50 * Time.deltaTime);
                if (simulation.Mission.Sector != lastSector)
                {
                    lastSector = simulation.Mission.Sector;
                    Notify(lastSector == 1 ? "ВХОД В АСТЕРОИДНОЕ ПОЛЕ" : "ФИНАЛЬНЫЙ УЧАСТОК: СТАНЦИЯ ВПЕРЕДИ", 5);
                }
                messageTime -= Time.deltaTime;
            }
            motionFilter.Tick(input, Time.unscaledDeltaTime, motionPreview);
            if (vr != null && !vr.Ready) simulation.Mission.Pause();
            if (futurift != null && futurift.Step(input, simulation.Mission.Phase, vr == null || vr.Ready)) simulation.Mission.Pause();
            if (wasFlying && simulation.Mission.Phase != MissionPhase.Flying) vest?.Stop();
            if (vr != null || futurift != null || vest != null)
                hud.SetLabStatus((vr != null ? vr.Status + "   " : "") + (futurift != null ? futurift.Status + "   " : "")
                    + (vest != null ? vest.Status : ""));
            flash = Mathf.MoveTowards(flash, 0, Time.unscaledDeltaTime * 2);
            if (!resultSaved && (simulation.Mission.Phase == MissionPhase.Delivered || simulation.Mission.Phase == MissionPhase.Lost))
            {
                if (simulation.Mission.Phase == MissionPhase.Delivered) vr?.PlayFlightFeedback(simulation.Mission);
                campaign.Record(simulation.Mission);
                if (!captureMode) campaign.Save();
                resultSaved = true;
            }
            Refresh();
        }

        private void Refresh()
        {
            var mission = simulation.Mission;
            sounds.UpdateMusic(mission.Phase);
            world.ShowProjectiles(simulation.Projectiles);
            world.UpdateView(simulation.Position, mission.Elapsed, mission.Duration, look, motionPreview.Pitch, motionPreview.Roll);
            for (int i = 0; i < objects.Length; i++)
            {
                var item = simulation.Route[i];
                float z = (float)(item.Time - mission.Elapsed) * Mission.Speed;
                bool visible = !simulation.Resolved[i] && z > -5 && z < 650;
                objects[i].SetActive(visible);
                if (!visible) continue;
                objects[i].transform.position = new Vector3(item.Position.x, item.Position.y, z);
                float rotation = (float)mission.Elapsed * (item.IsCargo ? 22 : 4);
                objects[i].transform.rotation = Quaternion.Euler(rotation * .3f + i, rotation + i * 17, i * 23);
            }
            hud.Update(mission, messageTime > 0 ? message : "", flash);
            hud.ShowMenu(mission, campaign);
            int next = simulation.NextCargo();
            Vector3? target = null;
            float seconds = 0;
            if (next >= 0)
            {
                var item = simulation.Route[next]; seconds = (float)(item.Time - mission.Elapsed);
                if (seconds < 25) target = new Vector3(item.Position.x, item.Position.y, Mathf.Max(2, seconds * Mission.Speed));
            }
            hud.ShowTarget(world.Camera, target, seconds);
        }

        private void PrimaryAction()
        {
            if (simulation.Mission.Phase == MissionPhase.Flying || vr != null && !vr.Ready) return;
            if (simulation.Mission.Phase == MissionPhase.Paused) simulation.Mission.Resume();
            else if (simulation.Mission.Phase == MissionPhase.Delivered)
            {
                int next = simulation.Mission.Definition.Index + 1;
                if (next < MissionDefinition.Count && campaign.IsUnlocked(next)) SelectMission(next);
                else PrepareMission(simulation.Mission.Definition.Index);
            }
            else StartRun();
        }

        private void SecondaryAction()
        {
            if (simulation.Mission.Phase == MissionPhase.Delivered) StartRun();
            else PrepareMission(simulation.Mission.Definition.Index);
        }

        private void SelectMission(int index)
        {
            if (!campaign.IsUnlocked(index) || simulation.Mission.Phase == MissionPhase.Flying
                || simulation.Mission.Phase == MissionPhase.Paused) return;
            PrepareMission(index);
        }

        private void PrepareMission(int index)
        {
            vr?.StopFlightFeedback();
            vest?.Stop();
            if (routeRoot)
            {
                routeRoot.gameObject.SetActive(false);
                Destroy(routeRoot.gameObject);
            }
            simulation = new FlightSimulation(MissionDefinition.Get(index));
            routeRoot = new GameObject("Mission " + (index + 1) + " route").transform;
            routeRoot.SetParent(transform, false);
            objects = new GameObject[simulation.Route.Count];
            for (int i = 0; i < objects.Length; i++) objects[i] = world.CreateObject(simulation.Route[i], routeRoot);
            simulation.PickedUp += _ =>
            {
                Notify("ПОСЫЛКА НА БОРТУ   +100", 3);
                sounds.Pickup();
                vr?.PlayFlightFeedback(simulation.Mission);
            };
            simulation.AsteroidCollision += _ => { sounds.Impact(); vest?.Impact(); };
            simulation.Hit += () =>
            {
                flash = 1;
                Notify("СТОЛКНОВЕНИЕ! БЕРЕГИТЕ КОРПУС", 3);
                if (simulation.Mission.Hull == 1) vest?.WarnHull();
            };
            look = Vector2.zero; messageTime = 0; flash = 0; resultSaved = false; lastSector = 0;
            Refresh();
        }

        private void StartRun()
        {
            vr?.StopFlightFeedback();
            simulation.Start(); look = Vector2.zero; lastSector = 0; resultSaved = false; flash = 0;
            vest?.StartEngine(vr == null || vr.Ready);
            Notify(vr != null ? "ЛЕВЫЙ КУРОК: ОГОНЬ. БЕРЕГИТЕ ПОСЫЛКИ" : "ПРОВЕРЬТЕ УПРАВЛЕНИЕ: WASD, СТРЕЛКИ, ЛЕВЫЙ СТИК", 12);
            Refresh();
        }

        private void Notify(string text, float duration) { message = text; messageTime = duration; }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused && !captureMode) simulation?.Mission.Pause();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused && !captureMode) simulation?.Mission.Pause();
        }

        private void OnDestroy() { hud?.Dispose(); sounds?.Dispose(); }

        private Vector2 ReadMovement()
        {
            Vector2 value = Vector2.zero;
            var k = Keyboard.current;
            if (k != null)
            {
                value.x = ((k.dKey.isPressed || k.rightArrowKey.isPressed) ? 1 : 0) - ((k.aKey.isPressed || k.leftArrowKey.isPressed) ? 1 : 0);
                value.y = ((k.wKey.isPressed || k.upArrowKey.isPressed) ? 1 : 0) - ((k.sKey.isPressed || k.downArrowKey.isPressed) ? 1 : 0);
            }
            if (Gamepad.current != null)
            {
                var stick = Gamepad.current.leftStick.ReadValue();
                if (stick.sqrMagnitude > value.sqrMagnitude) value = stick;
            }
            if (Joystick.current != null)
            {
                var stick = Joystick.current.stick.ReadValue();
                if (stick.magnitude > .15f && stick.sqrMagnitude > value.sqrMagnitude) value = stick;
            }
            if (vr != null && vr.Movement.sqrMagnitude > value.sqrMagnitude) value = vr.Movement;
            return Vector2.ClampMagnitude(value, 1);
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private IEnumerator CaptureShip(string path)
        {
            // Останавливаем симуляцию для осмотра геометрии без чтения и записи прогресса
            StartRun();
            yield return new WaitForSecondsRealtime(2);
            var camera = world.Camera.transform;
            var names = new[] { "forward", "left", "right", "ceiling", "floor", "rear" };
            var angles = new[] { Vector2.zero, new Vector2(-40, 25), new Vector2(40, -20),
                new Vector2(0, 80), new Vector2(0, -80), new Vector2(180, 0) };
            for (int i = 0; i < names.Length; i++)
            {
                if (i == 3)
                    foreach (var canvas in GetComponentsInChildren<Canvas>()) canvas.enabled = false;
                camera.localRotation = Quaternion.Euler(-angles[i].y, angles[i].x, 0);
                yield return new WaitForSecondsRealtime(.5f);
                ScreenCapture.CaptureScreenshot(path + "-" + names[i] + ".png");
                yield return new WaitForSecondsRealtime(.5f);
            }
            var positions = new[] { new Vector3(12, 7, 14), new Vector3(-12, 7, -15), new Vector3(10, -7, 12) };
            var exteriorNames = new[] { "exterior-front", "exterior-rear", "exterior-bottom" };
            world.Camera.fieldOfView = 42;
            for (int i = 0; i < positions.Length; i++)
            {
                camera.localPosition = positions[i];
                camera.LookAt(new Vector3(0, -.4f, -.4f));
                yield return new WaitForSecondsRealtime(.5f);
                ScreenCapture.CaptureScreenshot(path + "-" + exteriorNames[i] + ".png");
                yield return new WaitForSecondsRealtime(.5f);
            }
            Debug.Log("SHIP_CAPTURE_COMPLETE");
            Application.Quit();
        }

        private IEnumerator CaptureSmoke(string path)
        {
            yield return new WaitForSecondsRealtime(2);
            ScreenCapture.CaptureScreenshot(path + "-menu.png");
            yield return new WaitForSecondsRealtime(1);
            StartRun();
            yield return new WaitForSecondsRealtime(8);
            ScreenCapture.CaptureScreenshot(path + "-flight.png");
            yield return new WaitForSecondsRealtime(2);
            simulation.Mission.Pause();
            Refresh();
            yield return new WaitForSecondsRealtime(1);
            ScreenCapture.CaptureScreenshot(path + "-pause.png");
            yield return new WaitForSecondsRealtime(1);
            // Для снимков используем отдельную кампанию в памяти, чтобы сохранить прогресс игрока
            StartRun();
            for (int i = 0; i < Mission.MaxHull; i++)
            {
                simulation.Mission.Damage();
                simulation.Mission.Advance(Mission.Invulnerability);
            }
            Refresh();
            yield return new WaitForSecondsRealtime(1);
            ScreenCapture.CaptureScreenshot(path + "-lost.png");
            yield return new WaitForSecondsRealtime(1);
            StartRun();
            for (int i = 0; i < simulation.Mission.TotalCargo; i++) simulation.Mission.Collect(i);
            simulation.Mission.Advance(simulation.Mission.Duration);
            Refresh();
            yield return new WaitForSecondsRealtime(1);
            ScreenCapture.CaptureScreenshot(path + "-delivered.png");
            yield return new WaitForSecondsRealtime(1);
            SelectMission(1);
            yield return new WaitForSecondsRealtime(1);
            ScreenCapture.CaptureScreenshot(path + "-mission2.png");
            yield return new WaitForSecondsRealtime(1);
            // Проверяем отображение наибольшего количества грузовых ячеек и итогового экрана кампании
            for (int index = 1; index < MissionDefinition.Count - 1; index++)
            {
                var fixture = new Mission(MissionDefinition.Get(index)); fixture.Start();
                for (int cargo = 0; cargo < fixture.RequiredCargo; cargo++) fixture.Collect(cargo);
                fixture.Advance(fixture.Duration); campaign.Record(fixture);
            }
            SelectMission(MissionDefinition.Count - 1); StartRun();
            for (int i = 0; i < simulation.Mission.RequiredCargo; i++) simulation.Mission.Collect(i);
            simulation.Mission.Damage(); Refresh();
            yield return new WaitForSecondsRealtime(1);
            ScreenCapture.CaptureScreenshot(path + "-mission4-flight.png");
            yield return new WaitForSecondsRealtime(1);
            simulation.Mission.Advance(simulation.Mission.Duration);
            yield return new WaitForSecondsRealtime(1);
            ScreenCapture.CaptureScreenshot(path + "-campaign-complete.png");
            yield return new WaitForSecondsRealtime(1);
            // Для проверки звука воспроизводим столкновение на маршруте с вызовом обработчика
            // В режиме съёмки кресло и жилет отключены
            PrepareMission(0); StartRun();
            var firstRock = simulation.Route[0];
            for (int step = 0; step < 2600 && simulation.Mission.Elapsed < firstRock.Time - .3; step++)
                simulation.Step((firstRock.Position - simulation.Position) * 2, .01f);
            yield return new WaitForSecondsRealtime(.4f);
            ScreenCapture.CaptureScreenshot(path + "-impact.png");
            yield return new WaitForSecondsRealtime(1);
            if (simulation.Mission.Hull != Mission.MaxHull - 1)
                throw new InvalidOperationException("Impact capture did not collide with the authored asteroid");
            Debug.Log("SMOKE_CAPTURE_COMPLETE");
            Application.Quit();
        }
#endif
    }
}
