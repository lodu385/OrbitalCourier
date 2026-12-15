using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Management;

namespace OrbitalCourier
{
    // Считаем вызовы камеры, по которым нельзя подтвердить вывод изображения в шлем
    // Для проверки в лаборатории достаточно периодических записей без отчёта по каждому глазу
    [RequireComponent(typeof(Camera))]
    public sealed class VrRenderDiagnostics : MonoBehaviour
    {
        private Camera pilot;
        private XRManagerSettings manager;
        private XRDisplaySubsystem observedDisplay;
        private string provider;
        private bool? displayFocus;
        private int left, right, mono, lastFrame, lastRendered;
        private double began, lastSample, nextSample;

        public void Begin(XRManagerSettings xrManager, string xrProvider)
        {
            pilot = GetComponent<Camera>(); manager = xrManager; provider = xrProvider;
            began = lastSample = Time.realtimeSinceStartupAsDouble;
            nextSample = began + 2;
            lastFrame = Time.frameCount; lastRendered = Time.renderedFrameCount;
            bool direct = Array.IndexOf(Environment.GetCommandLineArgs(), "-force-gfx-direct") >= 0;
            Debug.Log("VR_RENDER_CONFIG provider=" + provider + " graphics=" + SystemInfo.graphicsDeviceType
                + " gpu=" + SystemInfo.graphicsDeviceName + " multithreaded=" + SystemInfo.graphicsMultiThreaded
                + " directRequested=" + direct + " targetEye=" + pilot.stereoTargetEye);
        }

        private void Update()
        {
            if (manager == null) return;
            var display = manager.activeLoader?.GetLoadedSubsystem<XRDisplaySubsystem>();
            if (display != observedDisplay)
            {
                Unsubscribe();
                observedDisplay = display;
                displayFocus = null;
                if (display != null) display.displayFocusChanged += FocusChanged;
            }
            double now = Time.realtimeSinceStartupAsDouble;
            if (now < nextSample) return;
            Sample(now);
            nextSample = now + (now - began < 120 ? 5 : 30);
        }

        private void OnPostRender()
        {
            if (manager == null || pilot == null) return;
            switch (pilot.stereoActiveEye)
            {
                case Camera.MonoOrStereoscopicEye.Left: left++; break;
                case Camera.MonoOrStereoscopicEye.Right: right++; break;
                default: mono++; break;
            }
        }

        private void Sample(double now)
        {
            var display = observedDisplay;
            bool running = display != null && display.running;
            string metrics = "";
            if (running)
            {
                // Это число показов текущего кадра, а не общее число показанных кадров
                metrics += " currentFramePresents=" + (display.TryGetFramePresentCount(out int presents) ? presents.ToString() : "n/a");
                metrics += " dropped=" + (display.TryGetDroppedFrameCount(out int dropped) ? dropped.ToString() : "n/a");
                metrics += " refreshHz=" + (display.TryGetDisplayRefreshRate(out float hz) ? Number(hz) : "n/a");
                metrics += " appGpuMs=" + (display.TryGetAppGPUTimeLastFrame(out float gpu) ? Number(gpu * 1000) : "n/a");
            }
            Debug.Log("VR_RENDER_SAMPLE provider=" + provider + " t=" + Number(now - began)
                + " interval=" + Number(now - lastSample) + " frames=" + (Time.frameCount - lastFrame)
                + " rendered=" + (Time.renderedFrameCount - lastRendered)
                + " eyeCallbacks=" + left + "/" + right + "/" + mono
                + " stereo=" + pilot.stereoEnabled + " targetEye=" + pilot.stereoTargetEye
                + " display=" + running + " passes=" + (running ? display.GetRenderPassCount() : 0)
                + " appFocus=" + Application.isFocused + " displayFocus=" + (displayFocus?.ToString() ?? "unknown")
                + " cameraEnabled=" + pilot.isActiveAndEnabled + " cameras=" + Camera.allCamerasCount
                + " headPosition=" + pilot.transform.localPosition.ToString("F3", CultureInfo.InvariantCulture)
                + " headRotation=" + pilot.transform.localEulerAngles.ToString("F1", CultureInfo.InvariantCulture) + metrics);
            left = right = mono = 0;
            lastFrame = Time.frameCount; lastRendered = Time.renderedFrameCount; lastSample = now;
        }

        private static string Number(double value) => value.ToString("F2", CultureInfo.InvariantCulture);

        private void FocusChanged(bool focused)
        {
            displayFocus = focused;
            Debug.Log("VR_DISPLAY_FOCUS " + focused + " provider=" + provider);
        }

        private void Unsubscribe()
        {
            if (observedDisplay != null) observedDisplay.displayFocusChanged -= FocusChanged;
            observedDisplay = null;
        }

        public void End()
        {
            Unsubscribe(); manager = null; enabled = false;
        }

        private void OnDestroy() => Unsubscribe();
    }
}
