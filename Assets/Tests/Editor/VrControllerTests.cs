using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.XR.Haptics;
using UnityEngine.InputSystem.XR;
using NativeTouch = Unity.XR.Oculus.Input.OculusTouchController;
using OpenXrTouch = UnityEngine.XR.OpenXR.Features.Interactions.OculusTouchControllerProfile.OculusTouchController;

namespace OrbitalCourier.Tests
{
    public class VrControllerTests : InputTestFixture
    {
        private VrControllerInput input;
        private bool layoutRegistered;
        public override void TearDown() { input?.Dispose(); input = null; layoutRegistered = false; base.TearDown(); }

        private InputDevice Connect(bool openxr, string hand)
        {
            if (!layoutRegistered)
            {
                if (openxr)
                {
                    InputSystem.RegisterLayout<UnityEngine.XR.OpenXR.Input.HapticControl>("Haptic");
                    InputSystem.RegisterLayout<PoseControl>("Pose");
                    InputSystem.RegisterLayout<OpenXrTouch>();
                }
                else InputSystem.RegisterLayout<NativeTouch>();
                layoutRegistered = true;
            }
            var device = InputSystem.AddDevice("OculusTouchController");
            InputSystem.SetDeviceUsage(device, hand);
            Set(device.GetChildControl<Vector3Control>("devicePosition"), new Vector3(.2f, -.3f, .4f));
            Set(device.GetChildControl<QuaternionControl>("deviceRotation"), Quaternion.Euler(10, 20, 0));
            Set(device.GetChildControl<IntegerControl>("trackingState"), 3);
            Set(device.GetChildControl<ButtonControl>("isTracked"), 1);
            return device;
        }

        [Test]
        public unsafe void OculusImpulseTargetsOnlyTheSelectedTrackedController()
        {
            input = new VrControllerInput();
            var left = Connect(false, "LeftHand");
            var right = Connect(false, "RightHand");
            input.Sample(true);
            var recipients = new System.Collections.Generic.List<int>();
            var impulseType = default(SendHapticImpulseCommand).typeStatic;
            long? Record(InputDevice device, InputDeviceCommand* command)
            {
                if (command->type != impulseType) return null;
                recipients.Add(device.deviceId);
                return InputDeviceCommand.GenericSuccess;
            }
            InputSystem.onDeviceCommand += Record;
            try
            {
                input.Right.Pulse(.22f, .045f);
                input.Left.Pulse(.22f, .045f);
                input.Sample(false);
                input.Left.Pulse(.22f, .045f);
            }
            finally { InputSystem.onDeviceCommand -= Record; }
            CollectionAssert.AreEqual(new[] { right.deviceId, left.deviceId }, recipients);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SerializedBindingsResolveLateControllersAndSeparateHands(bool openxr)
        {
            input = new VrControllerInput();
            var left = Connect(openxr, "LeftHand");
            var right = Connect(openxr, "RightHand");
            Set(left.GetChildControl<Vector2Control>("thumbstick"), new Vector2(1, 0));
            Set(right.GetChildControl<AxisControl>("trigger"), 1);
            input.Sample(true);
            Assert.IsTrue(input.Left.Tracked); Assert.IsTrue(input.Right.Tracked);
            Assert.AreEqual(Vector2.right, input.Left.Movement);
            Assert.AreEqual(Vector2.zero, input.Right.Movement);
            Assert.IsFalse(input.Left.Trigger); Assert.IsTrue(input.Right.Trigger);
            Assert.That(Vector3.Distance(input.Left.Position, new Vector3(.2f, -.3f, .4f)), Is.LessThan(.001f));
            Assert.That(Quaternion.Angle(input.Left.Rotation, Quaternion.Euler(10, 20, 0)), Is.LessThan(.01f));
            Set(right.GetChildControl<ButtonControl>("secondaryButton"), 1);
            input.Sample(true);
            Assert.IsTrue(input.Right.SecondaryPressed, "B pauses without using the reserved Meta button");
            Assert.IsFalse(input.Left.SecondaryPressed);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LostTrackingAndHeadsetReadinessClearInputAndRequireFreshButtonPress(bool openxr)
        {
            input = new VrControllerInput();
            var left = Connect(openxr, "LeftHand");
            Set(left.GetChildControl<Vector2Control>("thumbstick"), Vector2.one);
            input.Sample(true);
            Assert.That(input.Left.Movement.magnitude, Is.EqualTo(1).Within(.001f));
            Set(left.GetChildControl<IntegerControl>("trackingState"), 2);
            input.Sample(true);
            Assert.IsFalse(input.Left.Tracked); Assert.AreEqual(Vector2.zero, input.Left.Movement);
            Set(left.GetChildControl<ButtonControl>("secondaryButton"), 1);
            Set(left.GetChildControl<IntegerControl>("trackingState"), 3);
            input.Sample(true);
            Assert.IsTrue(input.Left.Tracked); Assert.IsFalse(input.Left.SecondaryPressed);
            input.Sample(false);
            Assert.IsFalse(input.Left.Tracked); Assert.AreEqual(Vector2.zero, input.Left.Movement);
            input.Sample(true);
            InputSystem.RemoveDevice(left);
            input.Sample(true);
            Assert.IsFalse(input.Left.Tracked); Assert.AreEqual(Vector2.zero, input.Left.Movement);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LeftTriggerRequiresANewPressAfterMenuUseOrTrackingLoss(bool openxr)
        {
            input = new VrControllerInput();
            var left = Connect(openxr, "LeftHand").GetChildControl<AxisControl>("trigger");
            var right = Connect(openxr, "RightHand").GetChildControl<AxisControl>("trigger");
            input.Sample(true);
            Set(right, 1);
            input.Sample(true);
            Assert.IsFalse(input.Left.TriggerPressed);

            Set(left, 1);
            input.Sample(true);
            Assert.IsTrue(input.Left.TriggerPressed);
            input.Sample(true);
            Assert.IsFalse(input.Left.TriggerPressed);
            input.Sample(false);
            input.Sample(true);
            Assert.IsFalse(input.Left.TriggerPressed);

            Set(left, 0);
            input.Sample(true);
            Assert.IsFalse(input.Left.TriggerPressed);
            Set(left, 1);
            input.Sample(true);
            Assert.IsTrue(input.Left.TriggerPressed);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void StickRestDoesNotDriftAndAimMatchesTheProvider(bool openxr)
        {
            input = new VrControllerInput();
            var left = Connect(openxr, "LeftHand");
            Set(left.GetChildControl<Vector2Control>("thumbstick"), new Vector2(.07f, -.03f));
            if (openxr)
            {
                Set(left.GetChildControl<Vector3Control>("pointerPosition"), new Vector3(.4f, .1f, .8f));
                Set(left.GetChildControl<QuaternionControl>("pointerRotation"), Quaternion.Euler(20, 0, 0));
            }
            input.Sample(true);
            Assert.AreEqual(Vector2.zero, input.Left.Movement);
            Assert.That(Vector3.Distance(input.Left.AimPosition, openxr ? new Vector3(.4f, .1f, .8f) : input.Left.Position), Is.LessThan(.001f));
            Assert.That(Quaternion.Angle(input.Left.AimRotation, openxr ? Quaternion.Euler(20, 0, 0) : input.Left.Rotation), Is.LessThan(.01f));
        }
    }
}
