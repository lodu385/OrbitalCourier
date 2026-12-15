using System;
using System.Collections.Generic;
using UnityEngine;

namespace OrbitalCourier
{
    public enum VestPulse { Impact, EngineLow, EngineMedium, EngineHigh, HullWarning }

    // Локальный протокол совместимости bHaptics Player описан производителем
    // в файлах model.h и hapticsManager.h репозитория bhaptics/haptic-library
    // У кресла FutuRift свой протокол UDP, а у облачного сервиса bHaptics SDK2 свой API
    public static class BhapticsProtocol
    {
        public const string Endpoint = "ws://127.0.0.1:15881/v2/feedbacks?app_id=orbitalcourier&app_name=OrbitalCourier";
        public const int Intensity = 20, DurationMillis = 180;
        public const string FrontKey = "orbitalcourier.impact.front", BackKey = "orbitalcourier.impact.back";

        [Serializable] public sealed class Reply { public string[] ConnectedPositions; }
        [Serializable] public sealed class Dot { public int Index, Intensity; }
        [Serializable] public sealed class Frame
        {
            public int DurationMillis, Position, Texture;
            public Dot[] DotPoints = Array.Empty<Dot>();
            public Dot[] PathPoints = Array.Empty<Dot>();
        }
        [Serializable] public sealed class Submit { public string Type, Key; public Frame Frame = new(); }
        [Serializable] public sealed class Request
        {
            public string[] Register = Array.Empty<string>();
            public Submit[] Submit;
        }

        public static (bool front, bool back) Devices(string json)
        {
            var positions = JsonUtility.FromJson<Reply>(json)?.ConnectedPositions;
            if (positions == null) return (false, false);
            bool vest = Array.IndexOf(positions, "Vest") >= 0;
            return (vest || Array.IndexOf(positions, "VestFront") >= 0,
                vest || Array.IndexOf(positions, "VestBack") >= 0);
        }

        public static string Pulse(bool front, bool back, VestPulse pulse = VestPulse.Impact)
        {
            // bHaptics Player сопоставляет 20 стандартных точек вибрации с моторами подключённого TactSuit
            int intensity = pulse switch
            {
                VestPulse.EngineLow => 6,
                VestPulse.EngineMedium => 12,
                VestPulse.EngineHigh => 18,
                VestPulse.HullWarning => 16,
                _ => Intensity
            };
            int duration = pulse == VestPulse.Impact ? DurationMillis : pulse == VestPulse.HullWarning ? 75 : 110;
            var dots = new Dot[20];
            for (int i = 0; i < dots.Length; i++) dots[i] = new Dot { Index = i, Intensity = intensity };
            var commands = new List<Submit>();
            if (front && (pulse == VestPulse.Impact || pulse == VestPulse.HullWarning)) commands.Add(new Submit { Type = "frame", Key = FrontKey,
                Frame = new Frame { Position = 201, DurationMillis = duration, DotPoints = dots } });
            if (back && pulse != VestPulse.HullWarning) commands.Add(new Submit { Type = "frame", Key = BackKey,
                Frame = new Frame { Position = 202, DurationMillis = duration, DotPoints = dots } });
            return JsonUtility.ToJson(new Request { Submit = commands.ToArray() });
        }

        public static string Stop() => JsonUtility.ToJson(new Request { Submit = new[]
        {
            new Submit { Type = "turnOff", Key = FrontKey },
            new Submit { Type = "turnOff", Key = BackKey }
        } });
    }
}
