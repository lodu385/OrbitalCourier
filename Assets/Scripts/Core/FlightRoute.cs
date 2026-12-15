using System.Collections.Generic;
using UnityEngine;

namespace OrbitalCourier
{
    public readonly struct RouteObject
    {
        public readonly float Time;
        public readonly Vector2 Position;
        public readonly float Radius;
        public readonly int CargoId;
        public bool IsCargo => CargoId >= 0;

        public RouteObject(float time, Vector2 position, float radius, int cargoId = -1)
        {
            Time = time;
            Position = position;
            Radius = radius;
            CargoId = cargoId;
        }
    }

    public static class FlightRoute
    {
        // Маршрут строится из заранее заданных повторяющихся групп препятствий
        private static readonly Vector2[] Lanes =
        {
            new(-5, 2.6f), new(5, -2.6f), new(0, 0), new(-5, -2.6f),
            new(5, 2.6f), new(0, 2.8f), new(-4, 0), new(4, 0)
        };

        public static List<RouteObject> Create(MissionDefinition definition = null)
        {
            var d = definition ?? MissionDefinition.Get(0);
            var result = new List<RouteObject>();
            var cargoTimes = new float[d.TotalCargo];
            for (int i = 0; i < d.TotalCargo; i++)
            {
                float time = Mathf.Lerp(35, (float)d.Duration - 20, (float)i / (d.TotalCargo - 1));
                cargoTimes[i] = time;
                result.Add(new RouteObject(time, Lanes[(i * 3 + d.Index) % Lanes.Length], 1.3f, i));
            }
            int wave = 0;
            for (float time = 25; time < d.Duration - 12; time += d.AsteroidInterval, wave++)
            {
                bool nearCargo = false;
                foreach (float cargoTime in cargoTimes)
                    if (Mathf.Abs(time - cargoTime) < MissionDefinition.CargoClearance) nearCargo = true;
                if (nearCargo) continue;
                for (int rock = 0; rock < d.AsteroidsPerWave; rock++)
                    result.Add(new RouteObject(time, Lanes[(wave + rock * 3 + d.Index) % Lanes.Length], 1.3f + d.Index * .1f));
            }
            result.Sort((a, b) => a.Time.CompareTo(b.Time));
            return result;
        }
    }
}
