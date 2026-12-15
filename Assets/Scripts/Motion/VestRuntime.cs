using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OrbitalCourier
{
    public sealed class VestRuntime : MonoBehaviour
    {
        private BhapticsClient client;
        private VestFeedback feedback;
        private bool connected;
        private string error;
        private long sent;
        public string Status => client?.Connected == true ? "ЖИЛЕТ: ГОТОВ"
            : "ЖИЛЕТ: ОЖИДАНИЕ BHAPTICS PLAYER";

        public static VestRuntime Create(GameObject owner, bool capture)
        {
            if (capture || Array.IndexOf(Environment.GetCommandLineArgs(), "--vest") < 0) return null;
            return owner.AddComponent<VestRuntime>();
        }

        private void Awake()
        {
            client = new BhapticsClient(); feedback = new VestFeedback(client);
            Debug.Log("VEST_START backend=bHapticsPlayerCompatibility intensity=20 durationMs=180");
        }

        public void Step(MissionPhase phase, bool trackingReady, Action testSound)
        {
            bool available = Application.isFocused && trackingReady;
            feedback?.SetActive(available && phase == MissionPhase.Flying);
            feedback?.Tick(Time.realtimeSinceStartupAsDouble);
            if (Keyboard.current?.f5Key.wasPressedThisFrame == true && available
                && (phase == MissionPhase.Ready || phase == MissionPhase.Paused))
            {
                testSound();
                bool accepted = feedback.Test(Time.realtimeSinceStartupAsDouble, true);
                Debug.Log("VEST_TEST accepted=" + accepted);
            }
            if (client.Connected != connected)
            { connected = client.Connected; Debug.Log("VEST_CONNECTED " + connected); }
            if (client.Sent != sent)
            { sent = client.Sent; Debug.Log("VEST_PULSE_SENT count=" + sent); }
            if (client.LastError != error)
            { error = client.LastError; if (error != null) Debug.LogWarning("VEST_CONNECTION " + error); }
        }

        public void Impact()
        {
            if (feedback?.Impact(Time.realtimeSinceStartupAsDouble) == true)
                Debug.Log("VEST_IMPACT_REQUEST");
        }

        public void StartEngine(bool trackingReady)
        {
            feedback?.SetActive(Application.isFocused && trackingReady);
            feedback?.StartEngine(Time.realtimeSinceStartupAsDouble);
        }

        public void WarnHull() => feedback?.WarnHull(Time.realtimeSinceStartupAsDouble);

        public void Stop() => feedback?.Stop();
        private void OnApplicationFocus(bool focused) { if (!focused) Stop(); }
        private void OnApplicationPause(bool paused) { if (paused) Stop(); }
        private void OnDisable() => Shutdown();
        private void OnApplicationQuit() => Shutdown();
        private void Shutdown() { feedback?.Dispose(); feedback = null; }
    }
}
