using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace TLOW
{
    /// <summary>Word lists from words.json (packs are the 3-word phrases of difficulty 2).</summary>
    [Serializable]
    public class WordDatabase
    {
        public string[] junk;
        public string[] targets;
        public string[] verdictCursed;
        public string[] verdictClean;
        [NonSerialized] public List<string[]> packsCursed; // story order
        [NonSerialized] public List<string[]> packsClean;

        public static WordDatabase FromJson(string json)
        {
            var db = JsonUtility.FromJson<WordDatabase>(json);
            if (db == null) db = new WordDatabase();
            db.junk ??= new string[0];
            db.targets ??= new string[0];
            db.verdictCursed ??= new string[0];
            db.verdictClean ??= new string[0];
            // JsonUtility cannot read arrays inside arrays
            db.packsCursed = ReadPacks(json, "packsCursed");
            db.packsClean = ReadPacks(json, "packsClean");
            return db;
        }

        static List<string[]> ReadPacks(string json, string key)
        {
            var packs = new List<string[]>();
            var block = Regex.Match(json, "\"" + key + "\"\\s*:\\s*\\[((?:\\s*\\[[^\\[\\]]*\\]\\s*,?)*)\\s*\\]");
            foreach (Match pack in Regex.Matches(block.Groups[1].Value, "\\[([^\\[\\]]*)\\]"))
            {
                var words = new List<string>();
                foreach (Match word in Regex.Matches(pack.Groups[1].Value, "\"([^\"]+)\""))
                    words.Add(word.Groups[1].Value);
                if (words.Count == 3) packs.Add(words.ToArray());
            }
            return packs;
        }
    }

    /// <summary>One item: the cursed text and 3 words to find (difficulty 1) or to mark (difficulty 2).</summary>
    public class CipherPuzzle
    {
        public readonly List<string> words = new List<string>();
        public readonly string[] targets = new string[3];
        public readonly int[] targetIndices = new int[3];
        public readonly HashSet<char> hintLetters = new HashSet<char>();
        public string verdictWord;
        public bool isCursed;
        public int paragraphBreak;
        public int level = 1;
        public char greenDigit, redDigit; // difficulty 2

        /// <summary>
        /// Difficulty 2: exactly the 3 words of the pack contain the green digit and no red digit.
        /// They appear in the text in phrase order.
        /// </summary>
        public static CipherPuzzle GenerateMarked(WordDatabase db, System.Random rng, string[] pack, bool cursed, int junkCount)
        {
            var p = new CipherPuzzle { level = 2, isCursed = cursed };
            int g = rng.Next(10);
            int r = (g + 1 + rng.Next(9)) % 10;
            p.greenDigit = (char)('0' + g);
            p.redDigit = (char)('0' + r);
            p.verdictWord = string.Join(" ", pack);

            var others = new List<char>();
            for (char d = '0'; d <= '9'; d++) if (d != p.greenDigit && d != p.redDigit) others.Add(d);
            Func<char> other = () => others[rng.Next(others.Count)];
            Func<string, char, string> put = (word, digit) => word.Insert(rng.Next(word.Length + 1), digit.ToString());

            var junk = new List<string>(db.junk);
            Shuffle(junk, rng);
            var pool = new List<string>();
            for (int i = 0; i < Math.Min(junkCount, junk.Count); i++)
            {
                string w = junk[i];
                switch (i % 4)
                {
                    case 0: w = put(put(w, p.greenDigit), p.redDigit); break; // trap: both digits
                    case 1: w = put(w, p.redDigit); break;
                    case 2: w = put(w, other()); break;
                }                                                              // case 3: no digits
                pool.Add(w);
            }
            Shuffle(pool, rng);

            var marked = new string[3];
            for (int k = 0; k < 3; k++)
            {
                p.targets[k] = pack[k];
                marked[k] = put(pack[k], p.greenDigit);
                if (rng.Next(2) == 0) marked[k] = put(marked[k], other());
            }

            var spots = new List<int>();
            for (int i = 0; i < pool.Count + 3; i++) spots.Add(i);
            Shuffle(spots, rng);
            spots = spots.GetRange(0, 3);
            spots.Sort();
            for (int k = 0; k < 3; k++)
            {
                pool.Insert(spots[k], marked[k]);
                p.targetIndices[k] = spots[k];
            }
            p.words.AddRange(pool);
            p.paragraphBreak = Math.Max(4, p.words.Count / 2 + rng.Next(-3, 4));
            return p;
        }

        public static CipherPuzzle Generate(WordDatabase db, System.Random rng, int junkCount, int decoysPerTarget, ICollection<char> knownLetters = null)
        {
            var p = new CipherPuzzle();

            var real = new HashSet<string>();
            AddAll(real, db.targets);
            AddAll(real, db.verdictCursed);

            // verdict word first, then 3 targets that together contain all of its letters
            p.isCursed = rng.Next(2) == 0;
            if (!PickCoveringTargets(db, rng, p, p.isCursed) && !PickCoveringTargets(db, rng, p, !p.isCursed))
            {
                // fallback (should not happen with the current word lists)
                var targetPool = new List<string>(db.targets);
                Shuffle(targetPool, rng);
                for (int k = 0; k < 3; k++) p.targets[k] = targetPool[k];
                var list0 = p.isCursed ? db.verdictCursed : db.verdictClean;
                p.verdictWord = list0.Length > 0 ? list0[rng.Next(list0.Length)] : "?";
            }

            var pool = new List<string>();
            var junk = new List<string>(db.junk);
            Shuffle(junk, rng);
            for (int i = 0; i < Math.Min(junkCount, junk.Count); i++) pool.Add(junk[i]);

            var taken = new HashSet<string>(pool);
            foreach (var t in p.targets) taken.Add(t);

            // hints: two letters of every target are written in the notebook for free
            foreach (var t in p.targets)
            {
                var letters = new List<char>(new HashSet<char>(t));
                Shuffle(letters, rng);
                for (int i = 0; i < Math.Min(2, letters.Count); i++) p.hintLetters.Add(letters[i]);
            }

            // decoys: a target with one symbol replaced. The replaced symbol must already be readable
            // when the player looks for that target (known before, a free hint, or from an earlier target),
            // otherwise telling the decoy from the real word is pure luck.
            var known = new HashSet<char>(p.hintLetters);
            if (knownLetters != null) foreach (var c in knownLetters) known.Add(c);
            for (int k = 0; k < 3; k++)
            {
                string t = p.targets[k];
                int made = 0, guard = 0;
                while (made < decoysPerTarget && guard++ < 80)
                {
                    string d = MakeReadableDecoy(t, known, rng);
                    if (d == null) break;
                    if (real.Contains(d) || taken.Contains(d)) continue;
                    pool.Add(d);
                    taken.Add(d);
                    made++;
                }
                foreach (var c in t) known.Add(c); // a found target teaches its letters
            }

            foreach (var t in p.targets) pool.Add(t);
            Shuffle(pool, rng);
            p.words.AddRange(pool);
            for (int k = 0; k < 3; k++) p.targetIndices[k] = p.words.IndexOf(p.targets[k]);

            p.paragraphBreak = Math.Max(4, p.words.Count / 2 + rng.Next(-3, 4));


            return p;
        }

        static int Mask(string w)
        {
            int m = 0;
            foreach (char c in w) if (c >= 'A' && c <= 'Z') m |= 1 << (c - 'A');
            return m;
        }

        /// <summary>Chooses a verdict word and 3 targets whose letters cover it. False if none fits.</summary>
        static bool PickCoveringTargets(WordDatabase db, System.Random rng, CipherPuzzle p, bool cursed)
        {
            var verdicts = new List<string>(cursed ? db.verdictCursed : db.verdictClean);
            Shuffle(verdicts, rng);
            var t = db.targets;
            var masks = new int[t.Length];
            for (int i = 0; i < t.Length; i++) masks[i] = Mask(t[i]);

            foreach (var v in verdicts)
            {
                int need = Mask(v);
                var options = new List<(int, int, int)>();
                for (int a = 0; a < t.Length; a++)
                    for (int b = a + 1; b < t.Length; b++)
                    {
                        int ab = masks[a] | masks[b];
                        for (int c = b + 1; c < t.Length; c++)
                            if (((ab | masks[c]) & need) == need) options.Add((a, b, c));
                    }
                if (options.Count == 0) continue;
                var (i0, i1, i2) = options[rng.Next(options.Count)];
                var picked = new List<string> { t[i0], t[i1], t[i2] };
                Shuffle(picked, rng);
                for (int k = 0; k < 3; k++) p.targets[k] = picked[k];
                p.verdictWord = v;
                p.isCursed = cursed;
                return true;
            }
            return false;
        }

        /// <summary>Replaces one symbol so that the difference is visible with the known letters.</summary>
        static string MakeReadableDecoy(string t, HashSet<char> known, System.Random rng)
        {
            var a = t.ToCharArray();
            var knownPos = new List<int>();
            for (int i = 0; i < a.Length; i++) if (known.Contains(a[i])) knownPos.Add(i);

            if (knownPos.Count > 0)
            {
                // the original symbol at that spot is known: any other symbol there gives the decoy away
                int pos = knownPos[rng.Next(knownPos.Count)];
                char c;
                do { c = (char)('A' + rng.Next(26)); } while (c == a[pos]);
                a[pos] = c;
                return new string(a);
            }

            // otherwise put a known symbol where the target has a different one
            var knownList = new List<char>(known);
            if (knownList.Count == 0) return null;
            int p2 = rng.Next(a.Length);
            var options = knownList.FindAll(c => c != a[p2]);
            if (options.Count == 0) return null;
            a[p2] = options[rng.Next(options.Count)];
            return new string(a);
        }

        static string MakeDecoy(string t, System.Random rng)
        {
            var a = t.ToCharArray();
            int pos = rng.Next(a.Length);
            char c;
            do { c = (char)('A' + rng.Next(26)); } while (c == a[pos]);
            a[pos] = c;
            return new string(a);
        }

        static void AddAll(HashSet<string> set, string[] arr)
        {
            if (arr == null) return;
            foreach (var s in arr) set.Add(s);
        }

        public static void Shuffle<T>(IList<T> list, System.Random rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }
}
