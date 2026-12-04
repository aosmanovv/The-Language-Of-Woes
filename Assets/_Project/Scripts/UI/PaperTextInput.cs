using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace TLOW
{
    /// <summary>Clicks and hover on words of the cursed parchment (words are TMP links).</summary>
    [RequireComponent(typeof(TMP_Text))]
    public class PaperTextInput : MonoBehaviour, IPointerClickHandler, IPointerMoveHandler, IPointerExitHandler
    {
        public GameScreen owner;
        TMP_Text text;

        void Awake() { text = GetComponent<TMP_Text>(); }

        int LinkAt(Vector2 screenPos, Camera cam)
        {
            int li = TMP_TextUtilities.FindIntersectingLink(text, screenPos, cam);
            if (li < 0 || li >= text.textInfo.linkCount) return -1;
            return int.TryParse(text.textInfo.linkInfo[li].GetLinkID(), out int id) ? id : -1;
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (owner == null || e.dragging) return;
            if (e.button == PointerEventData.InputButton.Right) { owner.ToggleFocus(); return; }
            int id = LinkAt(e.position, e.pressEventCamera);
            if (id >= 0) owner.OnWordClicked(id);
        }

        public void OnPointerMove(PointerEventData e)
        {
            if (owner != null) owner.OnWordHover(LinkAt(e.position, e.enterEventCamera));
        }

        public void OnPointerExit(PointerEventData e)
        {
            if (owner != null) owner.OnWordHover(-1);
        }
    }
}
