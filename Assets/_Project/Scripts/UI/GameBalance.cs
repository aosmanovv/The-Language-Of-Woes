using UnityEngine;

namespace TLOW
{
    /// <summary>All numbers of the week in one place: Assets/_Project/Resources/GameBalance.</summary>
    [CreateAssetMenu(menuName = "TLOW/Game Balance", fileName = "GameBalance")]
    public class GameBalance : ScriptableObject
    {
        public DayPlan[] days =
        {
            new DayPlan(1, 0),
            new DayPlan(2, 0),
            new DayPlan(1, 1),
            new DayPlan(2, 1),
            new DayPlan(3, 0, 240),
            new DayPlan(2, 2, 300),
            new DayPlan(3, 2, 360),
        };
        [Tooltip("Timer in seconds for days that have 0")] public int daySeconds = 180;
        [Tooltip("Share of letters already written in the answer")] [Range(0f, 0.8f)] public float givenShare = 0.4f;
        public int junkWordsInText = 10;
        public int decoysForEachTarget = 1;
    }
}
