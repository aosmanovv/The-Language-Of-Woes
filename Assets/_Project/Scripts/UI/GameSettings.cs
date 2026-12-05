using System.Collections.Generic;
using UnityEngine;

namespace TLOW
{
    /// <summary>What survives between scenes: chosen day, tutorial flags, volume.</summary>
    public static class GameSettings
    {
        /// <summary>Day to start the next shift with, 0 = take Start Day from the Inspector.</summary>
        public static int PickedDay;
        public static readonly HashSet<string> Explained = new HashSet<string>();
        public static bool TutorialSkipped;

        const string VolumeKey = "tlow_volume";

        public static float Volume
        {
            get => PlayerPrefs.GetFloat(VolumeKey, 1f);
            set { PlayerPrefs.SetFloat(VolumeKey, Mathf.Clamp01(value)); Apply(); }
        }

        public static void Apply() => AudioListener.volume = Volume;

        public static string VolumeLabel => "Volume: " + Mathf.RoundToInt(Volume * 100f) + "%";

        /// <summary>100 - 75 - 50 - 25 - 0 - 100.</summary>
        public static void CycleVolume()
        {
            float next = Mathf.Round(Volume * 4f) / 4f - 0.25f;
            Volume = next < -0.01f ? 1f : next;
        }

        public static void NewGame(int day)
        {
            PickedDay = day;
            Explained.Clear();
            TutorialSkipped = false;
        }
    }

    /// <summary>One looping tune that keeps playing across scenes.</summary>
    public static class Music
    {
        static AudioSource source;

        public static void Ensure()
        {
            GameSettings.Apply();
            if (source != null) return;
            var clip = Resources.Load<AudioClip>("Audio/music_loop");
            if (clip == null) return;
            var go = new GameObject("Music");
            Object.DontDestroyOnLoad(go);
            source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.volume = 0.35f;
            source.Play();
        }
    }
}
