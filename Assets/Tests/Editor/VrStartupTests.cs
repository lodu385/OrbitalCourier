using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;

namespace OrbitalCourier.Tests
{
    public class VrStartupTests
    {
        // Выполняем вложенные корутины по кадрам в том же порядке, что и Unity
        private sealed class Frames
        {
            private readonly Stack<IEnumerator> stack = new Stack<IEnumerator>();
            public Frames(IEnumerator routine) { stack.Push(routine); }
            public bool Next()
            {
                while (stack.Count > 0)
                {
                    var routine = stack.Peek();
                    if (!routine.MoveNext()) { stack.Pop(); continue; }
                    if (routine.Current is IEnumerator nested) { stack.Push(nested); continue; }
                    return true;
                }
                return false;
            }
        }

        [Test]
        public void LateLinkConnectionRetriesWithoutRestartAndReleasesEachFailedAttempt()
        {
            bool connected = false, initialized = false;
            double now = 0;
            int attempts = 0, releases = 0;
            IEnumerator Initialize()
            {
                attempts++;
                yield return null; // Имитируем асинхронную работу загрузчика XR
                initialized = connected;
            }
            var frames = new Frames(VrStartup.InitializeWhenAvailable(Initialize,
                () => initialized, () => releases++, () => now));
            Assert.IsTrue(frames.Next());
            Assert.AreEqual(1, attempts);
            Assert.IsTrue(frames.Next());
            Assert.AreEqual(1, releases);
            now = 4.99;
            Assert.IsTrue(frames.Next());
            Assert.AreEqual(1, attempts, "Must not initialize native XR every frame");
            now = 5;
            Assert.IsTrue(frames.Next());
            Assert.AreEqual(2, attempts);
            Assert.IsTrue(frames.Next());
            Assert.AreEqual(2, releases);
            connected = true;
            now = 10;
            Assert.IsTrue(frames.Next());
            Assert.AreEqual(3, attempts);
            Assert.IsFalse(frames.Next());
            Assert.IsTrue(initialized);
            Assert.AreEqual(2, releases, "Keep the successful session alive for camera setup");
        }

        [Test]
        public void SuccessfulFirstAttemptDoesNotReleaseSessionOrWaitForRetry()
        {
            bool initialized = false;
            IEnumerator Initialize() { initialized = true; yield break; }
            var frames = new Frames(VrStartup.InitializeWhenAvailable(Initialize,
                () => initialized, () => Assert.Fail("Released live session"), () => 0));
            Assert.IsFalse(frames.Next());
            Assert.IsTrue(initialized);
        }

        [Test]
        public void DelayedDisplayDoesNotEndStartupBeforeNativeReadyEvent()
        {
            bool running = false;
            double now = 100;
            int warnings = 0;
            var wait = VrStartup.WaitForDisplay(() => running, () => now, () => warnings++);
            Assert.IsTrue(wait.MoveNext());
            Assert.IsNull(wait.Current); // Возвращаем управление Unity для обработки событий XR
            now += 2;
            Assert.IsTrue(wait.MoveNext());
            Assert.AreEqual(0, warnings);
            running = true;
            Assert.IsFalse(wait.MoveNext()); // Только теперь можно настраивать камеру
        }

        [Test]
        public void HeadsetCanBecomeReadyAfterLongWaitWithoutRestartingGame()
        {
            bool running = false;
            double now = 0;
            int warnings = 0;
            var wait = VrStartup.WaitForDisplay(() => running, () => now, () => warnings++);
            Assert.IsTrue(wait.MoveNext());
            now = 29;
            Assert.IsTrue(wait.MoveNext());
            Assert.AreEqual(0, warnings);
            now = 30;
            Assert.IsTrue(wait.MoveNext());
            Assert.AreEqual(1, warnings);
            now = 120;
            Assert.IsTrue(wait.MoveNext());
            Assert.AreEqual(1, warnings);
            running = true;
            Assert.IsFalse(wait.MoveNext());
        }

        [Test]
        public void AlreadyRunningDisplayDoesNotDelayCameraSetup()
        {
            var wait = VrStartup.WaitForDisplay(() => true, () => 10, () => Assert.Fail("Unexpected slow-start warning"));
            Assert.IsFalse(wait.MoveNext());
        }
    }
}
