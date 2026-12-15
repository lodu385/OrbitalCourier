using System;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OrbitalCourier
{
    public sealed class MenuButton : Button
    {
        public event Action Highlighted;

        public override void OnPointerEnter(PointerEventData eventData)
        {
            base.OnPointerEnter(eventData);
            if (IsInteractable()) Highlighted?.Invoke();
        }

        public override void OnSelect(BaseEventData eventData)
        {
            base.OnSelect(eventData);
            // Озвучиваем переход стрелкой или стиком, пропуская автоматический выбор при открытии меню
            if (eventData is AxisEventData && IsInteractable()) Highlighted?.Invoke();
        }
    }
}
