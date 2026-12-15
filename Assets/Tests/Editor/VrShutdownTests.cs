using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.XR.Management;

namespace OrbitalCourier.Tests
{
    public sealed class ShutdownTestLoader : XRLoader
    {
        public bool initializeSucceeds = true;
        public int stops, releases;
        public override bool Initialize() => initializeSucceeds;
        public override bool Start() => true;
        public override bool Stop() { stops++; return true; }
        public override bool Deinitialize() { releases++; return true; }
        public override T GetLoadedSubsystem<T>() => null;
    }

    public class VrShutdownTests
    {
        private GameObject owner;
        private VrRuntime runtime;
        private XRManagerSettings manager;
        private ShutdownTestLoader loader;
        private bool previousBackground;

        [SetUp]
        public void SetUp()
        {
            previousBackground = Application.runInBackground;
            owner = new GameObject("VR shutdown test");
            runtime = owner.AddComponent<VrRuntime>();
            manager = ScriptableObject.CreateInstance<XRManagerSettings>();
            manager.automaticLoading = false; manager.automaticRunning = false;
            loader = ScriptableObject.CreateInstance<ShutdownTestLoader>();
            Assert.IsTrue(manager.TryAddLoader(loader));
            Set("manager", manager);
            Set("previousRunInBackground", previousBackground);
            Set("loaderNeedsRelease", true);
        }

        private void Set(string field, object value) => typeof(VrRuntime)
            .GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(runtime, value);

        // В EditMode Unity не вызывает методы жизненного цикла игры автоматически
        // Вызываем их для настоящего менеджера XR в порядке выхода из игры и уничтожения объекта
        private void Lifecycle(string method) => typeof(VrRuntime)
            .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(runtime, null);

        private void DestroyOwner()
        {
            Lifecycle("OnDestroy");
            Object.DestroyImmediate(owner); owner = null;
        }

        [TearDown]
        public void TearDown()
        {
            if (owner != null) DestroyOwner();
            if (manager != null) Object.DestroyImmediate(manager);
            if (loader != null) Object.DestroyImmediate(loader);
            Application.runInBackground = previousBackground;
        }

        [Test]
        public void QuitReleasesLiveLoaderBeforeDestructionAndNeverStopsItTwice()
        {
            manager.InitializeLoaderSync(); manager.StartSubsystems();
            Assert.AreSame(loader, manager.activeLoader);
            Lifecycle("OnApplicationQuit");
            Assert.AreEqual(1, loader.stops, "Stop while native subsystems are still alive");
            Assert.AreEqual(1, loader.releases);
            Assert.IsNull(manager.activeLoader);
            Lifecycle("OnApplicationQuit");
            DestroyOwner();
            Assert.AreEqual(1, loader.stops);
            Assert.AreEqual(1, loader.releases);
        }

        [Test]
        public void SceneUnloadCallbackReleasesLiveLoaderWithoutQuitEvent()
        {
            manager.InitializeLoaderSync(); manager.StartSubsystems();
            DestroyOwner();
            Assert.AreEqual(1, loader.stops);
            Assert.AreEqual(1, loader.releases);
            Assert.IsNull(manager.activeLoader);
        }

        [Test]
        public void FailedAttemptAlreadyReleasedIsNotReleasedAgainOnQuit()
        {
            loader.initializeSucceeds = false;
            var initialize = manager.InitializeLoader();
            while (initialize.MoveNext()) { }
            Assert.IsFalse(manager.isInitializationComplete);
            typeof(VrRuntime).GetMethod("ReleaseLoaders", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(runtime, null);
            Assert.AreEqual(1, loader.releases);
            Lifecycle("OnApplicationQuit");
            DestroyOwner();
            Assert.AreEqual(0, loader.stops);
            Assert.AreEqual(1, loader.releases);
        }
    }
}
