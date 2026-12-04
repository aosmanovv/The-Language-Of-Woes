using UnityEngine;
using UnityEngine.EventSystems;

namespace TLOW
{
    /// <summary>Click on a glowing symbol in the book (index 0..25), or on the answer line (index -1 = erase).</summary>
    public class GlyphClick : MonoBehaviour, IPointerClickHandler
    {
        public GameScreen owner;
        public int index;

        public void OnPointerClick(PointerEventData e)
        {
            if (owner != null) owner.OnGlyphClicked(index, e.button == PointerEventData.InputButton.Right);
        }
    }
}
