using System;
using System.Collections.Generic;
using UnityEngine;

namespace OrbitalCourier
{
    public sealed class FlightSimulation
    {
        public Mission Mission { get; }
        public IReadOnlyList<RouteObject> Route { get; }
        public Vector2 Position { get; private set; }
        public Vector2 Velocity { get; private set; }
        public bool[] Resolved { get; }
        public IReadOnlyList<Projectile> Projectiles => projectiles;
        private readonly List<Projectile> projectiles = new();
        private readonly List<(float time, int target, Projectile shot)> contacts = new();

        public sealed class Projectile
        {
            public Vector3 Position { get; private set; }
            public Vector3 Direction { get; }
            internal const float Speed = 120;
            internal float Remaining { get; private set; } = 5;
            internal bool Spent { get; set; }

            internal Projectile(Ray muzzle) { Position = muzzle.origin; Direction = muzzle.direction; }

            internal void Advance(float seconds)
            {
                Position += Direction * (Speed * seconds);
                Remaining -= seconds;
            }
        }

        public event Action<RouteObject> PickedUp;
        public event Action<RouteObject> AsteroidCollision;
        public event Action Hit;

        public FlightSimulation(MissionDefinition definition = null)
        {
            Mission = new Mission(definition);
            Route = FlightRoute.Create(Mission.Definition);
            Resolved = new bool[Route.Count];
        }

        public void Start()
        {
            projectiles.Clear();
            Array.Clear(Resolved, 0, Resolved.Length);
            Position = Velocity = Vector2.zero;
            Mission.Start();
        }

        public void Fire(Ray muzzle)
        {
            if (Mission.Phase == MissionPhase.Flying && muzzle.direction != Vector3.zero)
                projectiles.Add(new Projectile(muzzle));
        }

        public void Step(Vector2 input, float dt)
        {
            if (Mission.Phase != MissionPhase.Flying || dt <= 0) return;
            input = Vector2.ClampMagnitude(input, 1);
            var previous = Position;
            double oldTime = Mission.Elapsed;
            Velocity = Vector2.MoveTowards(Velocity, input * 6, 24 * dt);
            var position = Position + Velocity * dt;
            Position = new Vector2(Mathf.Clamp(position.x, -Mission.HalfWidth, Mission.HalfWidth),
                Mathf.Clamp(position.y, -Mission.HalfHeight, Mission.HalfHeight));
            Mission.Advance(dt);
            float seconds = (float)(Mission.Elapsed - oldTime);
            contacts.Clear();
            AdvanceProjectiles(oldTime, seconds);
            for (int i = 0; i < Route.Count; i++)
            {
                if (Resolved[i]) continue;
                var item = Route[i];
                float oldZ = (float)(item.Time - oldTime) * Mission.Speed;
                float newZ = (float)(item.Time - Mission.Elapsed) * Mission.Speed;
                if (newZ > item.Radius + 1) continue;
                var from = new Vector3(item.Position.x - previous.x, item.Position.y - previous.y, oldZ);
                var to = new Vector3(item.Position.x - Position.x, item.Position.y - Position.y, newZ);
                AddContact(i, null, from, to, item.Radius + .45f, seconds);
            }

            // При нескольких попаданиях за кадр первым обрабатываем самое раннее
            contacts.Sort((a, b) => a.time.CompareTo(b.time));
            foreach (var contact in contacts)
            {
                if (Resolved[contact.target] || contact.shot?.Spent == true) continue;
                Resolved[contact.target] = true;
                if (contact.shot != null) contact.shot.Spent = true;
                else TouchShip(Route[contact.target]);
            }
            for (int i = 0; i < Route.Count; i++)
            {
                var item = Route[i];
                if ((item.Time - Mission.Elapsed) * Mission.Speed < -item.Radius - 1) Resolved[i] = true;
            }
            if (Mission.Phase == MissionPhase.Flying)
                projectiles.RemoveAll(shot => shot.Spent || shot.Remaining <= 0);
            else projectiles.Clear();
        }

        private void AdvanceProjectiles(double oldTime, float seconds)
        {
            foreach (var shot in projectiles)
            {
                float travelTime = Mathf.Min(seconds, shot.Remaining);
                // В системе отсчёта цели учитываем и полёт снаряда, и приближение маршрута
                Vector3 travel = (shot.Direction * Projectile.Speed + Vector3.forward * Mission.Speed) * travelTime;
                for (int i = 0; i < Route.Count; i++)
                {
                    if (Resolved[i]) continue;
                    var item = Route[i];
                    float z = (float)(item.Time - oldTime) * Mission.Speed;
                    var from = shot.Position - new Vector3(item.Position.x, item.Position.y, z);
                    AddContact(i, shot, from, from + travel, item.Radius, travelTime);
                }
                shot.Advance(travelTime);
            }
        }

        private void AddContact(int target, Projectile shot, Vector3 from, Vector3 to, float radius, float seconds)
        {
            if (!Mission.Intersects(from, to, radius)) return;
            float time = 0;
            if (from.sqrMagnitude > radius * radius)
            {
                // От проекции центра на путь отступаем до первой точки входа в сферу
                Vector3 travel = to - from;
                Vector3 direction = travel.normalized;
                float along = Vector3.Dot(-from, direction);
                float perpendicularSquared = (from + direction * along).sqrMagnitude;
                float halfChord = Mathf.Sqrt(Mathf.Max(0, radius * radius - perpendicularSquared));
                time = Mathf.Clamp01((along - halfChord) / travel.magnitude) * seconds;
            }
            contacts.Add((time, target, shot));
        }

        private void TouchShip(RouteObject item)
        {
            if (item.IsCargo)
            {
                if (Mission.Collect(item.CargoId)) PickedUp?.Invoke(item);
            }
            else if (Mission.Phase == MissionPhase.Flying)
            {
                bool damaged = Mission.Damage();
                // Сообщаем о контакте с астероидом даже во время защиты корпуса
                AsteroidCollision?.Invoke(item);
                if (damaged) Hit?.Invoke();
            }
        }

        public int NextCargo()
        {
            for (int i = 0; i < Route.Count; i++)
                if (Route[i].IsCargo && !Resolved[i] && Route[i].Time >= Mission.Elapsed) return i;
            return -1;
        }
    }
}
