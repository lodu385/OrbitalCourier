using System;
using UnityEngine;

namespace OrbitalCourier
{
    public sealed class MissionDefinition
    {
        public int Index { get; }
        public string Name { get; }
        public string Briefing { get; }
        public double Duration { get; }
        public int TotalCargo { get; }
        public int RequiredCargo { get; }
        public float AsteroidInterval { get; }
        public int AsteroidsPerWave { get; }
        public const float CargoClearance = 4.5f;

        private MissionDefinition(int index, string name, string briefing, int seconds, int cargo, int required, float interval, int wave)
        {
            Index = index; Name = name; Briefing = briefing; Duration = seconds;
            TotalCargo = cargo; RequiredCargo = required; AsteroidInterval = interval; AsteroidsPerWave = wave;
        }

        private static readonly MissionDefinition[] Missions =
        {
            new(0, "Первый рейс", "Освойте манёвры и доставьте\nпервые посылки на станцию «Заря».", 240, 10, 5, 8, 1),
            new(1, "Плотный пояс", "Знакомый маршрут стал опаснее.\nБольше посылок и астероидов!", 240, 14, 8, 4, 3),
            new(2, "Грузовой поток", "Большой заказ для станции.\nСоберите груз в плотном потоке.", 300, 18, 11, 3, 3),
            new(3, "Последний рубеж", "Финальная доставка через пояс.\nСамый плотный поток астероидов.", 300, 22, 14, 1.6f, 4)
        };
        public static int Count => Missions.Length;
        public static MissionDefinition Get(int index) => index >= 0 && index < Count ? Missions[index] : throw new ArgumentOutOfRangeException(nameof(index));
    }

    public sealed class CampaignProgress
    {
        private const string DefaultPrefix = "orbital-courier.campaign.v1.";
        public int CompletedCount { get; private set; }
        private readonly int[] best = new int[MissionDefinition.Count];
        public bool IsUnlocked(int index) => index >= 0 && index < MissionDefinition.Count && index <= CompletedCount;
        public int Best(int index) => best[index];

        public bool Record(Mission mission)
        {
            if (!IsUnlocked(mission.Definition.Index) || (mission.Phase != MissionPhase.Delivered && mission.Phase != MissionPhase.Lost)) return false;
            int index = mission.Definition.Index;
            best[index] = Math.Max(best[index], mission.Score);
            if (mission.Phase != MissionPhase.Delivered || index != CompletedCount) return false;
            CompletedCount++;
            return true;
        }

        public static CampaignProgress Load(string prefix = DefaultPrefix)
        {
            var result = new CampaignProgress();
            int saved = PlayerPrefs.GetInt(prefix + "completed", 0);
            result.CompletedCount = saved >= 0 && saved <= MissionDefinition.Count ? saved : 0;
            for (int i = 0; i < MissionDefinition.Count; i++)
                result.best[i] = Mathf.Clamp(PlayerPrefs.GetInt(prefix + "best." + i, 0), 0, MissionDefinition.Get(i).TotalCargo * 100);
            return result;
        }

        public void Save(string prefix = DefaultPrefix)
        {
            PlayerPrefs.SetInt(prefix + "completed", CompletedCount);
            for (int i = 0; i < best.Length; i++) PlayerPrefs.SetInt(prefix + "best." + i, best[i]);
            PlayerPrefs.Save();
        }
    }
}
