using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace TLOW
{
    [Serializable]
    public struct VerdictRecord
    {
        public int item;
        public string word;
        public bool wasCursed;
        public string playerVerdict; // "CURSED", "CLEAN" or "NOT APPROVED"
        public bool correct;
        public string itemName;
    }

    /// <summary>
    /// Main desk screen (difficulty 1): notebook, task paper, cursed parchment that slides in by "fax".
    /// Builds its own UI (menu TLOW/Build Game Screen Scene), then runs the item loop.
    /// Days, timer and the end-of-day report are meant to hook into the events below.
    /// </summary>
    public partial class GameScreen : MonoBehaviour
    {
        [Header("Art")]
        public Sprite bgWood;
        public Sprite carpet, carpetBit, notes, taskPaper, cursedPaper, lifeIcon;

        [Header("Fonts")]
        public TMP_FontAsset cursedFont;
        public TMP_FontAsset handFont;

        [Header("Data")]
        public TextAsset wordsJson;

        [Header("Layout offsets from the art files (pixels)")]
        public Vector2 carpetOffset = new Vector2(64f, 206f);
        public Vector2 taskPaperOffset = new Vector2(-95f, -106f);
        public Vector2 paperOffsetTop = new Vector2(197f, -223f);
        public float paperScrollBottomY = -30f;

        [Header("Gameplay")]
        public int junkWordsInText = 10;
        public int decoysForEachTarget = 1;
        public int maxLives = 3;

        public event Action<VerdictRecord> OnVerdict;
        public event Action OnMistake;
        public event Action OnBlackout;

        // ---- built references (filled by Build) ----
        [Header("Built automatically")]
        [SerializeField] Canvas canvas;
        [SerializeField] RectTransform stage, paperGroup;
        [SerializeField] Vector2 paperBasePos;
        [SerializeField] TextMeshProUGUI paperText, taskText, taskVerdictText, itemLabel, verdictHint, blackoutText;
        [SerializeField] TMP_InputField[] noteFields;
        [SerializeField] Image[] lifeIcons;
        [SerializeField] Button cursedButton, cleanButton;
        [SerializeField] Image flash, dark;

        static readonly Color Ink = new Color32(84, 58, 44, 255);
        static readonly Color CursedInk = new Color32(66, 42, 30, 235);
        static readonly Color LifeColor = new Color32(120, 24, 24, 255);
        const string FoundColor = "#F1E8D2";
        const string HoverColor = "#8E2F1E";
        const string RevealedColor = "#6B2418";

        WordDatabase db;
        System.Random rng;
        CipherPuzzle puzzle;
        int found, lives, item, hovered = -1;
        bool verdictPhase, busy, paperAnimating;
        float paperY, paperTargetY, shakeX;
        readonly HashSet<int> foundIdx = new HashSet<int>();
        readonly HashSet<int> revealedIdx = new HashSet<int>(); // wrong clicks, shown in English
        readonly List<VerdictRecord> results = new List<VerdictRecord>();

        // focus (zoom) mode
        [Header("Zoom")]
        public float focusScale = 1.25f;
        public float focusPaperLeft = 830f;
        bool focus, focusAnimating;
        float paperX, paperScale = 1f;
        Image focusDim;
        RectTransform focusPanel;
        TextMeshProUGUI focusTitle, focusHint;
        Button zoomButton;
        readonly List<TextMeshProUGUI[]> focusRows = new List<TextMeshProUGUI[]>();
        public float loupeZoom = 1.6f;
        public float wordGap = 45f;
        public float lensSize = 320f;
        CanvasGroup focusGroup, hintGroup;
        TextMeshProUGUI cardExampleText;

        // verdict view: task paper comes to the centre, the needed symbols in the book glow
        [Header("Verdict view")]
        public Vector2 taskZoomCenter = new Vector2(1100f, 560f);
        public float taskZoomScale = 1.8f;
        public Color glyphGlow = new Color32(255, 196, 80, 255);
        RectTransform taskGroup, taskArtRt;
        public float taskArtGrow = 1.25f; // the little paper itself grows a bit more in the verdict stage
        Vector2 taskHome;
        TMP_Text[] glyphLabels;
        readonly List<int> glowing = new List<int>();
        bool verdictView;
        const string GapMark = "<color=#5A3D2E70>\u2022</color>";
        Vector2 focusPanelHome;
        Image lensMask, lensRim;
        RectTransform lensContent;
        TextMeshProUGUI lensText;
        readonly List<TextMeshProUGUI> lensLabels = new List<TextMeshProUGUI>();

        public IReadOnlyList<VerdictRecord> Results => results;
        public int Lives => lives;

        // =====================================================================
        // Runtime
        // =====================================================================
        void Awake()
        {
            if (stage == null || paperText == null || noteFields == null || noteFields.Length != 26) Build();
        }

        void Start()
        {
            db = WordDatabase.FromJson(wordsJson != null ? wordsJson.text : "{}");
            rng = new System.Random();

            foreach (var f in noteFields)
            {
                if (f == null) continue;
                f.onValidateInput = ValidateLetter;
                f.onValueChanged.AddListener(_ => { if (verdictPhase) RenderReading(); RenderFocusPanel(); });
            }

            cursedButton.onClick.AddListener(() => ChooseVerdict(true));
            cleanButton.onClick.AddListener(() => ChooseVerdict(false));

            lives = maxLives;
            RefreshLives();
            SetAlpha(flash, 0f);
            SetAlpha(dark, 0f);
            dark.raycastTarget = false;
            blackoutText.gameObject.SetActive(false);
            // layout for the "Your reading" panel (also fixes scenes built with the older version)
            PlaceCenter(verdictHint.rectTransform, 1755f, 600f, 400f, 240f);
            verdictHint.fontSize = 40f;
            SetStamps(false);
            paperX = paperOffsetTop.x;
            paperScale = 1f;
            paperText.wordSpacing = wordGap;
            paperText.enableAutoSizing = true;   // fill the whole sheet with the same amount of words
            paperText.fontSizeMin = 36f;
            paperText.fontSizeMax = 110f;
            paperText.lineSpacing = 35f;
            BuildFocusUI();
            SetupVerdictView();
            ShuffleNotebook();
            SetupAmbience();
            SetupHud();
            SetupDays();

            if (db.targets.Length < 3 || db.junk.Length == 0)
            {
                Debug.LogError("[GameScreen] words.json is empty or not assigned.");
                return;
            }
            StartCoroutine(Intro());
        }

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.spaceKey.wasPressedThisFrame && !TypingInField()) ToggleFocus();
            UpdateLens();
            if (verdictPhase && verdictView && kb != null && kb.backspaceKey.wasPressedThisFrame && !TypingInField())
                OnGlyphClicked(-1, true);
            UpdateAnswerTyping(kb);
            // editor shortcut for testing: F9 finds the remaining words
            if (Application.isEditor && kb != null && kb.f9Key.wasPressedThisFrame && puzzle != null && !busy && !verdictPhase)
                foreach (int target in puzzle.targetIndices)
                    if (!foundIdx.Contains(target)) OnWordClicked(target);

            UpdateTimer(kb);
            UpdateCheats(kb);
            UpdateItemCard();

            PulseGlow();
            UpdateAmbience();
            if (!paperAnimating && !verdictView && Mathf.Abs(paperY - paperTargetY) > 0.5f)
                SetPaperY(Mathf.Lerp(paperY, paperTargetY, 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime)));
        }

        static char ValidateLetter(string text, int index, char c)
        {
            c = char.ToUpperInvariant(c);
            return c >= 'A' && c <= 'Z' ? c : '\0';
        }

        /// <summary>New puzzle + every text on the desk, filled before anything is shown.</summary>
        void PrepareItem()
        {
            item++;
            puzzle = NextPuzzle();
            PickArtifact();
            found = 0;
            foundIdx.Clear();
            revealedIdx.Clear();
            verdictPhase = false;
            hovered = -1;
            ApplyHints();
            RenderPaper();
            RenderTask();
            itemLabel.text = "ITEM " + item;
        }

        IEnumerator NextItem(bool first)
        {
            busy = true;
            SetStamps(false);
            if (focus) yield return StartCoroutine(AnimateFocus(false));
            if (verdictView) yield return StartCoroutine(ExitVerdictView());
            else if (!first) { Sfx("sfx_paper", 0.6f); yield return StartCoroutine(MovePaper(paperY, 1400f, 0.45f, EaseIn)); }

            if (!first || puzzle == null) PrepareItem(); // after a blackout puzzle is null: the item is gone

            Sfx("sfx_fax", 0.7f);
            yield return StartCoroutine(MovePaper(-1400f, paperOffsetTop.y, 0.8f, EaseOutCubic)); // no overshoot: the paper bottom is unpainted
            paperTargetY = paperOffsetTop.y;
            cardReady = true;
            if (puzzle.level == 2) yield return StartCoroutine(Explain("level2"));
            else if (week == 1) yield return StartCoroutine(Explain("first"));
            busy = false;
        }

        void ApplyHints()
        {
            if (puzzle.level == 2) { RevealAllLetters(); return; }
            foreach (var c in puzzle.hintLetters)
            {
                var f = noteFields[c - 'A'];
                if (f != null && string.IsNullOrEmpty(f.text)) f.text = c.ToString();
            }
        }

        // ---- input from the parchment ----
        public void OnWordHover(int index)
        {
            if (index == hovered) return;
            hovered = index;
            if (index >= 0 && !verdictPhase && Time.unscaledTime - lastHoverSfx > 0.06f)
            {
                lastHoverSfx = Time.unscaledTime;
                Sfx("sfx_hover", 0.35f);
            }
            if (puzzle != null) RenderPaper();
        }

        public void OnWordClicked(int index)
        {
            if (busy || verdictPhase || puzzle == null || index < 0) return;
            if (foundIdx.Contains(index) || revealedIdx.Contains(index)) return;

            // difficulty 1: the words go in order; difficulty 2: marked words in any order
            bool hit = puzzle.level == 2
                ? System.Array.IndexOf(puzzle.targetIndices, index) >= 0
                : index == puzzle.targetIndices[found];
            if (hit)
            {
                foundIdx.Add(index);
                Sfx("sfx_found", 0.6f);
                if (puzzle.level == 1) StartCoroutine(FillLetters(puzzle.targets[found]));
                found++;
                if (found >= 3)
                {
                    verdictPhase = true;
                    SetStamps(true);
                    StartCoroutine(EnterVerdictView());
                }
                RenderPaper();
                RenderTask();
            }
            else
            {
                // a target clicked too early is a mistake, but it stays hidden and clickable for later
                if (System.Array.IndexOf(puzzle.targetIndices, index) < 0)
                {
                    revealedIdx.Add(index);
                    RenderPaper();
                }
                Mistake();
            }
        }

        public void ScrollPaper(float delta)
        {
            if (paperAnimating || verdictView) return;
            paperTargetY = Mathf.Clamp(paperTargetY + delta, TopLimit(), BottomLimit());
        }

        float PaperHeight => paperGroup.sizeDelta.y;
        float TopLimit() => paperOffsetTop.y;
        float BottomLimit() => paperScrollBottomY;

        public void DragPaper(float screenDeltaY)
        {
            if (paperAnimating || verdictView) return;
            float scale = canvas != null && canvas.scaleFactor > 0f ? canvas.scaleFactor : 1f;
            paperTargetY = Mathf.Clamp(paperTargetY + screenDeltaY / scale, TopLimit(), BottomLimit());
            SetPaperY(paperTargetY);
        }

        void ChooseVerdict(bool cursed)
        {
            if (!verdictPhase || busy) return;
            var rec = new VerdictRecord
            {
                item = item,
                itemName = ArtifactName,
                word = puzzle.verdictWord,
                wasCursed = puzzle.isCursed,
                playerVerdict = cursed ? "CURSED" : "CLEAN",
                correct = cursed == puzzle.isCursed
            };
            results.Add(rec);
            FinishItem(rec.correct);
            OnVerdict?.Invoke(rec);
            FadeVerdictOnPaper();
            StartCoroutine(Pop((RectTransform)(cursed ? cursedButton : cleanButton).transform));
            StartCoroutine(VerdictFeedback(rec));
        }

        TextMeshProUGUI resultStamp, resultNote;

        /// <summary>The chosen verdict is stamped on the task paper. Right or wrong is told only in the day report.</summary>
        IEnumerator VerdictFeedback(VerdictRecord rec)
        {
            busy = true;
            var parent = taskGroup != null ? taskGroup : stage;
            if (resultStamp == null)
            {
                resultStamp = Txt("ResultStamp", parent, handFont, 76, Color.white, TextAlignmentOptions.Center);
                resultStamp.textWrappingMode = TextWrappingModes.NoWrap;
                var m = resultStamp.fontMaterial;
                m.EnableKeyword("UNDERLAY_ON");
                m.SetColor("_UnderlayColor", new Color(0.1f, 0.05f, 0.03f, 0.8f));
                m.SetFloat("_UnderlayDilate", 0.4f);
                m.SetFloat("_UnderlaySoftness", 0.5f);
                m.SetFloat("_UnderlayOffsetX", 0.6f);
                m.SetFloat("_UnderlayOffsetY", -0.6f);

                resultNote = Txt("ResultNote", parent, handFont, 30, Ink, TextAlignmentOptions.Center);
                resultNote.textWrappingMode = TextWrappingModes.NoWrap;
            }
            var sr = resultStamp.rectTransform;
            sr.anchorMin = sr.anchorMax = new Vector2(0.5f, 0.5f);
            sr.sizeDelta = new Vector2(460f, 110f);
            sr.anchoredPosition = new Vector2(0f, 20f);
            sr.localEulerAngles = new Vector3(0f, 0f, -12f);
            var nr = resultNote.rectTransform;
            nr.anchorMin = nr.anchorMax = new Vector2(0.5f, 0.5f);
            nr.sizeDelta = new Vector2(460f, 50f);
            nr.anchoredPosition = new Vector2(0f, -70f);
            resultStamp.transform.SetAsLastSibling();
            resultNote.transform.SetAsLastSibling();

            resultStamp.text = rec.playerVerdict;
            resultStamp.color = rec.playerVerdict == "CURSED" ? new Color32(150, 30, 30, 255) : new Color32(70, 48, 34, 255);
            resultNote.text = "filed for the day report";
            resultStamp.gameObject.SetActive(true);
            resultNote.gameObject.SetActive(true);

            // slam: big and transparent -> normal size, fully visible
            float t = 0f, dur = 0.22f;
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / dur);
                sr.localScale = Vector3.one * Mathf.Lerp(2.2f, 1f, k * k);
                var c = resultStamp.color; c.a = k; resultStamp.color = c;
                var n = resultNote.color; n.a = k; resultNote.color = n;
                yield return null;
            }
            sr.localScale = Vector3.one;
            Sfx("sfx_stamp", 0.9f);
            yield return new WaitForSecondsRealtime(1.4f);

            resultStamp.gameObject.SetActive(false);
            resultNote.gameObject.SetActive(false);
            StartCoroutine(Advance(false));
        }

        void Mistake()
        {
            lives--;
            RefreshLives();
            gust = 1f;
            Sfx("sfx_wind", 0.8f);
            OnMistake?.Invoke();
            if (lives <= 0) StartCoroutine(Blackout());
            else { Sfx("sfx_whisper", 0.9f); StartCoroutine(MistakeFx()); }
        }

        IEnumerator MistakeFx()
        {
            StartCoroutine(Shake(0.35f, 14f));
            float[] seq = { 0.3f, 0.05f, 0.2f, 0f, 0.1f, 0f };
            foreach (var a in seq)
            {
                SetAlpha(dark, a);
                SetAlpha(flash, a * 0.45f);
                yield return new WaitForSecondsRealtime(0.06f);
            }
            SetAlpha(dark, 0f);
            SetAlpha(flash, 0f);
            if (lives > 0 && !busy) yield return StartCoroutine(Explain("mistake"));
        }

        IEnumerator Blackout()
        {
            busy = true;
            dark.raycastTarget = true;
            SetAlpha(flash, 0f);
            if (focus) yield return StartCoroutine(AnimateFocus(false));
            Sfx("sfx_blackout", 1f);
            Sfx("sfx_whisper", 0.7f);
            yield return StartCoroutine(Fade(dark, dark.color.a, 1f, 0.6f));

            DamageNotes();
            var rec = new VerdictRecord
            {
                item = item, itemName = ArtifactName, word = puzzle.verdictWord, wasCursed = puzzle.isCursed,
                playerVerdict = "NOT APPROVED", correct = false
            };
            results.Add(rec);
            FinishItem(false);
            OnBlackout?.Invoke();
            OnVerdict?.Invoke(rec);

            blackoutText.text = Dialogues.Text("blackout");
            blackoutText.gameObject.SetActive(true);
            yield return new WaitForSecondsRealtime(3f);
            blackoutText.gameObject.SetActive(false);

            lives = maxLives;
            RefreshLives();
            SetPaperY(-1400f);
            yield return StartCoroutine(Fade(dark, 1f, 0f, 0.8f)); // finished before a day report may fade in
            dark.raycastTarget = false;
            yield return StartCoroutine(Explain("blackout"));
            puzzle = null; // the item went to the scrapyard
            yield return StartCoroutine(Advance(true));
        }

        void DamageNotes()
        {
            var filled = new List<TMP_InputField>();
            foreach (var f in noteFields)
                if (f != null && f.text.Length == 1 && f.text[0] >= 'A' && f.text[0] <= 'Z') filled.Add(f);
            CipherPuzzle.Shuffle(filled, rng);
            int n = Mathf.CeilToInt(filled.Count / 3f);
            const string marks = "▲▼■";
            for (int i = 0; i < n; i++) filled[i].text = marks[rng.Next(marks.Length)].ToString();
        }

        // ---- rendering ----
        void RenderPaper()
        {
            var sb = new StringBuilder("    ");
            for (int i = 0; i < puzzle.words.Count; i++)
            {
                if (i == puzzle.paragraphBreak) sb.Append("\n\n    ");
                else if (i > 0) sb.Append(' ');

                string open = "", close = "";
                if (foundIdx.Contains(i)) { open = "<color=" + FoundColor + ">"; close = "</color>"; }
                else if (revealedIdx.Contains(i))
                {
                    // hidden here, drawn in English by an overlay label (see UpdateRevealLabels)
                    open = "<color=#00000000>";
                    close = "</color>";
                }
                else if (i == hovered && !verdictPhase) { open = "<color=" + HoverColor + ">"; close = "</color>"; }

                sb.Append("<link=\"").Append(i).Append("\">")
                  .Append(open).Append(puzzle.words[i]).Append(close)
                  .Append("</link>");
            }
            paperText.text = sb.ToString();
            UpdateRevealLabels();
            SyncLens();
        }

        readonly List<TextMeshProUGUI> revealLabels = new List<TextMeshProUGUI>();

        /// <summary>Puts an English label exactly over every wrongly clicked word.</summary>
        void UpdateRevealLabels()
        {
            int used = 0;
            if (revealedIdx.Count > 0 && puzzle != null)
            {
                paperText.ForceMeshUpdate();
                var ti = paperText.textInfo;
                for (int li = 0; li < ti.linkCount; li++)
                {
                    var link = ti.linkInfo[li];
                    if (!int.TryParse(link.GetLinkID(), out int id) || !revealedIdx.Contains(id)) continue;
                    int first = link.linkTextfirstCharacterIndex;
                    int last = first + link.linkTextLength - 1;
                    if (first < 0 || last >= ti.characterCount) continue;

                    var a = ti.characterInfo[first];
                    var b = ti.characterInfo[last];
                    float left = a.bottomLeft.x, right = b.topRight.x;
                    float bottom = a.descender, top = a.ascender;

                    var label = GetRevealLabel(used++);
                    var rt = label.rectTransform;
                    rt.anchoredPosition = new Vector2((left + right) * 0.5f, (bottom + top) * 0.5f);
                    rt.sizeDelta = new Vector2(Mathf.Max(60f, right - left + 30f), Mathf.Max(30f, top - bottom + 6f));
                    label.text = puzzle.words[id];
                    label.gameObject.SetActive(true);
                }
            }
            for (int i = used; i < revealLabels.Count; i++) revealLabels[i].gameObject.SetActive(false);
        }

        TextMeshProUGUI GetRevealLabel(int i)
        {
            while (revealLabels.Count <= i)
            {
                var t = Txt("Revealed", paperText.rectTransform, handFont, 36, (Color)new Color32(107, 36, 24, 255), TextAlignmentOptions.Center);
                var rt = t.rectTransform;
                var pv = paperText.rectTransform.pivot;
                rt.anchorMin = rt.anchorMax = pv;
                rt.pivot = new Vector2(0.5f, 0.5f);
                t.textWrappingMode = TextWrappingModes.NoWrap;
                t.enableAutoSizing = true;
                t.fontSizeMin = 16f;
                t.fontSizeMax = 80f;
                revealLabels.Add(t);
            }
            return revealLabels[i];
        }

        void RenderTask()
        {
            if (RenderTaskLevel2()) return;
            var sb = new StringBuilder();
            for (int k = 0; k < 3 && k <= found; k++)
            {
                string t = puzzle.targets[k];
                if (k < found) sb.Append("<alpha=#AA><s>").Append(t).Append("</s><alpha=#FF>");
                else sb.Append(t);
                sb.Append('\n');
            }
            taskText.text = sb.ToString();
            taskVerdictText.text = verdictPhase ? puzzle.verdictWord : "";
            RenderReading();
            RenderFocusPanel();
            RefreshInfo();
        }

        /// <summary>The current target written in the cursed language as far as the notebook knows it.</summary>
        string ExampleFor(string word)
        {
            var sb = new StringBuilder();
            foreach (char c in word)
            {
                int glyph = -1;
                for (int i = 0; i < 26; i++)
                    if (NoteLetter(i) == c.ToString()) { glyph = i; break; }
                sb.Append(glyph >= 0 ? ((char)('A' + glyph)).ToString() : GapMark);
            }
            return sb.ToString();
        }

        /// <summary>Rules next to the stamps (the player assembles the word on their own).</summary>
        void RenderReading()
        {
            if (verdictHint == null) return;
            if (puzzle != null && puzzle.level == 2)
            {
                verdictHint.text = verdictPhase
                    ? "<size=70%>Translate the marked words\nwith your notes.</size>\n<size=60%>Makes sense - CURSED\nNonsense - CLEAN</size>"
                    : "";
                return;
            }
            verdictHint.text = verdictPhase
                ? "<size=70%>Translate the last word\nwith your notes.</size>\n<size=60%>Means something - CURSED\nGibberish - CLEAN</size>"
                : "";
        }

        /// <summary>A found word teaches its letters: they are written into the notebook one by one.</summary>
        IEnumerator FillLetters(string word)
        {
            var done = new HashSet<char>();
            foreach (char c in word)
            {
                if (c < 'A' || c > 'Z' || !done.Add(c)) continue;
                var f = noteFields[c - 'A'];
                if (f == null || f.text == c.ToString()) continue;
                f.text = c.ToString();
                StartCoroutine(Pop((RectTransform)f.transform));
                Sfx("sfx_scratch", 0.25f);
                yield return new WaitForSecondsRealtime(0.08f);
            }
        }

        void RefreshLives()
        {
            UpdateCandles();
            if (lifeIcons == null) return;
            for (int i = 0; i < lifeIcons.Length; i++)
            {
                if (lifeIcons[i] == null) continue;
                var c = LifeColor;
                c.a = i < lives ? 1f : 0.18f;
                lifeIcons[i].color = c;
            }
        }

        void SetStamps(bool on)
        {
            cursedButton.gameObject.SetActive(on);
            cleanButton.gameObject.SetActive(on);
            verdictHint.gameObject.SetActive(on && !focus);
            if (on)
            {
                StartCoroutine(Pop((RectTransform)cursedButton.transform));
                StartCoroutine(Pop((RectTransform)cleanButton.transform));
            }
        }

        // ---- zoom / focus mode ----
        public void ToggleFocus()
        {
            if (busy || focusAnimating || paperAnimating || puzzle == null || verdictPhase) return;
            Sfx("sfx_whoosh", 0.5f);
            StartCoroutine(AnimateFocus(!focus));
        }

        static bool TypingInField()
        {
            var es = EventSystem.current;
            var sel = es != null ? es.currentSelectedGameObject : null;
            return sel != null && sel.GetComponent<TMP_InputField>() != null;
        }

        IEnumerator AnimateFocus(bool on)
        {
            if (focusDim == null) yield break;
            focusAnimating = true;
            focus = on;
            float fromA = focusDim.color.a, toA = on ? 0.72f : 0f;
            float fromC = focusGroup.alpha, toC = on ? 1f : 0f;

            if (on)
            {
                RenderFocusPanel();
                focusDim.gameObject.SetActive(true);
                focusPanel.gameObject.SetActive(true);
                focusHint.gameObject.SetActive(true);
                ArrangeFocusLayers();
                verdictHint.gameObject.SetActive(false); // the notes card shows the reading instead
            }
            else
            {
                SetLensVisible(false);
            }

            float t = 0f, dur = on ? 0.25f : 0.35f;
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                float k = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / dur), 3f);
                SetAlpha(focusDim, Mathf.Lerp(fromA, toA, k));
                float c = Mathf.Lerp(fromC, toC, k);
                focusGroup.alpha = c;
                hintGroup.alpha = c;
                // card slides in from the left and drifts away when closing
                focusPanel.localScale = Vector3.one * Mathf.Lerp(0.92f, 1f, c);
                focusPanel.anchoredPosition = focusPanelHome + new Vector2(Mathf.Lerp(-40f, 0f, c), 0f);
                yield return null;
            }
            SetAlpha(focusDim, toA);
            focusGroup.alpha = toC;
            hintGroup.alpha = toC;

            if (!on)
            {
                focusDim.gameObject.SetActive(false);
                focusPanel.gameObject.SetActive(false);
                focusHint.gameObject.SetActive(false);
                verdictHint.gameObject.SetActive(verdictPhase);
            }
            focusAnimating = false;
        }

        /// <summary>Order: dim, notes card, hint, paper, desk buttons, loupe (safe to call any number of times).</summary>
        void ArrangeFocusLayers()
        {
            focusDim.transform.SetAsLastSibling();
            focusPanel.SetAsLastSibling();
            focusHint.transform.SetAsLastSibling();
            paperGroup.SetAsLastSibling();
            if (verdictView && taskGroup != null) taskGroup.SetAsLastSibling();
            foreach (var g in new Component[] { cursedButton, cleanButton, verdictHint, itemLabel, zoomButton })
                if (g != null) g.transform.SetAsLastSibling();
            if (lifeIcons != null)
                foreach (var l in lifeIcons) if (l != null) l.transform.SetAsLastSibling();
            lensRim.transform.SetAsLastSibling();
            lensMask.transform.SetAsLastSibling();
        }

        // ---- sound and ambience ----
        [Header("Sound and ambience")]
        [Range(0f, 1f)] public float ambientVolume = 0.55f;
        [Range(0f, 1f)] public float sfxVolume = 0.9f;
        public int dustCount = 30;
        AudioSource ambSource, sfxSource;
        readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        float lastHoverSfx;
        float gust; // 1 right after a lost life, fades to 0
        RectTransform ambienceRoot;
        Image warmLight, vignette;
        struct Mote { public RectTransform rt; public Image img; public float speed, phase, sway, size; }
        readonly List<Mote> motes = new List<Mote>();

        AudioClip Clip(string name)
        {
            if (!clips.TryGetValue(name, out var c))
            {
                c = Resources.Load<AudioClip>("Audio/" + name);
                clips[name] = c;
            }
            return c;
        }

        public void Sfx(string name, float volume = 1f)
        {
            var c = Clip(name);
            if (c != null && sfxSource != null) sfxSource.PlayOneShot(c, volume * sfxVolume);
        }

        static Sprite SpriteFromResources(string path)
        {
            var tex = Resources.Load<Texture2D>(path);
            return tex != null ? Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f) : null;
        }

        void SetupAmbience()
        {
            ambSource = gameObject.AddComponent<AudioSource>();
            ambSource.playOnAwake = false;
            ambSource.loop = true;
            ambSource.volume = ambientVolume;
            ambSource.clip = Clip("amb_room");
            if (ambSource.clip != null) ambSource.Play();
            sfxSource = gameObject.AddComponent<AudioSource>();
            sfxSource.playOnAwake = false;
            Music.Ensure();

            var root = (RectTransform)canvas.transform;
            ambienceRoot = RT("Ambience", root);
            Stretch(ambienceRoot);
            ambienceRoot.SetSiblingIndex(stage.GetSiblingIndex() + 1);

            warmLight = Img("CandleLight", ambienceRoot, null);
            warmLight.color = new Color(0f, 0f, 0f, 0f);
            Stretch(warmLight.rectTransform);

            var v = SpriteFromResources("Polish/vignette");
            if (v != null)
            {
                vignette = Img("Vignette", ambienceRoot, v);
                Stretch(vignette.rectTransform);
            }

            var dot = SpriteFromResources("Polish/soft_dot") ?? lifeIcon;
            for (int i = 0; i < dustCount; i++)
            {
                var img = Img("Dust", ambienceRoot, dot);
                var rt = img.rectTransform;
                rt.anchorMin = rt.anchorMax = Vector2.zero;
                float size = UnityEngine.Random.Range(3f, 9f);
                rt.sizeDelta = new Vector2(size, size);
                rt.anchoredPosition = new Vector2(UnityEngine.Random.Range(0f, 1920f), UnityEngine.Random.Range(0f, 1080f));
                motes.Add(new Mote
                {
                    rt = rt, img = img, size = size,
                    speed = UnityEngine.Random.Range(8f, 26f),
                    phase = UnityEngine.Random.Range(0f, 10f),
                    sway = UnityEngine.Random.Range(6f, 22f)
                });
            }
        }

        void UpdateAmbience()
        {
            if (ambienceRoot == null) return;
            float time = Time.unscaledTime, dt = Time.unscaledDeltaTime;

            // candle: slow breathing plus a little fast flicker
            float slow = Mathf.PerlinNoise(time * 0.7f, 0.3f);
            float fast = Mathf.PerlinNoise(time * 9f, 5.1f);
            // candle: the room gets a touch darker and lighter, no colour tint
            gust = Mathf.Max(0f, gust - dt * 0.9f);
            float gustFlicker = gust * (0.18f + 0.22f * Mathf.PerlinNoise(time * 22f, 9.7f));
            warmLight.color = new Color(0.02f, 0.01f, 0.0f, 0.02f + 0.05f * (1f - slow) + 0.02f * fast + gustFlicker);
            if (vignette != null) vignette.color = new Color(0.05f, 0.03f, 0.02f, 0.85f + 0.15f * (1f - slow));
            if (ambSource != null) ambSource.volume = ambientVolume;

            var area = ambienceRoot.rect.size;
            for (int i = 0; i < motes.Count; i++)
            {
                var m = motes[i];
                var p = m.rt.anchoredPosition;
                p.y += m.speed * dt;
                p.x += Mathf.Sin(time * 0.4f + m.phase) * m.sway * dt + gust * gust * (180f + m.speed * 6f) * dt;
                if (p.x > area.x + 20f) p.x = -20f;
                if (p.y > area.y + 20f) { p.y = -20f; p.x = UnityEngine.Random.Range(0f, area.x); }
                m.rt.anchoredPosition = p;
                float life = Mathf.Sin(Mathf.Clamp01(p.y / Mathf.Max(1f, area.y)) * Mathf.PI);
                float twinkle = 0.6f + 0.4f * Mathf.Sin(time * 1.7f + m.phase * 3f);
                m.img.color = new Color(1f, 0.92f, 0.75f, 0.28f * life * twinkle);
            }

            if (gust > 0.01f && lifeIcons != null)
                for (int i = 0; i < lifeIcons.Length && i < lives; i++)
                    if (lifeIcons[i] != null)
                    {
                        var c = LifeColor;
                        c.a = 1f - gust * 0.7f * Mathf.PerlinNoise(time * 18f, i * 3.3f);
                        lifeIcons[i].color = c;
                    }

            if (candleImg != null && !candleAnimating)
            {
                float f = 1f - gust * 0.45f * Mathf.PerlinNoise(time * 20f, 4.2f) - 0.04f * fast;
                candleImg.color = new Color(f, f, f, 1f);
            }

            // the parchment breathes a little
            if (!paperAnimating && paperGroup != null)
                paperGroup.localEulerAngles = new Vector3(0f, 0f, Mathf.Sin(time * 0.6f) * 0.35f);
        }

        // ---- HUD: candle window (lives) and info panel (week, items done) ----
        [Header("HUD")]
        public int week = 1;
        [Tooltip("Filled automatically in the editor from Assets/_Project/Art/GameScene")]
        public Texture2D windowArt, infoArt, candles1Art, candles2Art, candles3Art;
        static readonly Rect WindowRect = new Rect(1610f, 677f, 269f, 403f);   // stage pixels, from the art layout
        static readonly Rect CandlesRect = new Rect(1677f, 679f, 151f, 319f);
        static readonly Rect InfoRect = new Rect(1611f, 385f, 309f, 250f);
        RectTransform hudWindow, hudInfo;
        Image candleImg;
        Sprite[] candleSprites; // index = lives (1..3)
        TextMeshProUGUI weekText, itemsText;
        int shownLives = -1, shownWeek = -1;
        string shownItems;
        Vector2 weekHome, itemsHome;
        Color hudTextColor;
        bool candleAnimating, hudReady;

        void SetupHud()
        {
            // the art files are full 1920x1080 layers: cut out just the drawn part
            var windowSprite = Cut(windowArt, WindowRect);
            var infoSprite = Cut(infoArt, InfoRect);
            candleSprites = new[] { null, Cut(candles1Art, CandlesRect), Cut(candles2Art, CandlesRect), Cut(candles3Art, CandlesRect) };
            if (windowSprite == null || infoSprite == null) return;

            // the old placeholder lives and item label are replaced by the HUD
            if (lifeIcons != null) foreach (var l in lifeIcons) if (l != null) l.gameObject.SetActive(false);
            if (itemLabel != null) itemLabel.gameObject.SetActive(false);

            // candle window
            var w = Img("CandleWindow", stage, windowSprite);
            w.raycastTarget = true;
            hudWindow = w.rectTransform;
            PlaceCenter(hudWindow, WindowRect.center.x, WindowRect.center.y, WindowRect.width, WindowRect.height);
            hudWindow.gameObject.AddComponent<HoverScale>();
            candleImg = Img("Candles", hudWindow, candleSprites[3]);
            var cr = candleImg.rectTransform;
            cr.anchorMin = cr.anchorMax = new Vector2(0.5f, 0.5f);
            cr.anchoredPosition = CandlesRect.center - WindowRect.center;
            cr.sizeDelta = CandlesRect.size;

            // info panel
            var info = Img("InfoPanel", stage, infoSprite);
            info.raycastTarget = true;
            hudInfo = info.rectTransform;
            PlaceCenter(hudInfo, InfoRect.center.x, InfoRect.center.y, InfoRect.width, InfoRect.height);
            hudInfo.gameObject.AddComponent<HoverScale>().hoverScale = 1.04f;
            var screenColor = new Color32(232, 196, 110, 255);
            weekText = Txt("Week", hudInfo, handFont, 70, screenColor, TextAlignmentOptions.Center);
            PlaceCenter(weekText.rectTransform, 136f, 170f, 200f, 80f);
            weekText.textWrappingMode = TextWrappingModes.NoWrap;
            itemsText = Txt("Items", hudInfo, handFont, 34, screenColor, TextAlignmentOptions.Center);
            PlaceCenter(itemsText.rectTransform, 136f, 59f, 200f, 40f);
            itemsText.fontSize = 30f;
            timerText = Txt("Timer", hudInfo, handFont, 54, screenColor, TextAlignmentOptions.Center);
            PlaceCenter(timerText.rectTransform, 136f, 111f, 200f, 62f);
            timerText.textWrappingMode = TextWrappingModes.NoWrap;
            itemsText.textWrappingMode = TextWrappingModes.NoWrap;
            weekHome = weekText.rectTransform.anchoredPosition;
            itemsHome = itemsText.rectTransform.anchoredPosition;
            hudTextColor = screenColor;

            // make room on the carpet: hint, stamps and loupe button go under the panels
            if (verdictHint != null)
            {
                PlaceCenter(verdictHint.rectTransform, 1760f, 325f, 330f, 110f);
                verdictHint.enableAutoSizing = true;
                verdictHint.fontSizeMin = 16f;
                verdictHint.fontSizeMax = 30f;
            }
            if (cursedButton != null) ((RectTransform)cursedButton.transform).anchoredPosition = new Vector2(1760f, 215f);
            if (cleanButton != null) ((RectTransform)cleanButton.transform).anchoredPosition = new Vector2(1760f, 100f);
            if (zoomButton != null) ((RectTransform)zoomButton.transform).anchoredPosition = new Vector2(1760f, 325f);

            hudReady = true;
            shownLives = lives;
            candleImg.sprite = candleSprites[Mathf.Clamp(lives, 1, 3)];
        }

        static Sprite Cut(Texture2D tex, Rect r)
        {
            if (tex == null) return null;
            r.xMax = Mathf.Min(r.xMax, tex.width);
            r.yMax = Mathf.Min(r.yMax, tex.height);
            return Sprite.Create(tex, r, new Vector2(0.5f, 0.5f), 100f);
        }

