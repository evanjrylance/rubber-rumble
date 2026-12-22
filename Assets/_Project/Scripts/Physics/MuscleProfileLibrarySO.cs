using System;
using UnityEngine;

namespace Brawler
{
    /// <summary>The set of six muscle profiles one fighter uses. Swap the library to give a fighter a different feel.</summary>
    [CreateAssetMenu(menuName = "Brawler/Fighter Muscle Library", fileName = "FighterMuscleLibrary")]
    public class MuscleProfileLibrarySO : ScriptableObject
    {
        [SerializeField] MuscleProfileSO standing;
        [SerializeField] MuscleProfileSO moving;
        [SerializeField] MuscleProfileSO attackReady;
        [SerializeField] MuscleProfileSO staggered;
        [SerializeField] MuscleProfileSO knockdownKO;
        [SerializeField] MuscleProfileSO gettingUp;

        // Built-in stand-ins for empty slots. Never saved.
        [NonSerialized] MuscleProfileSO[] fallbacks;

        /// <summary>True when the slot has a real profile assigned.</summary>
        public bool Has(MuscleProfileKind kind) => Slot(kind) != null;

        /// <summary>Never null: an empty slot returns the built-in defaults.</summary>
        public MuscleProfileSO Get(MuscleProfileKind kind)
        {
            MuscleProfileSO profile = Slot(kind);
            if (profile != null) return profile;

            if (fallbacks == null) fallbacks = new MuscleProfileSO[6];
            int i = (int)kind;
            if (fallbacks[i] == null) fallbacks[i] = MuscleProfileSO.CreateDefault(kind);
            return fallbacks[i];
        }

        /// <summary>Stores the profile in the slot named by its Kind.</summary>
        public void Set(MuscleProfileSO profile)
        {
            if (profile == null) return;
            switch (profile.Kind)
            {
                case MuscleProfileKind.Standing: standing = profile; break;
                case MuscleProfileKind.Moving: moving = profile; break;
                case MuscleProfileKind.AttackReady: attackReady = profile; break;
                case MuscleProfileKind.Staggered: staggered = profile; break;
                case MuscleProfileKind.KnockdownKO: knockdownKO = profile; break;
                case MuscleProfileKind.GettingUp: gettingUp = profile; break;
            }
        }

        /// <summary>In-memory library with all six tuned profiles.</summary>
        public static MuscleProfileLibrarySO CreateDefault()
        {
            var library = CreateInstance<MuscleProfileLibrarySO>();
            library.name = "FighterMuscleLibrary";
            for (int i = 0; i < 6; i++) library.Set(MuscleProfileSO.CreateDefault((MuscleProfileKind)i));
            return library;
        }

        MuscleProfileSO Slot(MuscleProfileKind kind)
        {
            switch (kind)
            {
                case MuscleProfileKind.Standing: return standing;
                case MuscleProfileKind.Moving: return moving;
                case MuscleProfileKind.AttackReady: return attackReady;
                case MuscleProfileKind.Staggered: return staggered;
                case MuscleProfileKind.KnockdownKO: return knockdownKO;
                default: return gettingUp;
            }
        }
    }
}
