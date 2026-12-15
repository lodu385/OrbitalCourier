using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using UnityEngine;
using UnityEngine.InputSystem;
using Debug = UnityEngine.Debug;

namespace OrbitalCourier
{
    public sealed class FuturiftRuntime : MonoBehaviour
    {
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private FuturiftConfig config;
        private FuturiftSession session;
        private Timer worker;
        private double previousTick;
        private double nextLog;
        private bool panel = true, wasFlying, wasTracking = true, checking, armOnFlight;
        private GUIStyle label;
        private FuturiftState previousState;
        public bool Available => session != null;
        public bool Moving => session != null && (session.Snapshot.state == FuturiftState.Armed || session.Snapshot.state == FuturiftState.Returning);

        public static FuturiftRuntime Create(GameObject owner, bool captureMode)
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--futurift") < 0 || captureMode) return null;
            return owner.AddComponent<FuturiftRuntime>();
        }

        private void Awake()
        {
            try
            {
                var path = Path.Combine(Path.GetDirectoryName(Application.dataPath), "futurift.json");
                config = JsonUtility.FromJson<FuturiftConfig>(File.ReadAllText(path));
                if (config == null) throw new ArgumentException("Empty futurift.json");
                config.Validate();
                checking = Array.IndexOf(Environment.GetCommandLineArgs(), "--futurift-check") >= 0;
                armOnFlight = !checking && Array.IndexOf(Environment.GetCommandLineArgs(), "--futurift-auto") >= 0;
                if (checking && (config.host != "127.0.0.1" || config.port == 6065))
                    throw new ArgumentException("Self-check requires loopback and a non-hardware port");
                session = new FuturiftSession(config, () => new FuturiftUdp(config));
                previousTick = clock.Elapsed.TotalSeconds;
                worker = new Timer(_ =>
                {
                    // При нагрузке вызовы таймера могут совпасть, поэтому расчёт времени и работу с сеансом выполняем под одной блокировкой
                    lock (clock)
                    {
                        double now = clock.Elapsed.TotalSeconds;
                        session.Tick(now, (float)(now - previousTick)); previousTick = now;
                    }
                }, null, 100, 100);
                Debug.Log($"FUTURIFT_READY UDP {config.host}:{config.port} limits={config.pitchDegrees}/{config.rollDegrees} slew={config.degreesPerSecond} armOnFlight={armOnFlight}");
            }
            catch (Exception e) { Debug.LogError("FUTURIFT_CONFIG_ERROR " + e.Message); }
        }

        public bool Step(Vector2 input, MissionPhase phase, bool trackingReady = true)
        {
            if (session == null) return false;
            var keyboard = Keyboard.current;
            bool pause = false;
            if (keyboard?.f7Key.wasPressedThisFrame == true) panel = !panel;
            if (keyboard?.f9Key.wasPressedThisFrame == true) { Disarm("F9"); pause = true; }
            bool flying = phase == MissionPhase.Flying;
            if (wasFlying && !flying) Disarm("PAUSE_OR_RESULT");
            if (!trackingReady) { Disarm("XR_TRACKING_LOST"); pause = wasTracking; }
            wasTracking = trackingReady;
            if (armOnFlight && flying && !wasFlying)
            {
                if (!pause && Application.isFocused && trackingReady) session.Arm(clock.Elapsed.TotalSeconds);
                if (session.Snapshot.state != FuturiftState.Armed) pause = true;
            }
            else if (!armOnFlight && !flying && Application.isFocused && trackingReady && keyboard?.f8Key.wasPressedThisFrame == true)
                session.Arm(clock.Elapsed.TotalSeconds);
            wasFlying = flying;
            if (!flying)
            {
                input = Vector2.zero;
                if (!armOnFlight && Application.isFocused && trackingReady && keyboard?.leftShiftKey.isPressed == true)
                {
                    input.x = (keyboard.lKey.isPressed ? 1 : 0) - (keyboard.jKey.isPressed ? 1 : 0);
                    input.y = (keyboard.iKey.isPressed ? 1 : 0) - (keyboard.kKey.isPressed ? 1 : 0);
                }
            }
            if (checking)
            {
                double t = clock.Elapsed.TotalSeconds;
                if (t < 1) session.Arm(t);
                input = t < 1 ? Vector2.zero : t < 3 ? Vector2.right : t < 5 ? Vector2.up : Vector2.zero;
                if (t > 5) Disarm("SELF_CHECK_END");
                if (t > 8)
                { Debug.Log("FUTURIFT_CHECK_COMPLETE " + session.Snapshot.state); Application.Quit(); }
            }
            session.Input(input.x, input.y, trackingReady && (checking || Application.isFocused), clock.Elapsed.TotalSeconds);
            var state = session.Snapshot;
            if (clock.Elapsed.TotalSeconds >= nextLog)
            {
                nextLog = clock.Elapsed.TotalSeconds + 1;
                Debug.Log(FormattableString.Invariant($"FUTURIFT_POSE {state.state} pitch={state.pitch:F3} roll={state.roll:F3} packets={state.packets}"));
            }
            if (state.state != previousState)
            {
                Debug.Log($"FUTURIFT_STATE {state.state} {state.reason} packets={state.packets}");
                if (state.state == FuturiftState.Fault || state.state == FuturiftState.Returning
                    || previousState == FuturiftState.Armed && state.state == FuturiftState.Off) pause = true;
                previousState = state.state;
            }
            return pause;
        }

