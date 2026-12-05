using TMPro;
using UnityEngine;

namespace TLOW
{
    /// <summary>The team's own pictures used by menus, cutscenes and the colleague: Assets/_Project/Resources/ScreenArt.</summary>
    public class ScreenArt : ScriptableObject
    {
        public Texture2D menuBackground; // bc_menu
        public Texture2D menuHand;       // bc_menu_hand
        public Texture2D menuButtons;    // bc_menu_buttons
        public TMP_FontAsset cursedFont;
        public Texture2D wood;           // bg_wood

        static ScreenArt loaded;
        public static ScreenArt Load()
        {
            if (loaded == null) loaded = Resources.Load<ScreenArt>("ScreenArt");
            if (loaded == null) loaded = CreateInstance<ScreenArt>();
            return loaded;
        }

        /// <summary>The plain green strip of the menu buttons, in texture coordinates.</summary>
        public static readonly Rect ButtonStrip = new Rect(60f / 1920f, 617f / 1080f, 412f / 1920f, 105f / 1080f);
    }
}
