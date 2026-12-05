using System;
using UnityEngine;

namespace TLOW
{
    /// <summary>Every spoken or story text of the game, read from Resources/Texts/dialogues.json.</summary>
    public static class Dialogues
    {
        [Serializable] public class Talk { public string id; public string[] lines; }
        [Serializable] public class Note { public int day; public string text; }
        [Serializable] public class Phrase { public string id; public string text; }
        [Serializable] public class Lines { public string[] lines; }
        [Serializable] public class Item { public string name; public string description; }
        [Serializable] public class ItemList { public Item[] list; }
        [Serializable] public class Memo { public string title; public Lines[] pages; public string ps; public string next; public string button; }

        [Serializable]
        class Book
        {
            public Memo welcome;
            public Talk[] colleague;
            public Note[] bossNotes;
            public Phrase[] phrases;
            public Lines credits;
            public ItemList items;
        }

        static Book book;
        static readonly Item Unknown = new Item { name = "Unknown item", description = "" };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() => book = null;

        static Book Data
        {
            get
            {
                if (book != null) return book;
                var file = Resources.Load<TextAsset>("Texts/dialogues");
                if (file == null) Debug.LogError("[Dialogues] Resources/Texts/dialogues.json is missing.");
                else
                {
                    try { book = JsonUtility.FromJson<Book>(file.text); }
                    catch (ArgumentException e) { Debug.LogError("[Dialogues] dialogues.json is broken: " + e.Message); }
                }
                return book ?? (book = new Book());
            }
        }

        /// <summary>The colleague's lines for a topic; empty if there are none.</summary>
        public static string[] Colleague(string id)
        {
            var talk = Data.colleague == null ? null : Array.Find(Data.colleague, t => t.id == id);
            return talk != null && talk.lines != null ? talk.lines : new string[0];
        }

        public static string BossNote(int day)
        {
            var note = Data.bossNotes == null ? null : Array.Find(Data.bossNotes, n => n.day == day);
            return note != null ? note.text : "";
        }

        /// <summary>A single phrase; shows [id] if it is missing, so the gap is easy to spot.</summary>
        public static string Text(string id)
        {
            var phrase = Data.phrases == null ? null : Array.Find(Data.phrases, p => p.id == id);
            return phrase != null ? phrase.text : "[" + id + "]";
        }

        /// <summary>The greeting memo shown before day 1; null if it is not written.</summary>
        public static Memo Welcome => Data.welcome != null && Data.welcome.pages != null && Data.welcome.pages.Length > 0 ? Data.welcome : null;

        public static string Credits => Data.credits == null || Data.credits.lines == null ? "" : string.Join("\n", Data.credits.lines);

        public static int ItemCount => Data.items == null || Data.items.list == null ? 0 : Data.items.list.Length;
        public static Item ItemAt(int index) => index >= 0 && index < ItemCount ? Data.items.list[index] : Unknown;
    }
}
