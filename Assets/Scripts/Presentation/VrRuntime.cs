using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;
using UnityEngine.XR.Management;

namespace OrbitalCourier
{
    public sealed class VrRuntime : MonoBehaviour
    {
        private Camera pilot;
        private Transform origin;
        private FlightHud hud;
        private XRManagerSettings manager;
        private TrackedPoseDriver driver;
        private VrRenderDiagnostics diagnostics;
        private VrControllers controllers;
        private Coroutine flightFeedback;
        private bool started, centered, previouslyTracked, subsystemsStarted;
        private bool loaderNeedsRelease, shutDown;
        private bool previousRunInBackground;
        private string provider;
        private int attempts;
        public bool Ready { get; private set; }
        public Vector2 Movement => controllers?.Movement ?? Vector2.zero;
        public Ray? FireRay => Ready ? controllers?.FireRay : null;
        public bool PausePressed => controllers?.PausePressed == true;
        public string ControllerStatus => controllers?.Status ?? "КОНТРОЛЛЕРЫ: ОЖИДАНИЕ";
        public string Status { get; private set; } = "VR: ПОДКЛЮЧЕНИЕ ШЛЕМА";

        public static VrRuntime Create(GameObject owner, Camera camera, FlightHud hud, bool capture)
        {
            var args = Environment.GetCommandLineArgs();
            if (capture || (Array.IndexOf(args, "--vr") < 0 && Array.IndexOf(args, "--vr-check") < 0)) return null;
            var instance = owner.AddComponent<VrRuntime>();
            instance.pilot = camera; instance.hud = hud;
            instance.previousRunInBackground = Application.runInBackground;
            // При открытии Link на компьютере корутина подключения должна продолжать работу
            // При потере фокуса FlightGame приостанавливает полёт, а FuturiftRuntime отключает движение кресла
            Application.runInBackground = true;
            // Настраиваем камеру и интерфейс в пространстве сцены до первого кадра XR, даже если Link уже запущен
            // Так меню попадёт в изображение для шлема
            instance.PrepareCamera();
            return instance;
        }

        private void PrepareCamera()
        {
            pilot.stereoTargetEye = StereoTargetEyeMask.Both;
            origin = new GameObject("Seated XR origin").transform;
            origin.SetParent(pilot.transform.parent, false);
            pilot.transform.SetParent(origin, false);
            driver = pilot.gameObject.AddComponent<TrackedPoseDriver>();
            driver.enabled = false;
            driver.positionInput = new InputActionProperty(new InputAction("Head position", binding: "<XRHMD>/centerEyePosition"));
            driver.rotationInput = new InputActionProperty(new InputAction("Head rotation", binding: "<XRHMD>/centerEyeRotation"));
            driver.trackingStateInput = new InputActionProperty(new InputAction("Head tracking", binding: "<XRHMD>/trackingState"));
            driver.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
            driver.enabled = true;
            hud?.ConfigureVr(pilot, origin.parent);
            controllers = new VrControllers(origin, hud);
            diagnostics = pilot.gameObject.AddComponent<VrRenderDiagnostics>();
            Debug.Log("VR_CAMERA_PREPARED targetEye=" + pilot.stereoTargetEye + " worldSpaceHud=" + (hud != null));
        }

        private IEnumerator Start()
        {
            // Перед ручным запуском XR ждём окончания первого вызова Start и настройки графики
            yield return null;
            manager = XRGeneralSettings.Instance?.Manager;
            if (manager == null || manager.activeLoaders.Count == 0)
            { Fail("XR loader missing from build"); yield break; }
            provider = manager.activeLoaders[0].GetType().Name.Replace("Loader", "");
            diagnostics.Begin(manager, provider);
            Debug.Log("VR_BUILD " + Application.version + " provider=" + provider);
            yield return VrStartup.InitializeWhenAvailable(InitializeLoader,
                () => manager.activeLoader != null && subsystemsStarted,
                () =>
                {
                    ReleaseLoaders();
                    Status = "VR: ШЛЕМ ПОКА НЕДОСТУПЕН. ОТКРОЙТЕ QUEST LINK, ИГРА ПОДКЛЮЧИТСЯ САМА";
                    Debug.LogWarning("VR_LOADER_UNAVAILABLE provider=" + provider + " retryInSeconds=5");
                }, () => Time.realtimeSinceStartupAsDouble);
            var display = manager.activeLoader.GetLoadedSubsystem<XRDisplaySubsystem>();
            if (display == null) { ReleaseLoaders(); Fail("XR display subsystem missing"); yield break; }
            // OpenXR запускает дисплей после получения асинхронного события XrReady
            // После успешного вызова StartSubsystems значение display.running ещё может быть ложным
            Status = "VR: ОЖИДАНИЕ ШЛЕМА. НАДЕНЬТЕ QUEST И ОТКРОЙТЕ LINK";
            Debug.Log("VR_WAITING_FOR_DISPLAY provider=" + provider);
            yield return VrStartup.WaitForDisplay(
                () => manager.activeLoader?.GetLoadedSubsystem<XRDisplaySubsystem>()?.running == true,
                () => Time.realtimeSinceStartupAsDouble,
                () =>
                {
                    Status = "VR: ОЖИДАНИЕ ПРОДОЛЖАЕТСЯ. ПРОВЕРЬТЕ LINK И НАДЕНЬТЕ ШЛЕМ";
                    Debug.LogWarning("VR_DISPLAY_WAIT_LONG provider=" + provider + ": still waiting for initialized display; check Link and headset presence");
                });
            Debug.Log("VR_DISPLAY_RUNNING provider=" + provider);
            var input = manager.activeLoader.GetLoadedSubsystem<XRInputSubsystem>();
            input?.TrySetTrackingOriginMode(TrackingOriginModeFlags.Device);
            started = true;
            Debug.Log("VR_STARTED provider=" + provider + " loader=" + manager.activeLoader.name);
        }

