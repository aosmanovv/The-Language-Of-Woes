using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace TLOW
{
    // Full screen panels: day start, day report, pause, firing and victory.
    public partial class GameScreen
    {
        static readonly Color Cream = new Color32(232, 220, 192, 255);

        class UiScreen
        {
            public GameObject go;
            public CanvasGroup group;
            public RectTransform root, page;
            public int choice = -1;
        }

        struct DayTotal { public int day, correct, total; }
        readonly List<DayTotal> weekLog = new List<DayTotal>();
        int dayFirstResult;
        UiScreen lingering, pauseScreen;

        static readonly string[] FullDayNames = { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" };
        static string FullDay(int day) => FullDayNames[(Mathf.Max(1, day) - 1) % FullDayNames.Length];

        static string Clock(int seconds) => (seconds / 60) + ":" + (seconds % 60).ToString("00");

        // ---- building blocks ----
        UiScreen NewScreen(string name, bool wooden, float cover = 1f)
        {
            var s = new UiScreen();
            s.root = RT(name, canvas.transform);
            Stretch(s.root);
            s.root.SetAsLastSibling();
            s.go = s.root.gameObject;
            s.group = s.go.AddComponent<CanvasGroup>();
            var block = Img("Block", s.root, null);
            block.color = new Color(0.04f, 0.02f, 0.02f, cover);
            block.raycastTarget = true;
            Stretch(block.rectTransform);
            if (wooden) Wood(s.root, new Color(0.7f, 0.65f, 0.65f, 1f));
            s.page = RT("Page", s.root);
            s.page.anchorMin = s.page.anchorMax = new Vector2(0.5f, 0.5f);
            s.page.sizeDelta = new Vector2(1920f, 1080f);
            return s;
        }

        /// <summary>The wooden desk top, stretched over the whole parent.</summary>
        void Wood(Transform parent, Color tint)
        {
            var art = ScreenArt.Load();
            var rt = RT("Wood", parent);
            Stretch(rt);
            if (art.wood != null)
            {
                var raw = rt.gameObject.AddComponent<RawImage>();
                raw.texture = art.wood;
                raw.color = tint;
                raw.raycastTarget = false;
            }
            else
            {
                var img = rt.gameObject.AddComponent<Image>();
                img.sprite = bgWood;
                img.color = tint;
                img.raycastTarget = false;
            }
        }

        void Card(Transform parent, float x, float y, float w, float h)
        {
            var img = Img("Card", parent, taskPaper);
            if (taskPaper == null) img.color = new Color32(224, 196, 160, 255);
            PlaceCenter(img.rectTransform, x, y, w, h);
        }

        TextMeshProUGUI Line(Transform parent, string text, float x, float y, float w, float h, float size, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.Center)
        {
            var t = Txt("Line", parent, handFont, size, color, align);
            PlaceCenter(t.rectTransform, x, y, w, h);
            t.enableAutoSizing = true;
            t.fontSizeMin = 16f;
            t.fontSizeMax = size;
            t.text = text;
            return t;
        }

        TextMeshProUGUI Press(Transform parent, string label, float x, float y, float w, float h, System.Action action)
        {
            var art = ScreenArt.Load();
            var rt = RT("Button " + label, parent);
            PlaceCenter(rt, x, y, w, h);
            Graphic plate;
            if (art.menuButtons != null)
            {
                var raw = rt.gameObject.AddComponent<RawImage>();
                raw.texture = art.menuButtons;
                raw.uvRect = ScreenArt.ButtonStrip;
                plate = raw;
            }
            else
            {
                var img = rt.gameObject.AddComponent<Image>();
                img.color = new Color32(60, 76, 55, 255);
                plate = img;
            }
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = plate;
            var nav = b.navigation; nav.mode = Navigation.Mode.None; b.navigation = nav;
            b.onClick.AddListener(() =>
            {
                Sfx("sfx_stamp", 0.5f);
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
                action();
            });
            rt.gameObject.AddComponent<HoverScale>().hoverScale = 1.05f;
            var t = Txt("Label", rt, handFont, 46, Cream, TextAlignmentOptions.Center);
            Stretch(t.rectTransform);
            t.margin = new Vector4(16f, 4f, 16f, 10f);
            t.enableAutoSizing = true;
            t.fontSizeMin = 18f;
            t.fontSizeMax = 46f;
            t.text = label;
            return t;
        }

        IEnumerator FadeGroup(CanvasGroup g, float from, float to, float dur)
        {
            float t = 0f;
            while (t < dur && g != null)
            {
                t += Time.unscaledDeltaTime;
                g.alpha = Mathf.Lerp(from, to, t / dur);
                yield return null;
            }
            if (g != null) g.alpha = to;
        }

        /// <summary>Fades a screen in over the previous one, which is then thrown away.</summary>
        IEnumerator Open(UiScreen s)
        {
            Sfx("sfx_paper", 0.6f);
            yield return StartCoroutine(FadeGroup(s.group, 0f, 1f, 0.45f));
            if (lingering != null && lingering != s) Destroy(lingering.go);
            lingering = s;
            SetAlpha(dark, 0f);
            dark.raycastTarget = false;
        }

        IEnumerator WaitChoice(UiScreen s)
        {
            while (s.choice < 0) yield return null;
        }

        IEnumerator Close(UiScreen s)
        {
            yield return StartCoroutine(FadeGroup(s.group, 1f, 0f, 0.4f));
            if (lingering == s) lingering = null;
            Destroy(s.go);
        }

        // ---- welcome memo ----
        /// <summary>A letter shown once per game before the first day; the day screen then fades in over it.</summary>
        IEnumerator WelcomeScreen()
        {
            var memo = Dialogues.Welcome;
            if (memo == null || !GameSettings.Explained.Add("welcome")) yield break;
            var s = NewScreen("Welcome", true);
            Card(s.page, 960f, 540f, 1560f, 1040f);
            Line(s.page, memo.title, 960f, 865f, 1100f, 100f, 58f, Ink);
            var body = Line(s.page, "", 960f, 580f, 1080f, 440f, 36f, Ink);
            var signature = Line(s.page, "", 960f, 325f, 1000f, 45f, 28f, CursedInk);
            var button = Press(s.page, "", 960f, 215f, 460f, 115f, () => s.choice = 0);
            for (int i = 0; i < memo.pages.Length; i++)
            {
                bool last = i == memo.pages.Length - 1;
                body.text = memo.pages[i].lines == null ? "" : string.Join("\n\n", memo.pages[i].lines);
                signature.text = last ? memo.ps : "";
                button.text = last ? memo.button : memo.next;
                if (i == 0) yield return StartCoroutine(Open(s));
                s.choice = -1;
                yield return StartCoroutine(WaitChoice(s));
            }
        }

        // ---- day start ----
        IEnumerator DayStartScreen()
        {
            dayFirstResult = results.Count;
            var s = NewScreen("DayStart", true);
            Card(s.page, 960f, 540f, 1400f, 960f);
            Line(s.page, "Day " + week + " - " + FullDay(week), 960f, 820f, 1000f, 120f, 90f, Ink);
            Line(s.page, "Items to appraise: " + ItemsToday + "        Time: " + Clock(Mathf.CeilToInt(timeLeft)), 960f, 685f, 1000f, 70f, 48f, Ink);
            Line(s.page, "A note from the boss:", 960f, 575f, 900f, 50f, 34f, Ink);
            Line(s.page, Dialogues.BossNote(week), 960f, 465f, 900f, 150f, 42f, CursedInk);
            Press(s.page, "Start the shift", 960f, 270f, 480f, 120f, () => s.choice = 0);
            yield return StartCoroutine(Open(s));
            yield return StartCoroutine(WaitChoice(s));
            yield return StartCoroutine(Close(s));
        }

        // ---- day report ----
        IEnumerator DayReportScreen(bool passed, bool perfect, bool lastDay)
        {
            var s = NewScreen("DayReport", true);
            Card(s.page, 960f, 540f, 1560f, 1040f);
            Line(s.page, FullDay(week) + " - day report", 960f, 885f, 1100f, 90f, 66f, Ink);
            Line(s.page, "Correct verdicts: " + correctToday + " of " + itemsDone, 960f, 800f, 1000f, 60f, 44f, Ink);

            float y = 715f;
            for (int i = dayFirstResult; i < results.Count; i++, y -= 72f)
            {
                var r = results[i];
                bool lost = r.playerVerdict == "NOT APPROVED";
                string outcome = lost ? "not approved" : r.correct ? "correct" : "wrong";
                var color = r.correct ? new Color32(44, 110, 46, 255) : new Color32(155, 32, 28, 255);
                Line(s.page, r.itemName, 660f, y, 540f, 60f, 38f, Ink, TextAlignmentOptions.Left);
                Line(s.page, lost ? "-" : r.playerVerdict, 1080f, y, 240f, 60f, 38f, Ink);
                Line(s.page, outcome, 1360f, y, 270f, 60f, 38f, color, TextAlignmentOptions.Right);
            }

            string footer = Dialogues.Text(!passed ? "report_failed" : perfect ? "report_perfect" : "report_passed");
            Line(s.page, footer, 960f, 335f, 1100f, 60f, 38f, CursedInk);
            Press(s.page, passed && !lastDay ? "Next day" : "Continue", 960f, 215f, 460f, 115f, () => s.choice = 0);
            yield return StartCoroutine(Open(s));
            yield return StartCoroutine(Explain("report"));
            yield return StartCoroutine(WaitChoice(s));
        }

        // ---- cutscenes ----
        struct Shot
        {
            public Rect view;      // part of the menu picture, 0..1
            public bool menuArt;   // false: the desk (wood + cursed sheet)
            public bool hand;
            public Color tint;
            public string text;
        }

        static Shot Portrait(Rect view, bool hand, Color tint, string text) => new Shot { view = view, menuArt = true, hand = hand, tint = tint, text = text };
        static readonly Rect WholePicture = new Rect(0f, 0f, 1f, 1f);
        static readonly Rect EyeCloseUp = new Rect(0.30f, 0.38f, 0.40f, 0.40f);

        RawImage Layer(Transform parent, Texture2D tex, Rect uv, Color tint)
        {
            var rt = RT("Picture", parent);
            PlaceCenter(rt, 960f, 540f, 1920f, 1080f);
            var raw = rt.gameObject.AddComponent<RawImage>();
            raw.texture = tex;
            raw.uvRect = uv;
            raw.color = tint;
            raw.raycastTarget = false;
            return raw;
        }

        /// <summary>Drawn frames with a caption; a click turns to the next one. Ends on the last frame.</summary>
        IEnumerator Cutscene(UiScreen s, Shot[] shots)
        {
            var art = ScreenArt.Load();
            for (int i = 0; i < shots.Length; i++)
            {
                var shot = shots[i];
                var frame = RT("Frame", s.page);
                Stretch(frame);
                var g = frame.gameObject.AddComponent<CanvasGroup>();
                var picture = RT("Art", frame);
                Stretch(picture);
                if (shot.menuArt && art.menuBackground != null)
                {
                    Layer(picture, art.menuBackground, shot.view, shot.tint);
                    if (shot.hand && art.menuHand != null)
                        Layer(picture, art.menuHand, WholePicture, shot.tint).rectTransform.anchoredPosition += new Vector2(140f, 40f);
                }
                else
                {
                    Wood(picture, shot.tint);
                    if (cursedPaper != null)
                    {
                        var sheet = Img("Sheet", picture, cursedPaper);
                        sheet.color = shot.tint;
                        PlaceCenter(sheet.rectTransform, 960f, 640f, cursedPaper.rect.width, cursedPaper.rect.height);
                    }
                }
                var strip = Img("Strip", frame, null);
                strip.color = new Color(0.04f, 0.02f, 0.02f, 0.82f);
                PlaceCenter(strip.rectTransform, 960f, 155f, 1920f, 310f);
                bool last = i == shots.Length - 1;
                Line(frame, shot.text, 960f, 210f, 1600f, 140f, 52f, Cream);
                if (!last) Line(frame, "click to continue", 1700f, 40f, 360f, 40f, 28f, new Color(0.9f, 0.85f, 0.75f, 0.55f));

                bool clicked = false;
                var catcher = Img("Catcher", frame, null);
                catcher.color = Color.clear;
                catcher.raycastTarget = true;
                Stretch(catcher.rectTransform);
                catcher.gameObject.AddComponent<Button>().onClick.AddListener(() => clicked = true);

                float t = 0f;
                while (t < 0.5f || (!clicked && !last))
                {
                    t += Time.unscaledDeltaTime;
                    g.alpha = Mathf.Clamp01(t / 0.5f);
                    picture.localScale = Vector3.one * (1f + Mathf.Min(t, 12f) * 0.006f); // a slow push in
                    if (t < 0.5f) clicked = false;
                    yield return null;
                }
                g.alpha = 1f;
                if (last) Destroy(catcher.gameObject);
                else Destroy(frame.gameObject, 0.01f);
            }
        }

        IEnumerator Fired(string reason)
        {
            var s = NewScreen("Fired", false);
            Sfx("sfx_blackout", 0.9f);
            yield return StartCoroutine(Open(s));
            var red = new Color(0.8f, 0.45f, 0.45f, 1f);
            yield return StartCoroutine(Cutscene(s, new[]
            {
                Portrait(EyeCloseUp, false, Color.white, reason),
                new Shot { tint = new Color(0.45f, 0.35f, 0.35f, 1f), text = Dialogues.Text("fired_desk") },
                Portrait(WholePicture, true, red, Dialogues.Text("fired_final"))
            }));
            Press(s.page, "Try again", 730f, 80f, 400f, 105f, () => s.choice = 0);
            Press(s.page, "Main menu", 1190f, 80f, 400f, 105f, () => s.choice = 1);
            yield return StartCoroutine(WaitChoice(s));
            GameSettings.PickedDay = 1;
            SceneManager.LoadScene(s.choice == 0 ? SceneManager.GetActiveScene().name : menuScene);
        }

        IEnumerator Victory()
        {
            var s = NewScreen("Victory", false);
            Sfx("sfx_correct", 0.9f);
            yield return StartCoroutine(Open(s));
            var warm = new Color(1f, 0.93f, 0.8f, 1f);
            yield return StartCoroutine(Cutscene(s, new[]
            {
                Portrait(WholePicture, true, Color.white, Dialogues.Text("victory_1")),
                Portrait(EyeCloseUp, false, warm, Dialogues.Text("victory_2")),
                Portrait(WholePicture, true, warm, Dialogues.Text("victory_final"))
            }));
            Press(s.page, "My week", 960f, 80f, 400f, 105f, () => s.choice = 0);
            yield return StartCoroutine(WaitChoice(s));

            var sum = NewScreen("WeekSummary", true);
            Card(sum.page, 960f, 540f, 1500f, 1040f);
            Line(sum.page, "Your week", 960f, 885f, 1000f, 90f, 70f, Ink);
            int correct = 0, total = 0;
            float y = 780f;
            foreach (var d in weekLog)
            {
                Line(sum.page, FullDay(d.day), 760f, y, 420f, 56f, 40f, Ink, TextAlignmentOptions.Left);
                Line(sum.page, d.correct + " of " + d.total + " correct", 1170f, y, 420f, 56f, 40f, Ink, TextAlignmentOptions.Right);
                correct += d.correct;
                total += d.total;
                y -= 66f;
            }
            Line(sum.page, "Total: " + correct + " of " + total, 960f, 300f, 800f, 60f, 46f, CursedInk);
            Press(sum.page, "Credits", 960f, 200f, 400f, 105f, () => sum.choice = 0);
            yield return StartCoroutine(Open(sum));
            yield return StartCoroutine(WaitChoice(sum));

            var credits = NewScreen("Credits", true);
            Card(credits.page, 960f, 540f, 1500f, 1040f);
            Line(credits.page, "The Language of Woes", 960f, 860f, 1100f, 100f, 72f, Ink);
            Line(credits.page, Dialogues.Credits,
                960f, 540f, 1100f, 470f, 42f, Ink);
            Press(credits.page, "Main menu", 960f, 200f, 400f, 105f, () => credits.choice = 0);
            yield return StartCoroutine(Open(credits));
            yield return StartCoroutine(WaitChoice(credits));
            SceneManager.LoadScene(menuScene);
        }

        // ---- pause ----
        void SetPaused(bool on)
        {
            paused = on;
            busy = on; // blocks words, stamps, loupe and cheats
            if (pauseScreen != null) { Destroy(pauseScreen.go); pauseScreen = null; }
            if (!on) return;
            var s = pauseScreen = NewScreen("Pause", false, 0.9f);
            Card(s.page, 960f, 540f, 980f, 820f);
            Line(s.page, "Paused", 960f, 785f, 600f, 100f, 76f, Ink);
            Press(s.page, "Continue", 960f, 635f, 460f, 115f, () => SetPaused(false));
            TextMeshProUGUI volume = null;
            volume = Press(s.page, GameSettings.VolumeLabel, 960f, 495f, 460f, 115f, () =>
            {
                GameSettings.CycleVolume();
                volume.text = GameSettings.VolumeLabel;
            });
            Press(s.page, "Main menu", 960f, 355f, 460f, 115f, () => SceneManager.LoadScene(menuScene));
            Line(s.page, "Esc - continue", 960f, 255f, 500f, 40f, 28f, Ink);
        }
    }
}
