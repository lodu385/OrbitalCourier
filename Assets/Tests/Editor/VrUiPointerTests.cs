using NUnit.Framework;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace OrbitalCourier.Tests
{
    public class VrUiPointerTests
    {
        private GameObject owner;
        private VrUiPointer pointer;
        private Button first, second;
        private int firstClicks, secondClicks;

        [SetUp]
        public void SetUp()
        {
            owner = new GameObject("VR UI test", typeof(EventSystem));
            pointer = new VrUiPointer(owner.GetComponent<EventSystem>(), -1001);
            first = MakeButton("First"); second = MakeButton("Second");
            first.onClick.AddListener(() => firstClicks++);
            second.onClick.AddListener(() => secondClicks++);
            firstClicks = secondClicks = 0;
        }

        private Button MakeButton(string name)
        {
            var obj = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(MenuButton));
            obj.transform.SetParent(owner.transform, false);
            return obj.GetComponent<Button>();
        }

        [TearDown]
        public void TearDown() { pointer.Cancel(); Object.DestroyImmediate(owner); }

        [Test]
        public void ClickRequiresPressAndReleaseOverTheSameButton()
        {
            pointer.Step(first, false, true);
            pointer.Step(first, true, true); pointer.Step(first, true, true);
            Assert.AreEqual(0, firstClicks);
            Assert.IsTrue(pointer.Step(first, false, true));
            Assert.AreEqual(1, firstClicks);
            pointer.Step(first, true, true); pointer.Step(second, false, true);
            Assert.AreEqual(1, firstClicks); Assert.AreEqual(0, secondClicks);
        }

        [Test]
        public void HoverSignalsOncePerEntryAndSkipsLockedButtons()
        {
            int highlights = 0;
            first.GetComponent<MenuButton>().Highlighted += () => highlights++;
            second.GetComponent<MenuButton>().Highlighted += () => highlights++;
            second.interactable = false;
            pointer.Step(first, false, true);
            pointer.Step(first, false, true);
            pointer.Step(first, true, true);
            pointer.Step(first, false, true);
            Assert.AreEqual(1, highlights);
            pointer.Step(second, false, true);
            var events = owner.GetComponent<EventSystem>();
            ExecuteEvents.Execute(second.gameObject, new PointerEventData(events), ExecuteEvents.pointerEnterHandler);
            Assert.AreEqual(1, highlights);
            pointer.Step(first, false, true);
            Assert.AreEqual(2, highlights);
        }

        [Test]
        public void NavigationSignalsSelectionButAutomaticFocusAndPointerDownAreSilent()
        {
            int highlights = 0;
            second.GetComponent<MenuButton>().Highlighted += () => highlights++;
            var events = owner.GetComponent<EventSystem>();
            events.SetSelectedGameObject(second.gameObject);
            events.SetSelectedGameObject(first.gameObject);
            events.SetSelectedGameObject(second.gameObject, new PointerEventData(events));
            Assert.AreEqual(0, highlights);
            events.SetSelectedGameObject(first.gameObject);
            events.SetSelectedGameObject(second.gameObject, new AxisEventData(events));
            Assert.AreEqual(1, highlights);
        }

        [Test]
        public void TrackingLossCancelsPressAndHeldTriggerCannotClickOnRecovery()
        {
            pointer.Step(first, false, true); pointer.Step(first, true, true);
            pointer.Step(null, true, false);
            pointer.Step(first, true, true); pointer.Step(first, false, true);
            Assert.AreEqual(0, firstClicks);
            pointer.Step(first, true, true); pointer.Step(first, false, true);
            Assert.AreEqual(1, firstClicks);
        }

        [Test]
        public void LockedOrHiddenButtonsCannotActivateEvenIfDisabledDuringAPress()
        {
            pointer.Step(first, false, true); pointer.Step(first, true, true);
            first.interactable = false;
            pointer.Step(first, false, true);
            pointer.Step(first, true, true); pointer.Step(first, false, true);
            first.interactable = true;
            pointer.Step(first, true, true); first.gameObject.SetActive(false);
            pointer.Step(first, false, true);
            Assert.AreEqual(0, firstClicks);
        }

        [Test]
        public void DesktopUiSurvivesDisableWithoutSharingOrSynthesizingVrClicks()
        {
            var ui = owner.AddComponent<InputSystemUIInputModule>();
            var actions = FlightHud.ConfigureDesktopInput(ui);
            UiLifecycle(ui, "OnEnable");
            try
            {
                ui.enabled = false;
                UiLifecycle(ui, "OnDisable");
                Assert.IsNotNull(ui.actionsAsset, "The module must not destroy its owned clone");
                ui.enabled = true;
                UiLifecycle(ui, "OnEnable");
                Assert.IsTrue(ui.leftClick.action.enabled);
                Assert.AreSame(actions, ui.leftClick.action.actionMap.asset);
                bool mouse = false, keyboard = false;
                foreach (var binding in actions.bindings)
                {
                    Assert.IsFalse(binding.effectivePath?.StartsWith("<XRController>") == true);
                    mouse |= binding.path == "<Mouse>/leftButton";
                    keyboard |= binding.path?.StartsWith("<Keyboard>") == true;
                }
                Assert.IsTrue(mouse); Assert.IsTrue(keyboard);
                Assert.IsNull(ui.trackedDevicePosition);
            }
            finally { ui.enabled = false; UiLifecycle(ui, "OnDisable"); Object.DestroyImmediate(actions); }
        }

        // В EditMode Unity не вызывает методы жизненного цикла игры автоматически
        // Вызываем методы модуля интерфейса вручную, как в тестах завершения работы XR
        private static void UiLifecycle(InputSystemUIInputModule ui, string name) => typeof(InputSystemUIInputModule)
            .GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(ui, null);

        [Test]
        public void RayUsesWorldSpaceWithARecenteredCockpitAndRejectsTheBackFace()
        {
            var rect = first.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(600, 80);
            rect.localScale = Vector3.one * .001f;
            owner.transform.SetPositionAndRotation(new Vector3(4, 2, -3), Quaternion.Euler(0, 60, 0));
            rect.localPosition = new Vector3(0, 0, 1);
            var center = rect.TransformPoint(rect.rect.center);
            var ray = new Ray(center - rect.forward, rect.forward);
            Assert.IsTrue(VrUiPointer.Hit(rect, ray, 2, out var point));
            Assert.That(Vector3.Distance(center, point), Is.LessThan(.0001f));
            Assert.IsFalse(VrUiPointer.Hit(rect, ray, .5f, out _));
            Assert.IsFalse(VrUiPointer.Hit(rect, new Ray(center + rect.forward, -rect.forward), 2, out _));
            Assert.IsFalse(VrUiPointer.Hit(rect, new Ray(ray.origin + rect.right, ray.direction), 2, out _));
        }
    }
}
