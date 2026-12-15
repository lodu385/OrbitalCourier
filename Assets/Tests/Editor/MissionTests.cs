using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace OrbitalCourier.Tests
{
    public class MissionTests
    {
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void MissionCannotFinishBeforeItsActiveDuration(int index)
        {
            var m = new Mission(MissionDefinition.Get(index)); m.Start();
            for (int i = 0; i < m.RequiredCargo; i++) m.Collect(i);
            m.Advance(m.Duration - .01);
            Assert.AreEqual(MissionPhase.Flying, m.Phase);
            m.Advance(.02);
            Assert.AreEqual(MissionPhase.Delivered, m.Phase);
            Assert.AreEqual(m.Duration, m.Elapsed);
        }

        [Test]
        public void MenuAndPauseDoNotCountAndCannotCollectOrDamage()
        {
            var m = new Mission(); m.Advance(500);
            Assert.AreEqual(0, m.Elapsed);
            m.Start(); m.Advance(21); m.Pause(); m.Advance(1000);
            Assert.AreEqual(21, m.Elapsed);
            Assert.IsFalse(m.Collect(0)); Assert.IsFalse(m.Damage());
            m.Resume(); m.Advance(1); Assert.AreEqual(22, m.Elapsed);
        }

        [Test]
        public void DuplicateCargoDoesNotIncreaseScore()
        {
            var m = new Mission(); m.Start();
            Assert.IsTrue(m.Collect(0)); Assert.IsFalse(m.Collect(0));
            Assert.IsFalse(m.Collect(10)); Assert.AreEqual(100, m.Score);
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void InsufficientCargoLosesEvenWithIntactHull(int index)
        {
            var m = new Mission(MissionDefinition.Get(index)); m.Start();
            for (int i = 0; i < m.RequiredCargo - 1; i++) m.Collect(i);
            m.Advance(m.Duration); Assert.AreEqual(MissionPhase.Lost, m.Phase);
        }

        [Test]
        public void DamageHasGracePeriodAndThirdHitEndsRun()
        {
            var m = new Mission(); m.Start();
            Assert.IsTrue(m.Damage()); Assert.IsFalse(m.Damage());
            m.Advance(1.99); Assert.IsFalse(m.Damage());
            m.Advance(.02); Assert.IsTrue(m.Damage());
            m.Advance(2.01); Assert.IsTrue(m.Damage());
            Assert.AreEqual(MissionPhase.Lost, m.Phase);
            Assert.AreEqual(0, m.Hull);
            m.Start(); Assert.AreEqual(3, m.Hull);
            Assert.AreEqual(0, m.Cargo); Assert.AreEqual(0, m.Elapsed);
            Assert.IsFalse(m.Protected);
        }

        [Test]
        public void SweptCollisionCatchesObjectsBetweenFrames()
        {
            Assert.IsTrue(Mission.Intersects(new Vector3(0, 0, 10), new Vector3(0, 0, -10), 1));
            Assert.IsFalse(Mission.Intersects(new Vector3(3, 0, 10), new Vector3(3, 0, -10), 1));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void EveryRouteHasReachableCargoAndClearApproaches(int index)
        {
            var d = MissionDefinition.Get(index);
            var route = FlightRoute.Create(d);
            var cargo = route.Where(x => x.IsCargo).ToArray();
            Assert.AreEqual(d.TotalCargo, cargo.Length);
            Assert.AreEqual(d.TotalCargo, cargo.Select(x => x.CargoId).Distinct().Count());
            foreach (var c in cargo)
            {
                Assert.Less(c.Time, d.Duration);
                Assert.GreaterOrEqual(c.Time, 25);
                Assert.LessOrEqual(Mathf.Abs(c.Position.x), Mission.HalfWidth);
                Assert.LessOrEqual(Mathf.Abs(c.Position.y), Mission.HalfHeight);
                Assert.IsFalse(route.Any(x => !x.IsCargo && Mathf.Abs(c.Time - x.Time) < MissionDefinition.CargoClearance));
            }
        }

        [Test]
        public void PreviewLimitsSlewAndReturnsToNeutral()
        {
            var filter = new MotionFilter(); var output = new MotionPreview();
            filter.Tick(Vector2.one, .1f, output);
            Assert.That(Mathf.Abs(output.Roll), Is.LessThanOrEqualTo(.8001f));
            for (int i = 0; i < 100; i++) filter.Tick(Vector2.one * 20, .1f, output);
            Assert.AreEqual(-6, output.Roll); Assert.AreEqual(-4, output.Pitch);
            for (int i = 0; i < 100; i++) filter.Tick(Vector2.zero, .1f, output);
            Assert.AreEqual(0, output.Roll); Assert.AreEqual(0, output.Pitch);
        }
    }
}