        public void Disarm(string reason) => session?.Disarm(reason);

        public string Status
        {
            get
            {
                if (session == null) return "FUTURIFT: ОШИБКА КОНФИГУРАЦИИ";
                var s = session.Snapshot;
                string mode = s.state == FuturiftState.Armed ? "ОТПРАВКА" : s.state == FuturiftState.Returning ? "ВОЗВРАТ В НОЛЬ"
                    : s.state == FuturiftState.Fault ? "ОШИБКА" : s.packets > 0 ? "НУЛЕВЫЕ КОМАНДЫ" : "ВЫКЛЮЧЕН";
                string controls = armOnFlight ? "СТАРТ КУРКОМ   B ПАУЗА" : "F8 ВКЛ.  F9 ВЫКЛ.";
                return $"FUTURIFT: {mode}   P {AngleText(s.pitch)}   R {AngleText(s.roll)}   {controls}";
            }
        }

        // Пишем знак угла словами в соответствии с оформлением игрового интерфейса
        private static string AngleText(float value) => (value < 0 ? "минус " : "") + Mathf.Abs(value).ToString("F1");

        private void OnGUI()
        {
            if (armOnFlight) return;
            label ??= new GUIStyle(GUI.skin.label) { fontSize = 18, wordWrap = true };
            if (!panel)
            {
                GUI.Box(new Rect(8, 8, 490, 30), "FutuRift: F7 панель   F8 включить   F9 возврат");
                return;
            }
            GUI.Box(new Rect(8, 8, Mathf.Min(760, Screen.width - 16), 160), "");
            string text = session == null ? "FutuRift: ошибка настройки. Подробности в папке Logs." : Status + "\n"
                + $"UDP {config.host}:{config.port} | Пакеты: {session.Snapshot.packets}. Приём НЕ подтверждён.\n"
                + "В меню: F8, затем удерживать левый Shift + I или K (тангаж), J или L (крен).\n"
                + "F9: плавный возврат и отключение. F7: свернуть панель.\n"
                + "Это программное управление, не аппаратная аварийная остановка.\n"
                + "Подробности в папке Logs.";
            GUI.Label(new Rect(20, 14, Mathf.Min(736, Screen.width - 40), 150), text, label);
        }

        private void OnApplicationFocus(bool focused) { if (!focused) Disarm("FOCUS_LOST"); }
        private void OnApplicationPause(bool paused) { if (paused) Disarm("APPLICATION_PAUSE"); }
        private void OnDisable() => Shutdown();
        private void OnApplicationQuit() => Shutdown();

        private void Shutdown()
        {
            if (session == null || worker == null) return;
            Disarm("EXIT");
            // Пока Unity завершает работу, фоновый поток плавно возвращает кресло в нейтральное положение
            var deadline = Stopwatch.StartNew();
            while (Moving && deadline.Elapsed.TotalSeconds < 12) Thread.Sleep(20);
            worker.Dispose(); worker = null;
            lock (clock) session.Dispose();
        }
    }
}
