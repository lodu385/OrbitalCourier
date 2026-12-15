using UnityEngine;

namespace OrbitalCourier
{
    public interface IMotionOutput
    {
        void SetPose(float pitch, float roll);
    }

    /// <summary>Предварительный показ наклона без подключения к оборудованию и отправки команд</summary>
    public sealed class MotionPreview : IMotionOutput
    {
        public float Pitch { get; private set; }
        public float Roll { get; private set; }
        public void SetPose(float pitch, float roll) { Pitch = pitch; Roll = roll; }
    }

    public sealed class MotionFilter
    {
        public float Pitch { get; private set; }
        public float Roll { get; private set; }
        // Небольшие углы выбраны для показа наклона и не задают пределов движения кресла
        public void Tick(Vector2 input, float dt, IMotionOutput output)
        {
            Pitch = Mathf.MoveTowards(Pitch, -Mathf.Clamp(input.y, -1, 1) * 4, 8 * dt);
            Roll = Mathf.MoveTowards(Roll, -Mathf.Clamp(input.x, -1, 1) * 6, 8 * dt);
            output.SetPose(Pitch, Roll);
        }
    }
}
