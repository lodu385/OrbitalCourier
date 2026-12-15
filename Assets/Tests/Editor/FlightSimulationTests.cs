using NUnit.Framework;
using UnityEngine;

namespace OrbitalCourier.Tests
{
    public class FlightSimulationTests
    {
        [Test]
        public void EntireAuthoredRouteCanBeCompletedWithAllCargo([NUnit.Framework.Range(0, 3)] int index, [Values(1f / 60, 1f / 20, .2f)] float dt)
        {
            var d = MissionDefinition.Get(index);
            var flight = new FlightSimulation(d); flight.Start();
            int pickups = 0, hits = 0;
            flight.PickedUp += _ => pickups++;
            flight.Hit += () => hits++;
            while (flight.Mission.Phase == MissionPhase.Flying)
            {
                var target = new Vector2(7.5f, 4.2f);
                int next = flight.NextCargo();
                if (next >= 0 && flight.Route[next].Time - flight.Mission.Elapsed < 4)
                    target = flight.Route[next].Position;
                flight.Step((target - flight.Position) * 1.5f, dt);
            }
            Assert.AreEqual(MissionPhase.Delivered, flight.Mission.Phase);
            Assert.AreEqual(d.Duration, flight.Mission.Elapsed);
            Assert.AreEqual(d.TotalCargo, flight.Mission.Cargo);
            Assert.AreEqual(d.TotalCargo, pickups);
            Assert.AreEqual(0, hits);
            Assert.AreEqual(d.TotalCargo * 100, flight.Mission.Score);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AsteroidContactEmitsOneFeedbackEvenWhenHullIsProtected(bool protect)
        {
            var flight = new FlightSimulation(); flight.Start();
            var rock = flight.Route[0];
            Assert.IsFalse(rock.IsCargo);
            int contacts = 0, damageEvents = 0;
            flight.AsteroidCollision += item => { Assert.IsFalse(item.IsCargo); contacts++; };
            flight.Hit += () => damageEvents++;
            while (flight.Mission.Elapsed < rock.Time - .2)
                flight.Step((rock.Position - flight.Position) * 2, .01f);
            Assert.AreEqual(0, contacts);
            if (protect) flight.Mission.Damage();
            for (int i = 0; i < 70; i++) flight.Step(Vector2.zero, .01f);
            Assert.AreEqual(1, contacts);
            Assert.AreEqual(protect ? 0 : 1, damageEvents);
            Assert.AreEqual(2, flight.Mission.Hull);
            flight.Mission.Pause(); flight.Step(Vector2.zero, 20);
            Assert.AreEqual(1, contacts);
        }

        [Test]
        public void OneShotRemovesOnlyTheFirstTargetAndDestroyedCargoGivesNoScore()
        {
            var flight = new FlightSimulation();
            flight.Start();
            flight.Step(Vector2.zero, 22);
            var rock = flight.Route[0];
            int cargo = flight.NextCargo();
            Assert.AreEqual(rock.Position, flight.Route[cargo].Position);
            var muzzle = new Ray(rock.Position, Vector3.forward);
            int pickups = 0, contacts = 0;
            flight.PickedUp += _ => pickups++;
            flight.AsteroidCollision += _ => contacts++;

            flight.Fire(muzzle);
            flight.Step(Vector2.zero, 2);
            Assert.IsTrue(flight.Resolved[0]);
            Assert.IsFalse(flight.Resolved[cargo]);
            Assert.IsEmpty(flight.Projectiles);

            flight.Fire(muzzle);
            flight.Step(Vector2.zero, 2);
            Assert.IsTrue(flight.Resolved[cargo]);
            Assert.AreNotEqual(cargo, flight.NextCargo());
            Assert.AreEqual(0, flight.Mission.Score);
            Assert.AreEqual(0, pickups);
            Assert.AreEqual(0, contacts);
            Assert.AreEqual(Mission.MaxHull, flight.Mission.Hull);
        }

        [TestCase(0, 3)]
        [TestCase(-130, 2)]
        public void EarliestContactDecidesWhetherTheAsteroidCanDamageTheShip(float muzzleZ, int expectedHull)
        {
            var flight = new FlightSimulation();
            flight.Start();
            var rock = flight.Route[0];
            while (flight.Mission.Elapsed < rock.Time - 1)
                flight.Step((rock.Position - flight.Position) * 2, .02f);
            flight.Fire(new Ray(new Vector3(rock.Position.x, rock.Position.y, muzzleZ), Vector3.forward));
            flight.Step(Vector2.zero, 1.5f);
            Assert.IsTrue(flight.Resolved[0]);
            Assert.AreEqual(expectedHull, flight.Mission.Hull);
        }

        [Test]
        public void BackwardShotChoosesFirstContactEvenWhenRouteOrderIsReversed()
        {
            var flight = new FlightSimulation();
            flight.Start();
            flight.Step(Vector2.zero, 22);
            var rock = flight.Route[0];
            int cargo = flight.NextCargo();
            flight.Fire(new Ray(new Vector3(rock.Position.x, rock.Position.y, 280), Vector3.back));
            flight.Step(Vector2.zero, 2.5f);
            Assert.IsTrue(flight.Resolved[cargo]);
            Assert.IsFalse(flight.Resolved[0]);
            Assert.IsEmpty(flight.Projectiles);
        }

        [Test]
        public void ShotCrossesCockpitAndFreezesOnPauseThenExpiresOrClearsOnRestart()
        {
            var flight = new FlightSimulation();
            var muzzle = new Ray(Vector3.left, Vector3.right);
            flight.Fire(muzzle);
            Assert.IsEmpty(flight.Projectiles);
            flight.Start();
            flight.Fire(muzzle);
            flight.Step(Vector2.zero, .02f);
            var position = flight.Projectiles[0].Position;
            Assert.Greater(position.x, 0);
            Assert.AreEqual(Mission.MaxHull, flight.Mission.Hull);

            flight.Mission.Pause();
            flight.Fire(muzzle);
            flight.Step(Vector2.zero, 30);
            Assert.AreEqual(1, flight.Projectiles.Count);
            Assert.AreEqual(position, flight.Projectiles[0].Position);
            flight.Mission.Resume();
            flight.Step(Vector2.zero, 6);
            Assert.IsEmpty(flight.Projectiles);
            flight.Fire(muzzle);
            flight.Start();
            Assert.IsEmpty(flight.Projectiles);
        }

        [Test]
        public void PauseFreezesBothFlightAndCollisionProcessing()
        {
            var flight = new FlightSimulation(); flight.Start();
            flight.Step(Vector2.one, .1f);
            var position = flight.Position;
            flight.Mission.Pause();
            flight.Step(-Vector2.one, 900);
            Assert.AreEqual(position, flight.Position);
            Assert.That(flight.Mission.Elapsed, Is.EqualTo(.1).Within(.0001));
            Assert.AreEqual(0, flight.Mission.Cargo);
            Assert.AreEqual(3, flight.Mission.Hull);
        }

        [Test]
        public void HoldingInputCannotLeaveCorridorAndRestartClearsState()
        {
            var flight = new FlightSimulation(); flight.Start();
            for (int i = 0; i < 100; i++) flight.Step(Vector2.one, .1f);
            Assert.LessOrEqual(flight.Position.x, Mission.HalfWidth);
            Assert.LessOrEqual(flight.Position.y, Mission.HalfHeight);
            flight.Mission.Collect(0); flight.Mission.Damage();
            flight.Start();
            Assert.AreEqual(Vector2.zero, flight.Position);
            Assert.AreEqual(Vector2.zero, flight.Velocity);
            Assert.AreEqual(0, flight.Mission.Cargo);
            Assert.AreEqual(3, flight.Mission.Hull);
            Assert.That(flight.Resolved, Has.All.False);
        }
    }
}
