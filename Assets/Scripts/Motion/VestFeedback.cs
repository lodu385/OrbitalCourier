using System;

namespace OrbitalCourier
{
    public sealed class VestFeedback : IDisposable
    {
        private readonly IVestOutput output;
        private bool active, disposed;
        private double nextPulse;
        private static readonly VestPulse[] Engine = { VestPulse.EngineLow, VestPulse.EngineMedium, VestPulse.EngineHigh };
        private static readonly VestPulse[] Warning = { VestPulse.HullWarning, VestPulse.HullWarning, VestPulse.HullWarning };
        private VestPulse[] sequence;
        private int step;
        private double nextStep;

        public VestFeedback(IVestOutput output) => this.output = output;

        public void SetActive(bool value)
        {
            if (disposed) return;
            if (active && !value) Stop();
            active = value;
        }

        public bool Impact(double now) => active && Pulse(now);
        public bool Test(double now, bool allowed) => !active && allowed && Pulse(now);

        public void StartEngine(double now)
        {
            if (!active || disposed || !output.Connected) return;
            sequence = Engine;
            step = 0;
            nextStep = now;
            Tick(now);
        }

        public void WarnHull(double now)
        {
            if (!active || disposed || !output.Connected) return;
            sequence = Warning;
            step = 0;
            nextStep = now + .30; // Оставляем промежуток после удара по корпусу
        }

        public void Tick(double now)
        {
            if (sequence == null) return;
            if (!output.Connected) { sequence = null; return; }
            if (now < nextStep) return;
            bool accepted = output.Pulse(sequence[step]);
            step++;
            if (!accepted || step == sequence.Length) sequence = null;
            else nextStep = now + (sequence == Engine ? .10 : .17);
        }

        private bool Pulse(double now)
        {
            if (disposed || now < nextPulse || !output.Connected || !output.Pulse()) return false;
            nextPulse = now + 1; // Ограничиваем частоту импульсов, чтобы в плотном поле вибрация не становилась непрерывной
            return true;
        }

        public void Stop() { if (!disposed) { sequence = null; active = false; output.Stop(); } }
        public void Dispose()
        {
            if (disposed) return;
            Stop(); disposed = true; output.Dispose();
        }
    }
}
