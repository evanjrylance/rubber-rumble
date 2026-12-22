using System;
using UnityEngine;

namespace Brawler
{
    /// <summary>The set of moves a fighter knows: one strike per kind.</summary>
    [CreateAssetMenu(menuName = "Brawler/Strike Library", fileName = "StrikeLibrary")]
    public class StrikeLibrarySO : ScriptableObject
    {
        static readonly int KindCount = Enum.GetValues(typeof(StrikeKind)).Length;

        [Tooltip("In StrikeKind order. An empty slot means the fighter cannot do this strike.")]
        [SerializeField] StrikeDataSO[] strikes = new StrikeDataSO[KindCount];

        public bool Has(StrikeKind kind) => Get(kind) != null;

        /// <summary>Null when the slot is empty.</summary>
        public StrikeDataSO Get(StrikeKind kind) => (int)kind < strikes.Length ? strikes[(int)kind] : null;

        public void Set(StrikeDataSO strike)
        {
            if (strikes.Length < KindCount) Array.Resize(ref strikes, KindCount);
            strikes[(int)strike.Kind] = strike;
        }

        public static StrikeLibrarySO CreateDefault()
        {
            var library = CreateInstance<StrikeLibrarySO>();
            library.name = "DefaultStrikes";
            for (int i = 0; i < KindCount; i++) library.Set(StrikeDataSO.CreateDefault((StrikeKind)i));
            return library;
        }
    }
}
