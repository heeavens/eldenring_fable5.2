using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Ashfall
{
    /// <summary>Forwards pointer hover and click on a UI element to plain delegates.</summary>
    public class UiHotspot : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        public int index;
        public Action<int> Entered;
        public Action<int> Exited;
        /// <summary>Second argument is true for a right click, which menus treat as the alternate action.</summary>
        public Action<int, bool> Clicked;

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (Entered != null) Entered(index);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (Exited != null) Exited(index);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (Clicked == null) return;
            if (eventData.button == PointerEventData.InputButton.Middle) return;
            Clicked(index, eventData.button == PointerEventData.InputButton.Right);
        }
    }
}