        private IEnumerator InitializeLoader()
        {
            Debug.Log("VR_LOADER_ATTEMPT " + ++attempts + " provider=" + provider);
            Status = "VR: ПОДКЛЮЧЕНИЕ ШЛЕМА, ПОПЫТКА " + attempts;
            loaderNeedsRelease = true;
            yield return manager.InitializeLoader();
            // XRManagerSettings.StartSubsystems не возвращает результат запуска загрузчика
            // Проверяем, произошла ли ошибка или дисплей ещё запускается асинхронно
            if (manager.activeLoader != null) subsystemsStarted = manager.activeLoader.Start();
            if (manager.activeLoader != null && !subsystemsStarted)
                Debug.LogWarning("VR_START_REJECTED provider=" + provider);
        }

        private void ReleaseLoaders()
        {
            subsystemsStarted = false;
            if (manager == null || !loaderNeedsRelease) return;
            loaderNeedsRelease = false;
            if (manager.isInitializationComplete) manager.DeinitializeLoader();
            else
                // Если все загрузчики завершились с ошибкой, isInitializationComplete остаётся ложным
                // Перед повторной попыткой или выходом освобождаем подсистемы, которые успели создаться
                foreach (var loader in manager.activeLoaders) loader?.Deinitialize();
        }

        public bool Step(bool allowRecenter)
        {
            if (!started) return false;
            var head = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(XRNode.Head);
            var display = manager.activeLoader?.GetLoadedSubsystem<XRDisplaySubsystem>();
            Ready = display != null && display.running && head.isValid
                && head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out bool tracked) && tracked;
            if (head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.userPresence, out bool present)) Ready &= present;
            controllers?.Sample(Ready);
            if (Ready && (!centered || allowRecenter && (Keyboard.current?.f6Key.wasPressedThisFrame == true || controllers?.RecenterPressed == true)))
            {
                if (head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.centerEyePosition, out Vector3 position)
                    && head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.centerEyeRotation, out Quaternion rotation))
                {
                    origin.localRotation = Quaternion.Euler(0, -rotation.eulerAngles.y, 0);
                    origin.localPosition = -(origin.localRotation * position);
                    centered = true; Debug.Log("VR_SEATED_RECENTER");
                }
                else Ready = false;
            }
            Ready &= centered;
            controllers?.Present(Ready);
            bool lost = previouslyTracked && !Ready;
            if (lost) StopFlightFeedback();
            if (previouslyTracked != Ready)
                Debug.Log("VR_TRACKING " + Ready + " headset=" + head.name + " provider=" + provider);
            previouslyTracked = Ready;
            Status = Ready ? "VR: " + provider.ToUpperInvariant() + " | " + ControllerStatus : "VR: НЕТ ТРЕКИНГА. НАДЕНЬТЕ ШЛЕМ";
            return lost;
        }

        public void PlayFlightFeedback(Mission mission)
        {
            StopFlightFeedback();
            if (Ready && Application.isFocused)
                flightFeedback = StartCoroutine(PlayPulsePair(mission));
        }

        private IEnumerator PlayPulsePair(Mission mission)
        {
            var phase = mission.Phase;
            bool delivery = phase == MissionPhase.Delivered;
            if (delivery) controllers.DeliveryPulse(false);
            else controllers.CargoPulse();
            yield return new WaitForSecondsRealtime(delivery ? .16f : .12f);
            if (mission.Phase == phase && Ready && Application.isFocused)
            {
                if (delivery) controllers.DeliveryPulse(true);
                else controllers.CargoPulse();
            }
            flightFeedback = null;
        }

        public void StopFlightFeedback()
        {
            if (flightFeedback != null) StopCoroutine(flightFeedback);
            flightFeedback = null;
        }

        private void OnApplicationFocus(bool focused) { if (!focused) StopFlightFeedback(); }
        private void OnApplicationPause(bool paused) { if (paused) StopFlightFeedback(); }

        private void Fail(string message)
        {
            Status = "VR: ОШИБКА СБОРКИ. СОХРАНИТЕ ЖУРНАЛ ИЗ ПАПКИ LOGS";
            Debug.LogError("VR_CONFIGURATION_ERROR " + message);
        }

        // К моменту вызова OnDestroy Unity уже может уничтожить нативные подсистемы XR
        // Освобождаем их при выходе из приложения, пока они ещё доступны
        // При выгрузке сцены используем тот же метод с защитой от повторного освобождения
        private void OnApplicationQuit() => Shutdown();
        private void OnDestroy() => Shutdown();

        private void Shutdown()
        {
            if (shutDown) return;
            shutDown = true;
            StopAllCoroutines();
            Ready = false; started = false;
            controllers?.Dispose(); controllers = null;
            if (diagnostics != null) diagnostics.End();
            if (driver != null)
            {
                driver.enabled = false;
                driver.positionInput.action?.Dispose(); driver.rotationInput.action?.Dispose(); driver.trackingStateInput.action?.Dispose();
            }
            ReleaseLoaders();
            Application.runInBackground = previousRunInBackground;
            Debug.Log("VR_SHUTDOWN_COMPLETE");
        }
    }
}
