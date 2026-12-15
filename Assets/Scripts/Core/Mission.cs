using System;
using UnityEngine;

namespace OrbitalCourier
{
    public enum MissionPhase { Ready, Flying, Paused, Delivered, Lost }

    /// <summary>Правила рейса не зависят от сцены, устройств ввода и подвижной платформы</summary>
    public sealed class Mission
    {
        public MissionDefinition Definition { get; }
        public double Duration => Definition.Duration;
        public int TotalCargo => Definition.TotalCargo;
        public int RequiredCargo => Definition.RequiredCargo;
        public const int MaxHull = 3;
        public const float Speed = 20;
        public const float HalfWidth = 8;
        public const float HalfHeight = 4.5f;
        public const double Invulnerability = 2;

        public MissionPhase Phase { get; private set; } = MissionPhase.Ready;
        public double Elapsed { get; private set; }
        public double Remaining => Math.Max(0, Duration - Elapsed);
        public int Hull { get; private set; } = MaxHull;
        public int Cargo { get; private set; }
        public int Score => Cargo * 100;
        public int Sector => Math.Min(2, (int)(Elapsed / (Duration / 3)));
        public bool Protected => Elapsed < protectedUntil;
        private readonly bool[] collected;
        private double protectedUntil;

        public Mission(MissionDefinition definition = null)
        {
            Definition = definition ?? MissionDefinition.Get(0);
            collected = new bool[TotalCargo];
        }

        public void Start()
        {
            Array.Clear(collected, 0, collected.Length);
            Elapsed = 0;
            Hull = MaxHull;
            Cargo = 0;
            protectedUntil = 0;
            Phase = MissionPhase.Flying;
        }

        public void Pause()
        {
            if (Phase == MissionPhase.Flying) Phase = MissionPhase.Paused;
        }

        public void Resume()
        {
            if (Phase == MissionPhase.Paused) Phase = MissionPhase.Flying;
        }

        public void Advance(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0)
                throw new ArgumentOutOfRangeException(nameof(seconds));
            if (Phase != MissionPhase.Flying) return;
            Elapsed = Math.Min(Duration, Elapsed + seconds);
            if (Elapsed >= Duration)
                Phase = Cargo >= RequiredCargo && Hull > 0 ? MissionPhase.Delivered : MissionPhase.Lost;
        }

        public bool Collect(int id)
        {
            if (Phase != MissionPhase.Flying || id < 0 || id >= TotalCargo || collected[id]) return false;
            collected[id] = true;
            Cargo++;
            return true;
        }

        public bool Damage()
        {
            if (Phase != MissionPhase.Flying || Protected) return false;
            Hull--;
            protectedUntil = Elapsed + Invulnerability;
            if (Hull == 0) Phase = MissionPhase.Lost;
            return true;
        }

        // Проверяем весь отрезок движения относительно корабля, чтобы не пропустить столкновение при низкой частоте кадров
        public static bool Intersects(Vector3 from, Vector3 to, float radius)
        {
            Vector3 delta = to - from;
            float t = delta.sqrMagnitude > 0 ? Mathf.Clamp01(-Vector3.Dot(from, delta) / delta.sqrMagnitude) : 0;
            return (from + delta * t).sqrMagnitude <= radius * radius;
        }
    }
}
