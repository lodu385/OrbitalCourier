using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OrbitalCourier
{
    // Для каждой руки запоминаем нажатую кнопку и отменяем нажатие при отпускании над другой кнопкой
    // При потере отслеживания тоже отменяем нажатие, чтобы удерживаемый курок не сработал при восстановлении связи
    public sealed class VrUiPointer
    {
        private readonly PointerEventData data;
        private Button hovered, pressed;
        private bool held, armed;

        public VrUiPointer(EventSystem events, int id)
        {
            data = new PointerEventData(events) { pointerId = id, button = PointerEventData.InputButton.Left };
        }

        public bool Step(Button target, bool trigger, bool available)
        {
            if (!available) { Cancel(); return false; }
            if (!Usable(target)) target = null;
            if (hovered != target)
            {
                if (hovered != null) ExecuteEvents.Execute(hovered.gameObject, data, ExecuteEvents.pointerExitHandler);
                hovered = target;
                if (hovered != null) ExecuteEvents.Execute(hovered.gameObject, data, ExecuteEvents.pointerEnterHandler);
            }
            bool click = false;
            if (!trigger)
            {
                var released = pressed;
                click = held && released != null && released == target && Usable(released);
                Release(); held = false; armed = true;
                if (click) ExecuteEvents.Execute(released.gameObject, data, ExecuteEvents.pointerClickHandler);
            }
            else
            {
                if (!held && armed && target != null)
                {
                    pressed = target;
                    ExecuteEvents.Execute(pressed.gameObject, data, ExecuteEvents.pointerDownHandler);
                }
                held = true;
            }
            return click;
        }

        public void Cancel()
        {
            Release();
            if (hovered != null) ExecuteEvents.Execute(hovered.gameObject, data, ExecuteEvents.pointerExitHandler);
            hovered = null; held = false; armed = false;
        }

        private void Release()
        {
            if (pressed != null) ExecuteEvents.Execute(pressed.gameObject, data, ExecuteEvents.pointerUpHandler);
            pressed = null;
        }

        private static bool Usable(Button button) => button != null && button.isActiveAndEnabled && button.IsInteractable();

        public static bool Hit(RectTransform rect, Ray ray, float maxDistance, out Vector3 point)
        {
            point = default;
            if (Vector3.Dot(ray.direction, rect.forward) <= 0
                || !new Plane(rect.forward, rect.position).Raycast(ray, out float distance)
                || distance < 0 || distance > maxDistance) return false;
            point = ray.GetPoint(distance);
            return rect.rect.Contains(rect.InverseTransformPoint(point));
        }
    }
}
