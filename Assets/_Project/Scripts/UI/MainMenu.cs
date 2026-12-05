using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TLOW
{
    /// <summary>
    /// Main menu. Builds its UI at runtime from four 1920x1080 layers:
    /// background, blurred intro on top of it, the hand with the watch in front, and the buttons.
    /// Intro: blurred picture + hand -> blur fades away -> hand lifts the watch up-right so the eye shows -> buttons slide in.
    /// Click or any key during the intro skips to the end.
    /// </summary>
    public class MainMenu : MonoBehaviour
    {
        [Header("Art (full 1920x1080 layers)")]
        public Sprite background;      // bc_menu
        public Sprite blurredIntro;    // bc_menu_blured_intro
        public Sprite hand;            // bc_menu_hand
        public Sprite buttons;         // bc_menu_buttons
        public TMP_FontAsset font;

        [Header("Scene")]
        public string gameScene = "GameScreen";

        [Header("Animation")]
        public float fadeFromBlack = 0.9f;
        public float holdBlurred = 1.0f;
        public float blurFade = 1.8f;
        [Tooltip("How far the hand moves (pixels of the 1920x1080 picture), right and up")]
        public Vector2 handMove = new Vector2(140f, 40f);
        public float handMoveTime = 1.6f;
        public float buttonsDelay = 0.3f;
        [Tooltip("Gentle idle swing of the watch after the intro")]
        public float idleBob = 4f;

        [Header("Buttons")]
        public string playText = "Get to work";
        public string quitText = "Leave the game";
        public Color labelColor = new Color32(26, 40, 24, 255); // dark green
        public float volume = 0.5f;

        // button areas inside bc_menu_buttons.png (texture pixels, origin bottom-left)
        static readonly Rect PlayRect = new Rect(60, 722, 412, 258);
        const float PlayShadow = 43f; // dark strip under the top button
        static readonly Rect QuitRect = new Rect(60, 617, 412, 105);

        RectTransform stage, handRt, playRt, quitRt, dayRt, volumeRt;
        Image blurImg, fadeImg;
        CanvasGroup playGroup, quitGroup, dayGroup, volumeGroup, titleGroup;
        GameObject dayRow;
        TextMeshProUGUI volumeLabel;
        Vector2 handHome;
        float idleTime;
        bool skip, introDone, leaving;
        AudioSource sfx;

        void Awake()
        {
            BuildUI();
            if (EventSystem.current == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
        }

        void Start()
        {
            Music.Ensure();
            var amb = gameObject.AddComponent<AudioSource>();
            amb.clip = Resources.Load<AudioClip>("Audio/amb_room");
            amb.loop = true;
            amb.volume = volume * 0.6f;
            if (amb.clip != null) amb.Play();
            sfx = gameObject.AddComponent<AudioSource>();
            StartCoroutine(Intro());
        }

        void Update()
        {
            if (!introDone)
            {
                var kb = Keyboard.current; var m = Mouse.current;
                if ((kb != null && kb.anyKey.wasPressedThisFrame) || (m != null && m.leftButton.wasPressedThisFrame)) skip = true;
                return;
            }
            // the watch keeps swinging a little
            if (handRt != null)
            {
                idleTime += Time.unscaledDeltaTime;
                float t = idleTime, w = Mathf.Clamp01(t / 1.5f); // starts from zero, no jump
                handRt.anchoredPosition = handHome + handMove + w * new Vector2(Mathf.Sin(t * 0.9f) * idleBob * 0.5f, Mathf.Sin(t * 1.3f) * idleBob);
            }
        }

        // ---------- intro ----------

        IEnumerator Intro()
        {
            yield return Fade(fadeImg, 1f, 0f, fadeFromBlack);
            yield return Wait(holdBlurred);
            yield return Fade(blurImg, 1f, 0f, blurFade);

            // the hand lifts the watch away from the eye
            Play("sfx_whoosh", 0.25f);
            float t = 0f;
            while (t < handMoveTime && !skip)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.SmoothStep(0f, 1f, t / handMoveTime);
                handRt.anchoredPosition = handHome + handMove * k;
                yield return null;
            }
            handRt.anchoredPosition = handHome + handMove;
            yield return Wait(buttonsDelay);

            // buttons slide out from the left edge
            Play("sfx_paper", 0.6f);
            StartCoroutine(ShowButton(playRt, playGroup, 0f));
            StartCoroutine(ShowButton(quitRt, quitGroup, 0.12f));
            StartCoroutine(ShowButton(dayRt, dayGroup, 0.24f));
            StartCoroutine(ShowButton((RectTransform)titleGroup.transform, titleGroup, 0.24f));
            yield return ShowButton(volumeRt, volumeGroup, 0.36f);
            introDone = true;
        }

        IEnumerator ShowButton(RectTransform rt, CanvasGroup g, float delay)
        {
            if (!skip) yield return Wait(delay);
            Vector2 home = rt.anchoredPosition;
            Vector2 from = home + new Vector2(-120f, 0f);
            float t = 0f, dur = skip ? 0.15f : 0.5f;
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                float k = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / dur), 3f);
                rt.anchoredPosition = Vector2.Lerp(from, home, k);
                g.alpha = k;
                yield return null;
            }
            rt.anchoredPosition = home;
            g.alpha = 1f;
            g.interactable = g.blocksRaycasts = true;
        }

        IEnumerator Fade(Image img, float from, float to, float dur)
        {
            float t = 0f;
            while (t < dur && !skip)
            {
                t += Time.unscaledDeltaTime;
                SetAlpha(img, Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / dur)));
                yield return null;
            }
            SetAlpha(img, to);
        }

        IEnumerator Wait(float s)
        {
            float t = 0f;
            while (t < s && !skip) { t += Time.unscaledDeltaTime; yield return null; }
        }

        static void SetAlpha(Image img, float a)
        {
            var c = img.color; c.a = a; img.color = c;
            img.enabled = a > 0.001f;
        }

        // ---------- buttons ----------

        void OnPlay() => StartGame(1);

        void StartGame(int day)
        {
            if (leaving) return;
            leaving = true;
            GameSettings.NewGame(day);
            Play("sfx_stamp", 0.7f);
            StartCoroutine(Leave(() => SceneManager.LoadScene(gameScene)));
        }

        void OnQuit()
        {
            if (leaving) return;
            leaving = true;
            Play("sfx_paper", 0.7f);
            StartCoroutine(Leave(() =>
            {
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }));
        }

        IEnumerator Leave(System.Action then)
        {
            fadeImg.raycastTarget = true;
            float t = 0f, dur = 0.7f;
            var amb = GetComponent<AudioSource>();
            float v0 = amb != null ? amb.volume : 0f;
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / dur);
                SetAlpha(fadeImg, k);
                if (amb != null) amb.volume = v0 * (1f - k);
                yield return null;
            }
            then();
        }

        void Play(string clip, float vol)
        {
            var c = Resources.Load<AudioClip>("Audio/" + clip);
            if (c != null && sfx != null) sfx.PlayOneShot(c, vol * volume * 2f);
        }

        // ---------- UI ----------

        void BuildUI()
        {
            var canvasGo = new GameObject("MenuCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            var black = Layer("Black", canvasGo.transform, null);
            Stretch(black.rectTransform);
            black.color = Color.black;

            stage = new GameObject("Stage", typeof(RectTransform)).GetComponent<RectTransform>();
            stage.SetParent(canvasGo.transform, false);
            stage.sizeDelta = new Vector2(1920, 1080);

            Full(Layer("Background", stage, background));
            blurImg = Layer("BlurredIntro", stage, blurredIntro);
            Full(blurImg);
            var handImg = Layer("Hand", stage, hand);
            handRt = handImg.rectTransform;
            Full(handImg);
            handHome = handRt.anchoredPosition;

            playRt = MakeButton("Play", PlayRect, playText, 64f, PlayShadow, OnPlay, out playGroup);
            quitRt = MakeButton("Quit", QuitRect, quitText, 44f, 0f, OnQuit, out quitGroup);

            dayRt = MakeButton("Days", QuitRect, "Choose a day", 44f, 0f, () => dayRow.SetActive(!dayRow.activeSelf), out dayGroup);
            dayRt.anchoredPosition = At(266f, 665f);
            quitRt.anchoredPosition = At(266f, 425f); // "leave" goes last
            volumeRt = MakeButton("Volume", QuitRect, GameSettings.VolumeLabel, 44f, 0f, () =>
            {
                GameSettings.CycleVolume();
                volumeLabel.text = GameSettings.VolumeLabel;
            }, out volumeGroup);
            volumeRt.anchoredPosition = At(266f, 545f);
            volumeLabel = volumeRt.GetComponentInChildren<TextMeshProUGUI>();

            dayRow = new GameObject("DayRow", typeof(RectTransform));
            dayRow.transform.SetParent(stage, false);
            for (int d = 1; d <= 7; d++)
            {
                int day = d;
                var rt = MakeButton("Day" + d, QuitRect, d.ToString(), 44f, 0f, () => StartGame(day), out var g);
                rt.SetParent(dayRow.transform, false);
                rt.sizeDelta = new Vector2(78f, 90f);
                rt.anchoredPosition = At(100f + (d - 1) * 86f, 315f);
                var label = rt.GetComponentInChildren<TextMeshProUGUI>();
                label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
                label.color = new Color32(232, 220, 192, 255);
                g.alpha = 1f;
                g.interactable = g.blocksRaycasts = true;
            }
            dayRow.SetActive(false);

            var title = new GameObject("Title", typeof(RectTransform), typeof(CanvasGroup));
            title.transform.SetParent(stage, false);
            titleGroup = title.GetComponent<CanvasGroup>();
            titleGroup.alpha = 0f;
            titleGroup.blocksRaycasts = false;
            Heading(title.transform, ScreenArt.Load().cursedFont, "THE LANGUAGE OF WOES", At(500f, 175f), new Vector2(880f, 100f), 72f);
            Heading(title.transform, font, "The Language of Woes", At(500f, 90f), new Vector2(880f, 60f), 40f);

            fadeImg = Layer("Fade", canvasGo.transform, null);
            Stretch(fadeImg.rectTransform);
            fadeImg.color = Color.black;
            fadeImg.raycastTarget = false;
        }

        /// <summary>A point of the 1920x1080 picture (origin bottom-left) on the centred stage.</summary>
        static Vector2 At(float x, float y) => new Vector2(x - 960f, y - 540f);

        static void Heading(Transform parent, TMP_FontAsset face, string text, Vector2 position, Vector2 size, float fontSize)
        {
            var t = new GameObject("Heading", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            t.rectTransform.SetParent(parent, false);
            t.rectTransform.anchoredPosition = position;
            t.rectTransform.sizeDelta = size;
            if (face != null) t.font = face;
            t.text = text;
            t.enableAutoSizing = true;
            t.fontSizeMin = 20f;
            t.fontSizeMax = fontSize;
            t.alignment = TextAlignmentOptions.Left;
            t.color = new Color32(232, 220, 192, 255);
            t.raycastTarget = false;
        }

        RectTransform MakeButton(string name, Rect r, string label, float size, float shadow, UnityEngine.Events.UnityAction onClick, out CanvasGroup group)
        {
            Sprite s = buttons != null ? Sprite.Create(buttons.texture, ClampRect(r, buttons.texture), new Vector2(0.5f, 0.5f), 100f) : null;
            var img = Layer(name, stage, s);
            if (s == null) img.color = new Color(0.25f, 0.33f, 0.22f);
            img.raycastTarget = true; // the button must catch clicks
            var rt = img.rectTransform;
            rt.sizeDelta = r.size;
            rt.anchoredPosition = r.center - new Vector2(960f, 540f); // texture pixels -> stage (centred)

            var btn = img.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(onClick);
            var hover = img.gameObject.AddComponent<HoverScale>();
            hover.hoverScale = 1.05f;
            var trigger = img.gameObject.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ => { if (!leaving) Play("sfx_hover", 0.5f); });
            trigger.triggers.Add(enter);

            var txt = new GameObject("Label", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            txt.rectTransform.SetParent(rt, false);
            txt.rectTransform.anchorMin = Vector2.zero;
            txt.rectTransform.anchorMax = Vector2.one;
            txt.rectTransform.offsetMin = new Vector2(24, 10 + shadow); // centre on the green part, not the shadow under it
            txt.rectTransform.offsetMax = new Vector2(-24, -10);
            if (font != null) txt.font = font;
            txt.text = label;
            txt.fontSize = size;
            txt.enableAutoSizing = true;
            txt.fontSizeMin = 20;
            txt.fontSizeMax = size;
            txt.alignment = TextAlignmentOptions.Center;
            txt.color = labelColor;
            txt.raycastTarget = false;

            group = img.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = group.blocksRaycasts = false;
            return rt;
        }

        static Rect ClampRect(Rect r, Texture2D tex)
        {
            r.xMin = Mathf.Max(0, r.xMin); r.yMin = Mathf.Max(0, r.yMin);
            r.xMax = Mathf.Min(tex.width, r.xMax); r.yMax = Mathf.Min(tex.height, r.yMax);
            return r;
        }

        static Image Layer(string name, Transform parent, Sprite s)
        {
            var img = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
            img.rectTransform.SetParent(parent, false);
            img.sprite = s;
            img.raycastTarget = false;
            return img;
        }

        static void Full(Image img)
        {
            img.rectTransform.sizeDelta = new Vector2(1920, 1080);
            img.rectTransform.anchoredPosition = Vector2.zero;
        }

        static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }
    }
}
