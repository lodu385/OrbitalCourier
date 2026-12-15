using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace OrbitalCourier.Tests
{
    public class CampaignTests
    {
        private static Mission Win(int index)
        {
            var m = new Mission(MissionDefinition.Get(index)); m.Start();
            for (int i = 0; i < m.RequiredCargo; i++) m.Collect(i);
            m.Advance(m.Duration); return m;
        }

        [Test]
        public void OnlyFirstMissionIsInitiallyAvailable()
        {
            var progress = new CampaignProgress();
            Assert.IsTrue(progress.IsUnlocked(0));
            for (int i = 1; i < MissionDefinition.Count; i++) Assert.IsFalse(progress.IsUnlocked(i));
            Assert.IsFalse(progress.IsUnlocked(-1)); Assert.IsFalse(progress.IsUnlocked(MissionDefinition.Count));
        }

        [Test]
        public void LossAndUnfinishedFlightDoNotUnlockNextMission()
        {
            var progress = new CampaignProgress(); var m = new Mission(); m.Start();
            m.Collect(0); Assert.IsFalse(progress.Record(m));
            m.Advance(m.Duration); Assert.IsFalse(progress.Record(m));
            Assert.AreEqual(0, progress.CompletedCount); Assert.IsFalse(progress.IsUnlocked(1));
        }

        [Test]
        public void ReplayCannotSkipMissionsAndLockedVictoryIsRejected()
        {
            var progress = new CampaignProgress();
            Assert.IsFalse(progress.Record(Win(2)));
            var first = Win(0); Assert.IsTrue(progress.Record(first));
            Assert.IsFalse(progress.Record(first)); Assert.IsFalse(progress.Record(Win(0)));
            Assert.AreEqual(1, progress.CompletedCount);
            Assert.IsTrue(progress.IsUnlocked(1)); Assert.IsFalse(progress.IsUnlocked(2));
        }

        [Test]
        public void CampaignCompletesSequentiallyAndReplaysStayAvailable()
        {
            var progress = new CampaignProgress();
            for (int i = 0; i < MissionDefinition.Count; i++)
            {
                Assert.IsTrue(progress.Record(Win(i)));
                Assert.AreEqual(i + 1, progress.CompletedCount);
            }
            for (int i = 0; i < MissionDefinition.Count; i++) Assert.IsTrue(progress.IsUnlocked(i));
            Assert.IsFalse(progress.Record(Win(MissionDefinition.Count - 1)));
            Assert.AreEqual(MissionDefinition.Count, progress.CompletedCount);
        }

        [Test]
        public void SavedUnlocksAndIndividualRecordsSurviveReload()
        {
            string prefix = "orbital-courier.tests." + Guid.NewGuid() + ".";
            try
            {
                var progress = new CampaignProgress(); progress.Record(Win(0)); progress.Record(Win(1));
                progress.Save(prefix);
                var loaded = CampaignProgress.Load(prefix);
                Assert.AreEqual(2, loaded.CompletedCount);
                Assert.IsTrue(loaded.IsUnlocked(2)); Assert.IsFalse(loaded.IsUnlocked(3));
                Assert.AreEqual(500, loaded.Best(0)); Assert.AreEqual(800, loaded.Best(1));
                Assert.AreEqual(0, loaded.Best(2));
                var failedReplay = new Mission(); failedReplay.Start(); failedReplay.Advance(failedReplay.Duration);
                loaded.Record(failedReplay); Assert.AreEqual(500, loaded.Best(0));
                PlayerPrefs.SetInt(prefix + "completed", int.MaxValue);
                Assert.AreEqual(0, CampaignProgress.Load(prefix).CompletedCount);
            }
            finally
            {
                PlayerPrefs.DeleteKey(prefix + "completed");
                for (int i = 0; i < MissionDefinition.Count; i++) PlayerPrefs.DeleteKey(prefix + "best." + i);
                PlayerPrefs.Save();
            }
        }

        [Test]
        public void CampaignExceedsFifteenMinutesAndDifficultyIncreases()
        {
            double duration = 0; int cargo = 0, asteroids = 0;
            for (int i = 0; i < MissionDefinition.Count; i++)
            {
                var d = MissionDefinition.Get(i); duration += d.Duration;
                Assert.That(d.Duration, Is.EqualTo(240).Or.EqualTo(300));
                Assert.Greater(d.TotalCargo, cargo);
                int count = FlightRoute.Create(d).Count(x => !x.IsCargo);
                Assert.Greater(count, asteroids, "Asteroid count must increase in mission " + (i + 1));
                Assert.That(d.RequiredCargo, Is.InRange(1, d.TotalCargo));
                cargo = d.TotalCargo; asteroids = count;
            }
            Assert.GreaterOrEqual(duration, 900); Assert.AreEqual(1080, duration);
        }
    }
}
