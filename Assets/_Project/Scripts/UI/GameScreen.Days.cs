using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TLOW
{
    [Serializable]
    public struct DayPlan
    {
        [Tooltip("Items of difficulty 1")] public int level1;
        [Tooltip("Items of difficulty 2")] public int level2;
        [Tooltip("Timer of the day in seconds, 0 = Day Seconds")] public int seconds;
        public DayPlan(int level1, int level2, int seconds = 0) { this.level1 = level1; this.level2 = level2; this.seconds = seconds; }
    }

    // Work days: schedule, day counter, end of day, and the task paper of difficulty 2.
    public partial class GameScreen
    {
        [Header("Days")]
        [Tooltip("Day the game starts with (handy for testing)")]
        public int startDay = 1;
        public DayPlan[] weekPlan =
        {
            new DayPlan(1, 0),
            new DayPlan(2, 0),
            new DayPlan(1, 1),
            new DayPlan(2, 1),
            new DayPlan(3, 0, 240),
            new DayPlan(2, 2, 300),
            new DayPlan(3, 2, 360),
        };

        [Tooltip("Timer of a work day in seconds")]
        public int daySeconds = 180;

        [Tooltip("Scene opened after the week is won")]
        public string menuScene = "MainMenu";

        [Header("Word assembly")]
        [Tooltip("Share of letters of every word that is already written in the answer")]
        [Range(0f, 0.8f)] public float givenShare = 0.4f;

        [Header("Cheats")]
        [Tooltip("F10 - next item, F11 - next day. Always on in the editor; tick to keep them in a build")]
        public bool cheatsInBuild = false;

        static readonly Color GreenDigit = new Color32(40, 120, 45, 255);
        static readonly Color RedDigit = new Color32(165, 30, 25, 255);

        const float PaperShift = 85f;

        int itemsDone, correctToday, cursedStory;
        readonly List<int> cleanPacks = new List<int>();
        TextMeshProUGUI greenText, redText;

        DayPlan Today
        {
            get
            {
                var plan = weekPlan[Mathf.Clamp(week, 1, weekPlan.Length) - 1];
                if (plan.level2 > 0 && plan.level1 < 1) plan.level1 = 1; // a day never opens with difficulty 2
                return plan;
            }
        }
        int ItemsToday => Today.level1 + Today.level2;

        void SetupDays()
        {
            var balance = Resources.Load<GameBalance>("GameBalance");
            if (balance != null && balance.days != null && balance.days.Length > 0)
            {
                weekPlan = balance.days;
                daySeconds = balance.daySeconds;
                givenShare = balance.givenShare;
                junkWordsInText = balance.junkWordsInText;
                decoysForEachTarget = balance.decoysForEachTarget;
            }
            int day = GameSettings.PickedDay > 0 ? GameSettings.PickedDay : startDay;
            StartDay(Mathf.Clamp(day, 1, weekPlan.Length));
        }

        void StartDay(int day)
        {
            week = day; // the big number on the info panel is the current day
            itemsDone = 0;
            correctToday = 0;
            timeLeft = Today.seconds > 0 ? Today.seconds : daySeconds;
        }

        static readonly string[] DayNames = { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };

        static string DayName(int day) => DayNames[(Mathf.Max(1, day) - 1) % DayNames.Length];

        // ---- day timer ----
        TextMeshProUGUI timerText;
        float timeLeft;
        int shownSeconds = -1;
        bool paused;

        /// <summary>The clock runs only while the player can act: not during animations, reports or blackouts.</summary>
        void UpdateTimer(Keyboard kb)
        {
            bool idle = !busy && puzzle != null;
            if (kb != null && kb.escapeKey.wasPressedThisFrame && (paused || (idle && !paperAnimating && !focusAnimating)))
                SetPaused(!paused);

            if (!paused && idle)
            {
                timeLeft = Mathf.Max(0f, timeLeft - Mathf.Min(Time.unscaledDeltaTime, 0.5f));
                if (timeLeft <= 0f && !paperAnimating && !focusAnimating && itemsDone < ItemsToday)
                    StartCoroutine(TimeUp());
            }
            RenderTimer();
        }

        void RenderTimer()
        {
            if (timerText == null) return;
            int seconds = Mathf.CeilToInt(timeLeft);
            if (seconds == shownSeconds) return;
            shownSeconds = seconds;
            timerText.text = (seconds / 60) + ":" + (seconds % 60).ToString("00");
            timerText.color = seconds <= 30 ? new Color32(225, 70, 55, 255) : new Color32(232, 196, 110, 255);
            if (seconds > 0 && seconds <= 10) Sfx("sfx_hover", 0.8f);
        }

        /// <summary>The shift is over and items are left: fired.</summary>
        IEnumerator TimeUp()
        {
            busy = true;
            yield return StartCoroutine(Fired(Dialogues.Text("fired_time").Replace("{left}", (ItemsToday - itemsDone).ToString())));
        }

        /// <summary>F10 passes the current item, F11 passes the whole day (both count as correct).</summary>
        void UpdateCheats(Keyboard kb)
        {
            if (kb == null || !(Application.isEditor || cheatsInBuild)) return;
            bool nextItem = kb.f10Key.wasPressedThisFrame;
            bool nextDay = kb.f11Key.wasPressedThisFrame;
            // not while a sheet is moving, a report is on screen or during a blackout
            if (!(nextItem || nextDay) || busy || paperAnimating || focusAnimating || puzzle == null) return;

            if (nextDay)
            {
                // every other item left today counts as done and correct
                int skipped = ItemsToday - itemsDone - 1;
                itemsDone += skipped;
                correctToday += skipped;
                for (int i = 0; i < skipped; i++) results.Add(Skipped("Skipped item"));
            }
            busy = true;
            results.Add(Skipped(ArtifactName));
            FinishItem(true);
            StartCoroutine(Advance(false));
        }

        VerdictRecord Skipped(string name) => new VerdictRecord { item = item, itemName = name + " (cheat)", playerVerdict = "SKIPPED", correct = true };

        /// <summary>The next item of today: first all of difficulty 1, then difficulty 2.</summary>
        CipherPuzzle NextPuzzle()
        {
            if (itemsDone >= Today.level1 && db.packsCursed.Count > 0 && db.packsClean.Count > 0)
            {
                bool cursed = rng.Next(2) == 0;
                string[] pack;
                if (cursed)
                {
                    pack = db.packsCursed[cursedStory % db.packsCursed.Count];
                    cursedStory++;
                }
                else
                {
                    if (cleanPacks.Count == 0)
                    {
                        for (int i = 0; i < db.packsClean.Count; i++) cleanPacks.Add(i);
                        CipherPuzzle.Shuffle(cleanPacks, rng);
                    }
                    pack = db.packsClean[cleanPacks[0]];
                    cleanPacks.RemoveAt(0);
                }
                return CipherPuzzle.GenerateMarked(db, rng, pack, cursed, junkWordsInText + 3);
            }
            return CipherPuzzle.Generate(db, rng, junkWordsInText, decoysForEachTarget, KnownLetters());
        }

        /// <summary>An item is over: a verdict was given or it was lost in a blackout.</summary>
        void FinishItem(bool correct)
        {
            itemsDone++;
            if (correct) correctToday++;
            RefreshInfo();
        }

        /// <summary>Closes the day if all its items are done, then brings the next item.</summary>
        IEnumerator Advance(bool afterBlackout)
        {
            busy = true;
            if (itemsDone >= ItemsToday)
            {
                bool passed = correctToday * 2 >= itemsDone; // at least half of the verdicts
                bool perfect = correctToday == itemsDone;
                bool lastDay = week >= weekPlan.Length;
                weekLog.Add(new DayTotal { day = week, correct = correctToday, total = itemsDone });

                yield return StartCoroutine(DayReportScreen(passed, perfect, lastDay));
                if (!passed)
                {
                    yield return StartCoroutine(Fired(Dialogues.Text("fired_mistakes")));
                    yield break;
                }
                if (lastDay)
                {
                    yield return StartCoroutine(Victory());
                    yield break;
                }
                if (perfect) { lives = maxLives; RefreshLives(); }
                StartDay(week + 1);
                yield return StartCoroutine(DayStartScreen());
            }
            yield return StartCoroutine(NextItem(afterBlackout));
        }

        /// <summary>Difficulty 2 is about the digits and the phrase: the notebook gets the whole alphabet.</summary>
        void RevealAllLetters()
        {
            for (int i = 0; i < 26; i++)
                if (noteFields[i] != null) noteFields[i].text = ((char)('A' + i)).ToString();
        }

        // ---- answer sheet of difficulty 2: three rows, cursed word on the left, its translation on the right ----
        TextMeshProUGUI[] phraseWords, phraseAnswers;

        // letters already written for the player; positions count through all words of the answer
        readonly HashSet<int> givenSlots = new HashSet<int>();

        string[] AnswerWords => puzzle.level == 2 ? puzzle.targets : new[] { puzzle.verdictWord };

        /// <summary>How many letters the player still has to write.</summary>
        int AnswerLimit
        {
            get
            {
                int letters = 0;
                foreach (var word in AnswerWords) letters += word.Length;
                return letters - givenSlots.Count;
            }
        }

        void PickGivenLetters()
        {
            givenSlots.Clear();
            int start = 0;
            foreach (var word in AnswerWords)
            {
                var places = new List<int>();
                for (int i = 0; i < word.Length; i++) places.Add(start + i);
                CipherPuzzle.Shuffle(places, rng);
                int count = Mathf.Clamp(Mathf.RoundToInt(word.Length * givenShare), 0, word.Length - 1);
                for (int i = 0; i < count; i++) givenSlots.Add(places[i]);
                start += word.Length;
            }
        }

        /// <summary>One word of the answer: given letters, then typed ones, "_" for the rest.</summary>
        string Slots(string word, int start, ref int typed)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < word.Length; i++)
            {
                if (i > 0) sb.Append(' ');
                if (givenSlots.Contains(start + i)) sb.Append("<color=#8A5A32>").Append(word[i]).Append("</color>");
                else if (typed < draft.Length) sb.Append(draft[typed++]);
                else { sb.Append('_'); typed++; }
            }
            return sb.ToString();
        }

        /// <summary>The answer can be written and erased from the keyboard (physical keys, any layout).</summary>
        void UpdateAnswerTyping(Keyboard kb)
        {
            if (kb == null || !verdictPhase || !verdictView || busy || TypingInField()) return;
            if (kb.ctrlKey.isPressed || kb.altKey.isPressed) return;
            for (var key = Key.A; key <= Key.Z; key++)
                if (kb[key].wasPressedThisFrame) AddLetter((char)('A' + (key - Key.A)));
        }

        void AddLetter(char letter)
        {
            if (draft.Length >= AnswerLimit) return;
            draft += letter;
            Sfx("sfx_scratch", 0.3f);
            RenderDraft();
        }

        /// <summary>The typed letters fill the three words one after another. False for difficulty 1.</summary>
        bool RenderPhraseAnswer()
        {
            if (puzzle == null || puzzle.level != 2)
            {
                HidePhrase();
                draftText.rectTransform.anchoredPosition = new Vector2(0f, -118f);
                return false;
            }
            EnsurePhraseUI();
            int typed = 0, start = 0;
            for (int k = 0; k < 3; k++)
            {
                string word = puzzle.targets[k];
                string slots = Slots(word, start, ref typed);
                start += word.Length;
                phraseWords[k].text = word;
                phraseWords[k].alpha = 1f;
                phraseAnswers[k].text = slots;
                phraseWords[k].gameObject.SetActive(true);
                phraseAnswers[k].gameObject.SetActive(true);
                phraseWords[k].transform.SetAsLastSibling();
                phraseAnswers[k].transform.SetAsLastSibling();
            }
            draftText.rectTransform.anchoredPosition = new Vector2(0f, -128f);
            draftText.text = draft.Length == 0
                ? "<alpha=#77>click symbols or type"
                : "<alpha=#77>click here or Backspace - erase";
            return true;
        }

        void EnsurePhraseUI()
        {
            if (phraseWords != null) return;
            var parent = draftText.rectTransform.parent;
            phraseWords = new TextMeshProUGUI[3];
            phraseAnswers = new TextMeshProUGUI[3];
            TextMeshProUGUI Cell(string name, TMP_FontAsset font, TextAlignmentOptions align, float x, float y)
            {
                var t = Txt(name, parent, font, 44, Ink, align);
                var rt = t.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(220f, 62f);
                rt.anchoredPosition = new Vector2(x, y);
                t.textWrappingMode = TextWrappingModes.NoWrap;
                t.enableAutoSizing = true;
                t.fontSizeMin = 16f;
                t.fontSizeMax = 44f;
                return t;
            }
            for (int k = 0; k < 3; k++)
            {
                float y = 76f - k * 70f;
                phraseWords[k] = Cell("PhraseWord", cursedFont, TextAlignmentOptions.Right, -122f, y);
                phraseAnswers[k] = Cell("PhraseAnswer", handFont, TextAlignmentOptions.Left, 122f, y);
                phraseAnswers[k].raycastTarget = true; // click erases, like the answer line
                var click = phraseAnswers[k].gameObject.AddComponent<GlyphClick>();
                click.owner = this;
                click.index = -1;
            }
        }

        void HidePhrase()
        {
            if (phraseWords == null) return;
            for (int k = 0; k < 3; k++)
            {
                phraseWords[k].gameObject.SetActive(false);
                phraseAnswers[k].gameObject.SetActive(false);
            }
        }

        /// <summary>After the verdict the cursed words fade (the cursed font has no glyph to strike them through).</summary>
        void FadeVerdictOnPaper()
        {
            if (puzzle.level == 1) taskVerdictText.text = "<alpha=#66>" + puzzle.verdictWord;
            else if (phraseWords != null)
                foreach (var t in phraseWords) t.alpha = 0.4f;
        }

        /// <summary>Task paper for difficulty 2. False for difficulty 1.</summary>
        bool RenderTaskLevel2()
        {
            bool second = puzzle.level == 2;
            bool marking = second && !verdictPhase;
            if (second) EnsureDigitUI();
            if (greenText != null)
            {
                greenText.gameObject.SetActive(marking);
                redText.gameObject.SetActive(marking);
            }

            if (!second)
            {
                // difficulty 1 layout
                HidePhrase();
                // the list sits lower on the small paper; the zoomed paper grows more than its text
                taskText.margin = new Vector4(-PaperShift, verdictPhase ? 0f : 38f, PaperShift, 0f);
                taskText.alignment = TextAlignmentOptions.Top;
                taskVerdictText.margin = new Vector4(-PaperShift, 0f, PaperShift, 0f);
                taskVerdictText.alignment = TextAlignmentOptions.Bottom;
                return false;
            }

            taskText.alignment = TextAlignmentOptions.Center;
            taskText.margin = new Vector4(-PaperShift, 32f, PaperShift, 0f); // the block sits right of the paper's middle
            taskText.text = marking
                ? "<size=65%>Mark words with <color=#28782D>green</color>\nand without <color=#A51E19>red</color></size>\n\n\n<size=65%>Marked: " + found + " / 3</size>"
                : "";
            greenText.text = puzzle.greenDigit.ToString();
            redText.text = puzzle.redDigit.ToString();
            taskVerdictText.text = ""; // the phrase is on the answer sheet (RenderPhraseAnswer)

            RenderReading();
            RenderFocusPanel();
            RefreshInfo();
            return true;
        }

        void EnsureDigitUI()
        {
            if (greenText != null) return;
            var block = taskText.rectTransform.parent;
            TextMeshProUGUI Digit(string name, Color color, float x)
            {
                var t = Txt(name, block, cursedFont, 72, color, TextAlignmentOptions.Center);
                var rt = t.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(110f, 80f);
                rt.anchoredPosition = new Vector2(x, -6f);
                return t;
            }
            greenText = Digit("GreenDigit", GreenDigit, -70f - PaperShift);
            redText = Digit("RedDigit", RedDigit, 70f - PaperShift);
        }

        /// <summary>Loupe card while marking words in difficulty 2. False otherwise.</summary>
        bool RenderFocusLevel2()
        {
            bool marking = puzzle.level == 2 && !verdictPhase;
            if (!marking) return false;
            focusTitle.text = "Green digit: yes\nRed digit: no";
            foreach (var row in focusRows)
                foreach (var t in row) t.gameObject.SetActive(false);
            EnsureCardExample();
            cardExampleText.gameObject.SetActive(true);
            cardExampleText.text = "<color=#28782D>" + puzzle.greenDigit + "</color>   <color=#A51E19>" + puzzle.redDigit + "</color>";
            focusPanel.sizeDelta = new Vector2(focusPanel.sizeDelta.x, 260f);
            return true;
        }
    }
}
