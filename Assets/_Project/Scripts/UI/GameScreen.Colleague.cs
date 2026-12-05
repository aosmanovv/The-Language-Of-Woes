using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TLOW
{
    // The colleague who explains new things, and the card of the item lying in the analyzer.
    public partial class GameScreen
    {
        bool talking;

        /// <summary>The colleague comes once per game for every topic. The day timer stands still meanwhile.</summary>
        IEnumerator Explain(string topic)
        {
            var lines = Dialogues.Colleague(topic); // the texts are in Resources/Texts/dialogues.json
            if (lines.Length == 0 || GameSettings.TutorialSkipped || GameSettings.Explained.Contains(topic)) yield break;
            while (talking) yield return null;
            GameSettings.Explained.Add(topic);
            talking = true;
            bool wasBusy = busy;
            busy = true;

            var s = NewScreen("Colleague", false, 0.35f);
            var art = ScreenArt.Load();
            if (art.menuBackground != null)
            {
                var frame = Img("Frame", s.page, null);
                frame.color = new Color32(46, 28, 24, 255);
                PlaceCenter(frame.rectTransform, 1640f, 330f, 484f, 564f);
                var rt = RT("Face", s.page);
                PlaceCenter(rt, 1640f, 330f, 460f, 540f);
                var face = rt.gameObject.AddComponent<RawImage>();
                face.texture = art.menuBackground;
                face.uvRect = new Rect(0.305f, 0.12f, 0.385f, 0.80f);
                face.raycastTarget = false;
            }
            Card(s.page, 920f, 250f, 940f, 420f);
            var text = Line(s.page, "", 920f, 265f, 700f, 220f, 42f, Ink);
            Line(s.page, "click to continue", 920f, 115f, 500f, 36f, 26f, CursedInk);

            bool clicked = false;
            var catcher = Img("Catcher", s.root, null);
            catcher.color = Color.clear;
            catcher.raycastTarget = true;
            Stretch(catcher.rectTransform);
            catcher.gameObject.AddComponent<Button>().onClick.AddListener(() => clicked = true);
            // the page (with its Skip button) lies above the click catcher; its pictures let clicks through
            s.page.SetAsLastSibling();
            Press(s.page, "Skip", 1270f, 500f, 240f, 80f, () => { GameSettings.TutorialSkipped = true; clicked = true; });

            Sfx("sfx_paper", 0.5f);
            for (int i = 0; i < lines.Length && !GameSettings.TutorialSkipped; i++)
            {
                text.text = lines[i];
                if (i == 0) yield return StartCoroutine(FadeGroup(s.group, 0f, 1f, 0.3f));
                clicked = false;
                while (!clicked) yield return null;
                Sfx("sfx_scratch", 0.4f);
            }
            yield return StartCoroutine(FadeGroup(s.group, 1f, 0f, 0.25f));
            Destroy(s.go);
            busy = wasBusy;
            talking = false;
        }

        // ---- the item in the analyzer ----
        readonly List<int> artifactBag = new List<int>();
        int artifact;
        bool cardReady;
        GameObject itemCard;
        TextMeshProUGUI cardHead, cardName, cardInfo;

        void PickArtifact()
        {
            if (artifactBag.Count == 0)
            {
                for (int i = 0; i < Dialogues.ItemCount; i++) artifactBag.Add(i);
                if (artifactBag.Count == 0) artifactBag.Add(0);
                CipherPuzzle.Shuffle(artifactBag, rng);
            }
            artifact = artifactBag[0];
            artifactBag.RemoveAt(0);
        }

        string ArtifactName => Dialogues.ItemAt(artifact).name;

        void UpdateItemCard()
        {
            bool show = cardReady && puzzle != null && !verdictPhase && !verdictView && !focus && !focusAnimating;
            if (itemCard == null)
            {
                if (!show) return;
                var root = RT("ItemCard", stage);
                Place(root, 0f, 0f, 1920f, 1080f);
                root.SetSiblingIndex(paperGroup.GetSiblingIndex());
                itemCard = root.gameObject;
                Card(root, 1755f, 140f, 320f, 250f);
                cardHead = Line(root, "", 1755f, 207f, 240f, 28f, 22f, CursedInk);
                cardName = Line(root, "", 1755f, 166f, 250f, 46f, 34f, Ink);
                cardInfo = Line(root, "", 1755f, 100f, 240f, 78f, 22f, Ink);
            }
            if (itemCard.activeSelf != show) itemCard.SetActive(show);
            if (!show) return;
            string head = "In the analyzer: " + Mathf.Min(itemsDone + 1, ItemsToday) + " of " + ItemsToday;
            if (cardHead.text != head) cardHead.text = head;
            if (cardName.text != ArtifactName)
            {
                cardName.text = ArtifactName;
                cardInfo.text = Dialogues.ItemAt(artifact).description;
            }
        }
    }
}