#if UNITY_EDITOR
        void OnValidate()
        {
            const string dir = "Assets/_Project/Art/GameScene/";
            bool changed = false;
            Texture2D Load(Texture2D cur, string file)
            {
                if (cur != null) return cur;
                var t = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>(dir + file);
                if (t != null) changed = true;
                return t;
            }
            windowArt = Load(windowArt, "candles_monitor.png");
            infoArt = Load(infoArt, "second_monitor.png");
            candles1Art = Load(candles1Art, "1candle.png");
            candles2Art = Load(candles2Art, "2candles.png");
            candles3Art = Load(candles3Art, "3candles.png");
            if (changed && !Application.isPlaying)
                UnityEditor.EditorApplication.delayCall += () =>
                {
                    if (this == null) return;
                    UnityEditor.EditorUtility.SetDirty(this);
                    UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
                };
        }
#endif

        IEnumerator HudIntro()
        {
            Vector2 wHome = hudWindow.anchoredPosition, iHome = hudInfo.anchoredPosition;
            hudWindow.anchoredPosition = wHome + new Vector2(0f, 480f);
            hudInfo.anchoredPosition = iHome + new Vector2(380f, 0f);
            float t = 0f, dur = 0.7f;
            while (t < dur + 0.15f)
            {
                t += Time.unscaledDeltaTime;
                hudWindow.anchoredPosition = Vector2.Lerp(wHome + new Vector2(0f, 480f), wHome, EaseOutCubic(Mathf.Clamp01(t / dur)));
                hudInfo.anchoredPosition = Vector2.Lerp(iHome + new Vector2(380f, 0f), iHome, EaseOutCubic(Mathf.Clamp01((t - 0.15f) / dur)));
                yield return null;
            }
            hudWindow.anchoredPosition = wHome;
            hudInfo.anchoredPosition = iHome;
        }

        /// <summary>One more candle goes out: the picture dims, swaps, and comes back.</summary>
        void UpdateCandles()
        {
            if (!hudReady || candleImg == null || shownLives == lives) return;
            int target = Mathf.Clamp(lives, 1, 3);
            bool losing = lives < shownLives;
            shownLives = lives;
            StartCoroutine(SwapCandles(candleSprites[target], losing ? 0.3f : 1.6f));
        }

        IEnumerator SwapCandles(Sprite next, float dimTo)
        {
            candleAnimating = true;
            float t = 0f;
            while (t < 0.3f)
            {
                t += Time.unscaledDeltaTime;
                float v = Mathf.Lerp(1f, Mathf.Min(dimTo, 1f), t / 0.3f);
                candleImg.color = new Color(v, v, v, 1f);
                yield return null;
            }
            if (next != null) candleImg.sprite = next;
            if (lives <= 0) { candleAnimating = false; yield break; } // stays dark during the blackout
            t = 0f;
            while (t < 0.35f)
            {
                t += Time.unscaledDeltaTime;
                float v = Mathf.Lerp(Mathf.Min(dimTo, 1f), 1f, t / 0.35f);
                candleImg.color = new Color(v, v, v, 1f);
                yield return null;
            }
            candleImg.color = Color.white;
            candleAnimating = false;
        }

        public void SetWeek(int value)
        {
            week = value;
            RefreshInfo();
        }

        void RefreshInfo()
        {
            if (!hudReady || puzzle == null) return;
            if (week != shownWeek) { shownWeek = week; StartCoroutine(SnapNumber(weekText, DayName(week), 1.7f, weekHome)); }
            string items = "Items: " + itemsDone + "/" + ItemsToday; // finished today / planned today
            if (items != shownItems) { shownItems = items; StartCoroutine(SnapNumber(itemsText, items, 1.35f, itemsHome)); }
        }

        /// <summary>Sharp number change: the old value jumps away, the new one slams in.</summary>
        IEnumerator SnapNumber(TMP_Text text, string value, float punch, Vector2 home)
        {
            var rt = text.rectTransform;
            Color baseColor = hudTextColor;
            float t = 0f;
            while (t < 0.06f)
            {
                t += Time.unscaledDeltaTime;
                float k = t / 0.06f;
                rt.anchoredPosition = home + new Vector2(0f, 26f * k);
                var c = baseColor; c.a = 1f - k; text.color = c;
                yield return null;
            }
            text.text = value;
            t = 0f;
            while (t < 0.16f)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / 0.16f);
                rt.anchoredPosition = home + new Vector2(0f, -18f * (1f - k));
                rt.localScale = Vector3.one * Mathf.Lerp(punch, 1f, k * k);
                text.color = Color.Lerp(Color.white, baseColor, k);
                yield return null;
            }
            rt.anchoredPosition = home;
            rt.localScale = Vector3.one;
            text.color = baseColor;
        }

        // ---- verdict view ----
        void SetupVerdictView()
        {
            if (taskGroup != null) return;
            var taskArt = stage.Find("TaskPaper") as RectTransform;
            var taskBlock = taskText != null ? taskText.rectTransform.parent as RectTransform : null;
            if (taskArt == null || taskBlock == null) return;

            // one group for the paper and its text, pivot in the middle of the paper
            taskGroup = RT("TaskGroup", stage);
            taskGroup.anchorMin = taskGroup.anchorMax = Vector2.zero;
            taskGroup.pivot = new Vector2(0.5f, 0.5f);
            Vector2 c = taskArt.anchoredPosition + taskArt.sizeDelta * 0.5f;
            taskGroup.anchoredPosition = c;
            taskGroup.sizeDelta = taskArt.sizeDelta;
            taskHome = c;
            taskGroup.SetSiblingIndex(taskArt.GetSiblingIndex());
            taskArt.SetParent(taskGroup, true);
            // pivot in the middle so the paper can grow around its centre
            taskArt.anchoredPosition += (new Vector2(0.5f, 0.5f) - taskArt.pivot) * taskArt.sizeDelta;
            taskArt.pivot = new Vector2(0.5f, 0.5f);
            taskArtRt = taskArt;
            taskBlock.SetParent(taskGroup, true);

            var book = stage.Find("Notebook");
            glyphLabels = new TMP_Text[26];
            for (int i = 0; i < 26; i++)
            {
                var g = book != null ? book.Find("Glyph_" + (char)('A' + i)) : null;
                glyphLabels[i] = g != null ? g.GetComponent<TMP_Text>() : null;
            }
        }

        /// <summary>Order of the letters in the book, top to bottom, column by column. The same in every game.</summary>
        const string BookOrder = "QHXBMRAJVETKZCNWFOLYDPSIGU";

        /// <summary>The book rows are built A..Z; reorder them so a row's place gives nothing away.</summary>
        void ShuffleNotebook()
        {
            if (glyphLabels == null || noteFields == null) return;
            var glyphPos = new Vector2[26];
            var fieldPos = new Vector2[26];
            for (int i = 0; i < 26; i++)
            {
                if (glyphLabels[i] == null || noteFields[i] == null) return;
                glyphPos[i] = glyphLabels[i].rectTransform.anchoredPosition;
                fieldPos[i] = ((RectTransform)noteFields[i].transform).anchoredPosition;
            }
            var slots = new int[26]; // slots[letter] = place in the book
            for (int place = 0; place < 26; place++) slots[BookOrder[place] - 'A'] = place;
            for (int i = 0; i < 26; i++)
            {
                glyphLabels[i].rectTransform.anchoredPosition = glyphPos[slots[i]];
                ((RectTransform)noteFields[i].transform).anchoredPosition = fieldPos[slots[i]];
            }
        }

        IEnumerator EnterVerdictView()
        {
            if (focus) yield return StartCoroutine(AnimateFocus(false));
            if (zoomButton != null) zoomButton.gameObject.SetActive(false);
            verdictView = true;
            draft = "";
            PickGivenLetters();
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null); // keys go to the answer
            EnsureDraftUI();
            RenderDraft();
            StartGlow();
            if (taskGroup != null) taskGroup.SetAsLastSibling();
            foreach (var b in new Component[] { cursedButton, cleanButton, verdictHint })
                if (b != null) b.transform.SetAsLastSibling();
            if (lensRim != null) { lensRim.transform.SetAsLastSibling(); lensMask.transform.SetAsLastSibling(); }

            Sfx("sfx_paper", 0.7f);
            StartCoroutine(MovePaper(paperY, -1400f, 0.55f, EaseIn));
            yield return StartCoroutine(MoveTask(taskZoomCenter, taskZoomScale, 0.55f));
            if (puzzle != null && puzzle.level == 1 && verdictPhase && !busy) yield return StartCoroutine(Explain("verdict"));
        }

        IEnumerator ExitVerdictView()
        {
            StopGlow();
            if (draftText != null) draftText.gameObject.SetActive(false);
            HidePhrase();
            if (zoomButton != null) zoomButton.gameObject.SetActive(true);
            yield return StartCoroutine(MoveTask(taskHome, 1f, 0.35f));
            verdictView = false;
        }

        IEnumerator MoveTask(Vector2 to, float toScale, float dur)
        {
            if (taskGroup == null) yield break;
            Vector2 from = taskGroup.anchoredPosition;
            float fromScale = taskGroup.localScale.x;
            float fromArt = taskArtRt != null ? taskArtRt.localScale.x : 1f;
            float toArt = toScale > 1.01f ? taskArtGrow : 1f;
            float t = 0f;
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                float k = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / dur), 3f);
                taskGroup.anchoredPosition = Vector2.Lerp(from, to, k);
                taskGroup.localScale = Vector3.one * Mathf.Lerp(fromScale, toScale, k);
                if (taskArtRt != null) taskArtRt.localScale = Vector3.one * Mathf.Lerp(fromArt, toArt, k);
                yield return null;
            }
            if (taskArtRt != null) taskArtRt.localScale = Vector3.one * toArt;
            taskGroup.anchoredPosition = to;
            taskGroup.localScale = Vector3.one * toScale;
        }

        string draft = "";
        TextMeshProUGUI draftText;

        void EnsureDraftUI()
        {
            if (draftText != null) { draftText.gameObject.SetActive(true); return; }
            var parent = taskGroup != null ? taskGroup : stage;
            draftText = Txt("Answer", parent, handFont, 34, Ink, TextAlignmentOptions.Center);
            var r = draftText.rectTransform;
            r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
            r.sizeDelta = new Vector2(340f, 44f);
            r.anchoredPosition = new Vector2(0f, -118f);
            draftText.textWrappingMode = TextWrappingModes.NoWrap;
            draftText.enableAutoSizing = true;   // always stays inside the little paper
            draftText.fontSizeMin = 14f;
            draftText.fontSizeMax = 32f;
            draftText.raycastTarget = true;
            var c = draftText.gameObject.AddComponent<GlyphClick>();
            c.owner = this;
            c.index = -1;
        }

        void RenderDraft()
        {
            if (draftText == null) return;
            if (RenderPhraseAnswer()) return;
            int typed = 0;
            draftText.text = "Answer: " + Slots(puzzle.verdictWord, 0, ref typed);
        }

        /// <summary>Glowing symbol: write its letter (as the notebook says) into the answer. -1 or right click: erase.</summary>
        public void OnGlyphClicked(int index, bool erase)
        {
            if (!verdictPhase || busy) return;
            if (index < 0 || erase)
            {
                if (draft.Length > 0) draft = draft.Substring(0, draft.Length - 1);
            }
            else if (draft.Length < AnswerLimit)
            {
                draft += NoteLetter(index) ?? "?";
                if (glyphLabels[index] != null) StartCoroutine(Pop(glyphLabels[index].rectTransform));
            }
            Sfx("sfx_scratch", 0.3f);
            RenderDraft();
        }

        void StartGlow()
        {
            StopGlow();
            if (glyphLabels == null || puzzle == null) return;
            foreach (char c in puzzle.verdictWord)
            {
                if (c < 'A' || c > 'Z') continue;
                int i = c - 'A';
                if (glowing.Contains(i) || glyphLabels[i] == null) continue;
                glowing.Add(i);
                var m = glyphLabels[i].fontMaterial; // per-label material instance
                m.EnableKeyword("UNDERLAY_ON");
                m.SetFloat("_UnderlayOffsetX", 0f);
                m.SetFloat("_UnderlayOffsetY", 0f);
                m.SetFloat("_UnderlayDilate", 0.75f);
                m.SetFloat("_UnderlaySoftness", 0.85f);
                glyphLabels[i].raycastTarget = true;
                var click = glyphLabels[i].GetComponent<GlyphClick>();
                if (click == null) click = glyphLabels[i].gameObject.AddComponent<GlyphClick>();
                click.owner = this;
                click.index = i;
            }
        }

        void PulseGlow()
        {
            if (glowing.Count == 0) return;
            float k = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4f);
            foreach (int i in glowing)
            {
                var g = glyphLabels[i];
                if (g == null) continue;
                var glow = glyphGlow;
                glow.a = Mathf.Lerp(0.45f, 1f, k);
                g.fontMaterial.SetColor("_UnderlayColor", glow);
                g.color = Color.Lerp(Ink, new Color32(120, 40, 20, 255), k);
                g.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.05f, 1.2f, k);
            }
        }

        void StopGlow()
        {
            foreach (int i in glowing)
            {
                var g = glyphLabels[i];
                if (g == null) continue;
                g.fontMaterial.DisableKeyword("UNDERLAY_ON");
                g.raycastTarget = false;
                g.color = Ink;
                g.rectTransform.localScale = Vector3.one;
            }
            glowing.Clear();
        }

        // ---- loupe ----
        void UpdateLens()
        {
            if (!focus || lensMask == null || Mouse.current == null) { SetLensVisible(false); return; }
            Vector2 screen = Mouse.current.position.ReadValue();
            if (!RectTransformUtility.RectangleContainsScreenPoint(paperGroup, screen, null)) { SetLensVisible(false); return; }

            RectTransformUtility.ScreenPointToLocalPointInRectangle(paperGroup, screen, null, out Vector2 onPaper);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(stage, screen, null, out Vector2 onStage);
            lensMask.rectTransform.anchoredPosition = onStage;
            lensRim.rectTransform.anchoredPosition = onStage;
            lensContent.anchoredPosition = -onPaper * loupeZoom;
            SetLensVisible(true);
        }

        void SetLensVisible(bool v)
        {
            if (lensMask == null || lensMask.gameObject.activeSelf == v) return;
            lensMask.gameObject.SetActive(v);
            lensRim.gameObject.SetActive(v);
        }

        void SyncLens()
        {
            if (lensText == null) return;
            lensText.text = paperText.text;
            int active = 0;
            for (int i = 0; i < revealLabels.Count; i++)
            {
                var src = revealLabels[i];
                if (!src.gameObject.activeSelf) continue;
                while (lensLabels.Count <= active)
                {
                    var t = Txt("Revealed", lensText.rectTransform, handFont, 36, (Color)new Color32(107, 36, 24, 255), TextAlignmentOptions.Center);
                    t.rectTransform.anchorMin = t.rectTransform.anchorMax = lensText.rectTransform.pivot;
                    t.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                    t.textWrappingMode = TextWrappingModes.NoWrap;
                    t.enableAutoSizing = true;
                    t.fontSizeMin = 16f;
                    t.fontSizeMax = 80f;
                    lensLabels.Add(t);
                }
                var dst = lensLabels[active++];
                dst.rectTransform.anchoredPosition = src.rectTransform.anchoredPosition;
                dst.rectTransform.sizeDelta = src.rectTransform.sizeDelta;
                dst.text = src.text;
                dst.gameObject.SetActive(true);
            }
            for (int i = active; i < lensLabels.Count; i++) lensLabels[i].gameObject.SetActive(false);
        }

        void BuildFocusUI()
        {
            if (focusDim != null) return;

            focusDim = Img("FocusDim", stage, null);
            focusDim.color = new Color(0f, 0f, 0f, 0f);
            focusDim.raycastTarget = true;
            Place(focusDim.rectTransform, -2000f, -2000f, 5920f, 5080f);
            var dimBtn = focusDim.gameObject.AddComponent<Button>();
            dimBtn.transition = Selectable.Transition.None;
            dimBtn.onClick.AddListener(() => { if (focus) ToggleFocus(); });
            focusDim.gameObject.SetActive(false);

            var card = Img("FocusNotes", stage, null);
            card.color = new Color32(226, 211, 170, 255);
            card.raycastTarget = true;
            focusPanel = card.rectTransform;
            PlaceCenter(focusPanel, 400f, 560f, 560f, 760f);
            focusPanel.localEulerAngles = new Vector3(0f, 0f, 2f);
            focusPanelHome = focusPanel.anchoredPosition;
            focusGroup = card.gameObject.AddComponent<CanvasGroup>();
            focusGroup.alpha = 0f;
            var ol = card.gameObject.AddComponent<Outline>();
            ol.effectColor = new Color(0f, 0f, 0f, 0.45f);
            ol.effectDistance = new Vector2(6f, -6f);

            focusTitle = Txt("Title", focusPanel, handFont, 44, Ink, TextAlignmentOptions.Center);
            var tr = focusTitle.rectTransform;
            tr.anchorMin = new Vector2(0f, 1f);
            tr.anchorMax = new Vector2(1f, 1f);
            tr.pivot = new Vector2(0.5f, 1f);
            tr.anchoredPosition = new Vector2(0f, -24f);
            tr.sizeDelta = new Vector2(-40f, 110f);
            focusPanel.gameObject.SetActive(false);

            focusHint = Txt("FocusHint", stage, handFont, 32, new Color32(230, 216, 180, 255), TextAlignmentOptions.Center);
            PlaceCenter(focusHint.rectTransform, 400f, 120f, 600f, 60f);
            focusHint.text = "Space or click outside - back";
            hintGroup = focusHint.gameObject.AddComponent<CanvasGroup>();
            hintGroup.alpha = 0f;
            hintGroup.blocksRaycasts = false;

            // loupe: a round mask with a magnified copy of the parchment inside
            lensRim = Img("LoupeRim", stage, lifeIcon);
            lensRim.color = new Color32(58, 36, 24, 255);
            lensRim.rectTransform.anchorMin = lensRim.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            lensRim.rectTransform.sizeDelta = Vector2.one * (lensSize + 16f);

            lensMask = Img("Loupe", stage, lifeIcon);
            lensMask.rectTransform.anchorMin = lensMask.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            lensMask.rectTransform.sizeDelta = Vector2.one * lensSize;
            lensMask.gameObject.AddComponent<Mask>().showMaskGraphic = false;

            lensContent = RT("Magnified", lensMask.rectTransform);
            lensContent.anchorMin = lensContent.anchorMax = new Vector2(0.5f, 0.5f);
            lensContent.pivot = Vector2.zero;
            lensContent.sizeDelta = paperGroup.sizeDelta;
            lensContent.localScale = Vector3.one * loupeZoom;
            var lensPaper = Img("PaperArt", lensContent, cursedPaper);
            Stretch(lensPaper.rectTransform);
            lensText = Txt("CursedText", lensContent, cursedFont, paperText.fontSize, paperText.color, paperText.alignment);
            var lr = lensText.rectTransform;
            var pr = paperText.rectTransform;
            lr.anchorMin = pr.anchorMin; lr.anchorMax = pr.anchorMax; lr.pivot = pr.pivot;
            lr.offsetMin = pr.offsetMin; lr.offsetMax = pr.offsetMax;
            lensText.lineSpacing = paperText.lineSpacing;
            lensText.enableAutoSizing = paperText.enableAutoSizing;
            lensText.fontSizeMin = paperText.fontSizeMin;
            lensText.fontSizeMax = paperText.fontSizeMax;
            lensText.wordSpacing = paperText.wordSpacing;
            lensRim.gameObject.SetActive(false);
            lensMask.gameObject.SetActive(false);
            focusHint.gameObject.SetActive(false);

            // zoom button on the carpet
            var zb = Img("ZoomButton", stage, null);
            zb.color = new Color32(224, 206, 168, 255);
            zb.raycastTarget = true;
            PlaceCenter(zb.rectTransform, 1790f, 960f, 230f, 64f);
            zb.rectTransform.localEulerAngles = new Vector3(0f, 0f, -2f);
            var zol = zb.gameObject.AddComponent<Outline>();
            zol.effectColor = new Color(0f, 0f, 0f, 0.4f);
            zol.effectDistance = new Vector2(3f, -3f);
            zoomButton = zb.gameObject.AddComponent<Button>();
            zoomButton.targetGraphic = zb;
            zoomButton.onClick.AddListener(ToggleFocus);
            var zl = Txt("Label", zb.transform, handFont, 32, Ink, TextAlignmentOptions.Center);
            Stretch(zl.rectTransform);
            zl.text = "LOUPE [Space]";
        }

        /// <summary>The notes card shown while zoomed: only the letters the current task needs.</summary>
        void RenderFocusPanel()
        {
            if (focusPanel == null || puzzle == null) return;
            if (RenderFocusLevel2()) return;

            // letters the task needs, and what the notebook says about them
            var rows = new List<(string glyph, bool glyphIsCursed, string letter)>();
            if (verdictPhase)
            {
                focusTitle.text = "Symbols of the last word";
                var letters = new SortedSet<char>();
                foreach (char c in puzzle.verdictWord) if (c >= 'A' && c <= 'Z') letters.Add(c);
                foreach (char c in letters)
                {
                    string known = NoteLetter(c - 'A');
                    rows.Add((c.ToString(), true, known ?? "?"));
                }
            }
            else
            {
                string word = puzzle.targets[Mathf.Clamp(found, 0, 2)];
                focusTitle.text = "Looking for:\n" + word;
                var seen = new HashSet<char>();
                foreach (char c in word)
                {
                    if (c < 'A' || c > 'Z' || !seen.Add(c)) continue;
                    int glyphIndex = -1;
                    for (int i = 0; i < 26; i++)
                        if (NoteLetter(i) == c.ToString()) { glyphIndex = i; break; }
                    rows.Add(glyphIndex >= 0 ? (((char)('A' + glyphIndex)).ToString(), true, c.ToString())
                                             : ("?", false, c.ToString()));
                }
            }

            const float rowH = 62f;
            float top = verdictPhase ? 185f : 250f;
            int perColumn = rows.Count > 10 ? (rows.Count + 1) / 2 : Mathf.Max(1, rows.Count);
            for (int r = 0; r < rows.Count; r++)
            {
                if (focusRows.Count <= r)
                {
                    var g = Txt("Glyph", focusPanel, cursedFont, 58, Ink, TextAlignmentOptions.Center);
                    var eq = Txt("Eq", focusPanel, handFont, 44, Ink, TextAlignmentOptions.Center);
                    var l = Txt("Letter", focusPanel, handFont, 54, Ink, TextAlignmentOptions.Center);
                    foreach (var t in new[] { g, eq, l })
                    {
                        var rt = t.rectTransform;
                        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                        rt.pivot = new Vector2(0.5f, 0.5f);
                        rt.sizeDelta = new Vector2(110f, rowH);
                    }
                    eq.text = "=";
                    focusRows.Add(new[] { g, eq, l });
                }
                var row = focusRows[r];
                float y = -(top + (r % perColumn) * rowH);
                bool two = rows.Count > perColumn;
                float x0 = two ? (r < perColumn ? 75f : 355f) : 170f;
                float step = two ? 65f : 110f;
                row[0].rectTransform.anchoredPosition = new Vector2(x0, y);
                row[1].rectTransform.anchoredPosition = new Vector2(x0 + step, y);
                row[2].rectTransform.anchoredPosition = new Vector2(x0 + step * 2f, y);
                foreach (var t in row) t.rectTransform.sizeDelta = new Vector2(step, rowH);
                row[0].font = rows[r].glyphIsCursed ? cursedFont : handFont;
                row[0].text = rows[r].glyph;
                row[2].text = rows[r].letter;
                var dim = new Color(Ink.r, Ink.g, Ink.b, 0.45f);
                row[0].color = rows[r].glyphIsCursed ? Ink : dim;
                row[2].color = rows[r].letter == "?" ? dim : Ink;
                foreach (var t in row) t.gameObject.SetActive(true);
            }
            for (int r = rows.Count; r < focusRows.Count; r++)
                foreach (var t in focusRows[r]) t.gameObject.SetActive(false);

            EnsureCardExample();
            cardExampleText.gameObject.SetActive(!verdictPhase);
            if (!verdictPhase) cardExampleText.text = ExampleFor(puzzle.targets[Mathf.Clamp(found, 0, 2)]);

            var size = focusPanel.sizeDelta;
            size.y = top + Mathf.Min(rows.Count, perColumn) * rowH + 50f;
            focusPanel.sizeDelta = size;
        }

        void EnsureCardExample()
        {
            if (cardExampleText == null)
            {
                cardExampleText = Txt("ApproxTranslation", focusPanel, cursedFont, 58, Ink, TextAlignmentOptions.Center);
                cardExampleText.characterSpacing = 8f;
                var rt = cardExampleText.rectTransform;
                rt.anchorMin = new Vector2(0f, 1f); rt.anchorMax = new Vector2(1f, 1f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(-40f, 70f);
                rt.anchoredPosition = new Vector2(0f, -170f);
            }
        }

        /// <summary>Letters the notebook already maps correctly.</summary>
        List<char> KnownLetters()
        {
            var list = new List<char>();
            if (noteFields == null) return list;
            for (int i = 0; i < 26; i++)
                if (NoteLetter(i) == ((char)('A' + i)).ToString()) list.Add((char)('A' + i));
            return list;
        }

        string NoteLetter(int fieldIndex)
        {
            var f = noteFields[fieldIndex];
            if (f == null || f.text.Length != 1) return null;
            char ch = f.text[0];
            return ch >= 'A' && ch <= 'Z' ? ch.ToString() : null;
        }

        // ---- animation helpers ----
        void SetPaperY(float y)
        {
            paperY = y;
            float x = Application.isPlaying ? paperX : paperOffsetTop.x;
            paperGroup.anchoredPosition = new Vector2(paperBasePos.x + x + shakeX, paperBasePos.y + y);
            paperGroup.localScale = Vector3.one * (Application.isPlaying ? paperScale : 1f);
        }

        IEnumerator MovePaper(float from, float to, float dur, Func<float, float> ease)
        {
            paperAnimating = true;
            float t = 0f;
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                SetPaperY(Mathf.LerpUnclamped(from, to, ease(Mathf.Clamp01(t / dur))));
                yield return null;
            }
            SetPaperY(to);
            paperAnimating = false;
        }

        IEnumerator Shake(float dur, float mag)
        {
            float t = 0f;
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                shakeX = (UnityEngine.Random.value * 2f - 1f) * mag * (1f - t / dur);
                SetPaperY(paperY);
                yield return null;
            }
            shakeX = 0f;
            SetPaperY(paperY);
        }

        IEnumerator Fade(Image img, float from, float to, float dur)
        {
            float t = 0f;
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                SetAlpha(img, Mathf.Lerp(from, to, t / dur));
                yield return null;
            }
            SetAlpha(img, to);
        }

        IEnumerator Pop(RectTransform rt)
        {
            float t = 0f, dur = 0.28f;
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                float s = EaseOutBack(Mathf.Clamp01(t / dur));
                rt.localScale = Vector3.one * Mathf.Max(0.01f, s);
                yield return null;
            }
            rt.localScale = Vector3.one;
        }

        static float EaseIn(float x) => x * x * x;
        static float EaseOutCubic(float x) => 1f - Mathf.Pow(1f - x, 3f);

        /// <summary>
        /// The desk assembles itself. Every piece slides in from the screen edge its art is cut at,
        /// and without overshoot, so the undrawn edges never come into view.
        /// </summary>
        IEnumerator Intro()
        {
            busy = true;
            PrepareItem(); // texts, numbers and the task are final before they come into view
            RectTransform Find(string n) => stage.Find(n) as RectTransform;
            var carpetParts = new[] { Find("Carpet"), Find("CarpetBit") };
            var bookParts = new[] { Find("Notes"), Find("Notebook") };
            var taskParts = new[] { taskGroup };

            var all = new List<(RectTransform rt, Vector2 home, Vector2 from, float delay)>();
            void Add(RectTransform[] parts, Vector2 offset, float delay)
            {
                foreach (var rt in parts)
                    if (rt != null) all.Add((rt, rt.anchoredPosition, rt.anchoredPosition + offset, delay));
            }
            Add(carpetParts, new Vector2(0f, 1100f), 0f);      // carpet is cut at the top and right: comes from the top
            Add(bookParts, new Vector2(-700f, 0f), 0.15f);     // book is cut at the left: comes from the left
            Add(taskParts, new Vector2(0f, -420f), 0.3f);      // task paper comes up from below
            if (hudWindow != null) all.Add((hudWindow, hudWindow.anchoredPosition, hudWindow.anchoredPosition + new Vector2(0f, 480f), 0.45f));
            if (hudInfo != null) all.Add((hudInfo, hudInfo.anchoredPosition, hudInfo.anchoredPosition + new Vector2(380f, 0f), 0.6f));
            foreach (var a in all) a.rt.anchoredPosition = a.from;
            // park the cursed sheet below the screen until the desk is ready (and keep the scroll from pulling it back)
            SetPaperY(-1400f);
            paperTargetY = -1400f;
            if (week == 1) yield return StartCoroutine(WelcomeScreen());
            yield return StartCoroutine(DayStartScreen());

            Sfx("sfx_paper", 0.5f);
            float t = 0f, dur = 0.7f, end = 0.6f + dur;
            while (t < end)
            {
                t += Time.unscaledDeltaTime;
                foreach (var a in all)
                    a.rt.anchoredPosition = Vector2.Lerp(a.from, a.home, EaseOutCubic(Mathf.Clamp01((t - a.delay) / dur)));
                yield return null;
            }
            foreach (var a in all) a.rt.anchoredPosition = a.home;
            yield return StartCoroutine(NextItem(true));
        }
        static float EaseOutBack(float x)
        {
            const float c1 = 1.4f, c3 = c1 + 1f;
            return 1f + c3 * Mathf.Pow(x - 1f, 3f) + c1 * Mathf.Pow(x - 1f, 2f);
        }

        static void SetAlpha(Graphic g, float a)
        {
            var c = g.color;
            c.a = a;
            g.color = c;
        }

        // =====================================================================
        // Building the UI (called from the editor menu, or automatically)
        // =====================================================================
        [ContextMenu("Build UI")]
        public void Build()
        {
            var old = transform.Find("UI");
            if (old != null)
            {
                if (Application.isPlaying) Destroy(old.gameObject);
                else DestroyImmediate(old.gameObject);
            }

            var uiGO = new GameObject("UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            uiGO.transform.SetParent(transform, false);
            canvas = uiGO.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = uiGO.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var root = (RectTransform)uiGO.transform;

            // background fills any aspect ratio
            var bg = Img("Background", root, bgWood);
            if (bgWood == null) bg.color = new Color32(88, 46, 46, 255);
            Stretch(bg.rectTransform);

            stage = RT("Stage", root);
            stage.anchorMin = stage.anchorMax = new Vector2(0.5f, 0.5f);
            stage.pivot = new Vector2(0.5f, 0.5f);
            stage.sizeDelta = new Vector2(1920f, 1080f);
            stage.anchoredPosition = Vector2.zero;

            if (carpet) PlaceSprite(Img("Carpet", stage, carpet), carpet, carpetOffset);
            if (carpetBit) PlaceSprite(Img("CarpetBit", stage, carpetBit), carpetBit, carpetOffset);
            if (notes) PlaceSprite(Img("Notes", stage, notes), notes, Vector2.zero);
            if (taskPaper) PlaceSprite(Img("TaskPaper", stage, taskPaper), taskPaper, taskPaperOffset);

            BuildNotebook();
            BuildTaskBlock();
            BuildPaper();
            BuildCarpetUI();

            // overlays
            flash = Img("FlashRed", root, null);
            flash.color = new Color(0.55f, 0.05f, 0.05f, 0f);
            Stretch(flash.rectTransform);
            dark = Img("Dark", root, null);
            dark.color = new Color(0f, 0f, 0f, 0f);
            Stretch(dark.rectTransform);
            blackoutText = Txt("BlackoutText", root, handFont, 56, new Color32(232, 220, 192, 255), TextAlignmentOptions.Center);
            blackoutText.rectTransform.anchorMin = blackoutText.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            blackoutText.rectTransform.sizeDelta = new Vector2(1300f, 500f);
            blackoutText.gameObject.SetActive(false);

            // preview text in the editor
            if (!Application.isPlaying && wordsJson != null)
            {
                var previewDb = WordDatabase.FromJson(wordsJson.text);
                if (previewDb.targets.Length >= 3)
                {
                    puzzle = CipherPuzzle.Generate(previewDb, new System.Random(7), junkWordsInText, decoysForEachTarget);
                    foundIdx.Clear();
                    found = 0;
                    RenderPaper();
                    RenderTask();
                    puzzle = null;
                }
            }
            SetPaperY(paperOffsetTop.y);
            paperTargetY = paperOffsetTop.y;
        }

        void BuildNotebook()
        {
            var book = RT("Notebook", stage);
            Place(book, 0f, 0f, 1920f, 1080f);
            noteFields = new TMP_InputField[26];
            float[] colX = { 48f, 198f, 345f };
            for (int i = 0; i < 26; i++)
            {
                int col = i < 9 ? 0 : (i < 18 ? 1 : 2);
                int row = i - col * 9;
                float cy = 1080f - (100f + row * 72f);
                char letter = (char)('A' + i);

                var g = Txt("Glyph_" + letter, book, cursedFont, 52, Ink, TextAlignmentOptions.Center);
                g.text = letter.ToString();
                PlaceCenter(g.rectTransform, colX[col], cy, 64f, 72f);

                noteFields[i] = CreateNoteField(book, letter);
                PlaceCenter((RectTransform)noteFields[i].transform, colX[col] + 54f, cy, 68f, 72f);
            }
        }

        TMP_InputField CreateNoteField(Transform parent, char letter)
        {
            var go = TMP_DefaultControls.CreateInputField(new TMP_DefaultControls.Resources());
            go.name = "Note_" + letter;
            go.transform.SetParent(parent, false);
            var bgImg = go.GetComponent<Image>();
            bgImg.sprite = null;
            bgImg.color = new Color(1f, 1f, 1f, 0f);

            var f = go.GetComponent<TMP_InputField>();
            f.characterLimit = 1;
            f.lineType = TMP_InputField.LineType.SingleLine;
            f.customCaretColor = true;
            f.caretColor = Ink;
            f.caretWidth = 3;
            f.selectionColor = new Color(0.55f, 0.35f, 0.2f, 0.35f);
            var cb = f.colors;
            cb.normalColor = cb.highlightedColor = cb.pressedColor = cb.selectedColor = Color.white;
            f.colors = cb;

            if (f.textComponent != null)
            {
                if (handFont) f.textComponent.font = handFont;
                f.textComponent.fontSize = 48;
                f.textComponent.color = Ink;
                f.textComponent.alignment = TextAlignmentOptions.Center;
            }
            if (f.placeholder is TMP_Text ph) ph.text = "";

            var area = go.transform.Find("Text Area") as RectTransform;
            if (area != null)
            {
                area.offsetMin = Vector2.zero;
                area.offsetMax = Vector2.zero;
            }
            return f;
        }

        void BuildTaskBlock()
        {
            var block = RT("TaskBlock", stage);
            PlaceCenter(block, 380f, 205f, 330f, 230f);
            block.localEulerAngles = new Vector3(0f, 0f, -4f);

            taskText = Txt("TaskList", block, handFont, 42, Ink, TextAlignmentOptions.TopLeft);
            Stretch(taskText.rectTransform);
            taskText.lineSpacing = -8f;

            taskVerdictText = Txt("TaskVerdict", block, cursedFont, 40, Ink, TextAlignmentOptions.BottomLeft);
            var r = taskVerdictText.rectTransform;
            r.anchorMin = new Vector2(0f, 0f);
            r.anchorMax = new Vector2(1f, 0f);
            r.pivot = new Vector2(0f, 0f);
            r.anchoredPosition = new Vector2(0f, 8f);
            r.sizeDelta = new Vector2(0f, 60f);
        }

        void BuildPaper()
        {
            paperBasePos = cursedPaper != null ? cursedPaper.rect.position : new Vector2(526f, 42f);
            Vector2 size = cursedPaper != null ? cursedPaper.rect.size : new Vector2(810f, 1019f);

            paperGroup = RT("Paper", stage);
            Place(paperGroup, paperBasePos.x + paperOffsetTop.x, paperBasePos.y + paperOffsetTop.y, size.x, size.y);

            var art = Img("PaperArt", paperGroup, cursedPaper);
            Stretch(art.rectTransform);
            art.raycastTarget = true; // catches scroll and drag on the margins
            paperGroup.gameObject.AddComponent<PaperScroll>().owner = this;

            paperText = Txt("CursedText", paperGroup, cursedFont, 40, CursedInk, TextAlignmentOptions.TopLeft);
            var r = paperText.rectTransform;
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = new Vector2(110f, 120f);
            r.offsetMax = new Vector2(-60f, -120f);
            paperText.lineSpacing = 10f;
            paperText.wordSpacing = wordGap;
            paperText.raycastTarget = true;
            paperText.gameObject.AddComponent<PaperTextInput>().owner = this;
        }

        void BuildCarpetUI()
        {
            itemLabel = Txt("ItemLabel", stage, handFont, 40, new Color32(226, 210, 172, 255), TextAlignmentOptions.Right);
            PlaceCenter(itemLabel.rectTransform, 1560f, 1030f, 260f, 60f);
            itemLabel.text = "ITEM 1";

            lifeIcons = new Image[maxLives];
            for (int i = 0; i < maxLives; i++)
            {
                lifeIcons[i] = Img("Life" + (i + 1), stage, lifeIcon);
                lifeIcons[i].color = LifeColor;
                PlaceCenter(lifeIcons[i].rectTransform, 1740f + i * 56f, 1030f, 40f, 40f);
            }

            verdictHint = Txt("VerdictHint", stage, handFont, 40, new Color32(230, 216, 180, 255), TextAlignmentOptions.Center);
            PlaceCenter(verdictHint.rectTransform, 1755f, 600f, 400f, 240f);
            verdictHint.text = "";

            cursedButton = Stamp("Stamp_Cursed", "CURSED", new Color32(112, 26, 26, 255), new Color32(242, 230, 204, 255), new Vector2(1755f, 420f), 4f);
            cleanButton = Stamp("Stamp_Clean", "CLEAN", new Color32(224, 206, 168, 255), new Color32(66, 42, 30, 255), new Vector2(1755f, 300f), -3f);
        }

        Button Stamp(string name, string label, Color plate, Color ink, Vector2 center, float rot)
        {
            var img = Img(name, stage, null);
            img.color = plate;
            img.raycastTarget = true;
            PlaceCenter(img.rectTransform, center.x, center.y, 280f, 90f);
            img.rectTransform.localEulerAngles = new Vector3(0f, 0f, rot);
            var outline = img.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.4f);
            outline.effectDistance = new Vector2(4f, -4f);

            var b = img.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            var cb = b.colors;
            cb.highlightedColor = new Color(1f, 0.9f, 0.8f);
            cb.pressedColor = new Color(0.75f, 0.7f, 0.65f);
            b.colors = cb;

            var t = Txt("Label", img.transform, handFont, 52, ink, TextAlignmentOptions.Center);
            Stretch(t.rectTransform);
            t.text = label;
            return b;
        }

        // ---- small UI helpers ----
        static RectTransform RT(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        static Image Img(string name, Transform parent, Sprite sprite)
        {
            var rt = RT(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.raycastTarget = false;
            return img;
        }

        static TextMeshProUGUI Txt(string name, Transform parent, TMP_FontAsset font, float size, Color color, TextAlignmentOptions align)
        {
            var rt = RT(name, parent);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) t.font = font;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.Normal;
            return t;
        }

        static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        static void Place(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = Vector2.zero;
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        static void PlaceCenter(RectTransform rt, float cx, float cy, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(cx, cy);
            rt.sizeDelta = new Vector2(w, h);
        }

        static void PlaceSprite(Image img, Sprite s, Vector2 offset)
        {
            var r = s.rect;
            Place(img.rectTransform, r.x + offset.x, r.y + offset.y, r.width, r.height);
        }
    }
}
