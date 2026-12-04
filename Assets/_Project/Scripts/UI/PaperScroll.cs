using UnityEngine;
using UnityEngine.EventSystems;

namespace TLOW
{
    /// <summary>Mouse wheel and drag slide the parchment up and down.</summary>
    public class PaperScroll : MonoBehaviour, IScrollHandler, IBeginDragHandler, IDragHandler, IPointerClickHandler
    {
        public GameScreen owner;
        public float wheelStep = 90f;

        public void OnScroll(PointerEventData e)
        {
            if (owner == null || Mathf.Approximately(e.scrollDelta.y, 0f)) return;
            owner.ScrollPaper(e.scrollDelta.y < 0f ? wheelStep : -wheelStep);
        }

        public void OnBeginDrag(PointerEventData e) { }

        public void OnPointerClick(PointerEventData e)
        {
            if (owner != null && !e.dragging && e.button == PointerEventData.InputButton.Right) owner.ToggleFocus();
        }

        public void OnDrag(PointerEventData e)
        {
            if (owner != null) owner.DragPaper(e.delta.y);
        }
    }
}
