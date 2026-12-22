using System;
using UnityEngine;

namespace Brawler
{
    /// <summary>How good a bot is, whatever its character. One global level, switchable during a match.</summary>
    [CreateAssetMenu(menuName = "Brawler/Bot Difficulty", fileName = "BotDifficulty")]
    public class BotDifficultySO : ScriptableObject
    {
        const string PrefsKey = "Brawler.BotDifficulty";

        [Tooltip("Seconds until it reacts to an attack.")]
        [Range(0.05f, 1f)] public float ReactionSeconds = 0.24f;
        [Tooltip("1 = always strikes from the right distance and throws the right way.")]
        [Range(0f, 1f)] public float Accuracy = 0.75f;
        [Tooltip("Chance to block a strike it has seen coming.")]
        [Range(0f, 1f)] public float BlockChance = 0.35f;
        [Range(0f, 1f)] public float DodgeChance = 0.2f;
        [Tooltip("Most strikes in a row.")]
        [Range(1, 6)] public int ComboLength = 3;
        [Tooltip("Pause between two attacks (s).")]
        [Range(0.1f, 3f)] public float AttackPause = 0.85f;
        [Tooltip("Interest in weapons and skill with them.")]
        [Range(0f, 1.5f)] public float ItemUse = 1f;
        [Tooltip("Button presses per second while knocked out or held.")]
        [Range(0f, 10f)] public float MashRate = 5f;
        [Tooltip("How well it uses edges for throws and kicks.")]
        [Range(0f, 1f)] public float EdgeSense = 0.75f;

        static readonly BotDifficultySO[] Levels = new BotDifficultySO[3];
        static BotDifficulty? global;

        /// <summary>A new level was chosen.</summary>
        public static event Action GlobalChanged;

        /// <summary>The chosen level, remembered between sessions.</summary>
        public static BotDifficulty Global
        {
            get
            {
                if (!global.HasValue) global = (BotDifficulty)Mathf.Clamp(PlayerPrefs.GetInt(PrefsKey, (int)BotDifficulty.Mid), 0, 2);
                return global.Value;
            }
        }

        public static BotDifficultySO Current => Get(Global);

        /// <summary>Works at any time. Bots read the new numbers in their next step.</summary>
        public static void SetGlobal(BotDifficulty level)
        {
            if (Global == level) return;
            global = level;
            PlayerPrefs.SetInt(PrefsKey, (int)level);
            PlayerPrefs.Save();
            GlobalChanged?.Invoke();
        }

        /// <summary>Shared instance, do not change it.</summary>
        public static BotDifficultySO Get(BotDifficulty level)
        {
            int i = (int)level;
            if (Levels[i] == null) Levels[i] = CreateDefault(level);
            return Levels[i];
        }

        public static BotDifficultySO CreateDefault(BotDifficulty level)
        {
            var d = CreateInstance<BotDifficultySO>();
            d.name = level + "Bots";
            switch (level)
            {
                case BotDifficulty.Easy:
                    d.ReactionSeconds = 0.45f;
                    d.Accuracy = 0.45f;
                    d.BlockChance = 0.12f;
                    d.DodgeChance = 0.06f;
                    d.ComboLength = 2;
                    d.AttackPause = 1.5f;
                    d.ItemUse = 0.6f;
                    d.MashRate = 2f;
                    d.EdgeSense = 0.35f;
                    break;
                case BotDifficulty.Hard:
                    d.ReactionSeconds = 0.12f;
                    d.Accuracy = 0.95f;
                    d.BlockChance = 0.6f;
                    d.DodgeChance = 0.35f;
                    d.ComboLength = 5;
                    d.AttackPause = 0.35f;
                    d.ItemUse = 1.3f;
                    d.MashRate = 9f;
                    d.EdgeSense = 1f;
                    break;
            }
            return d;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear()
        {
            global = null;
            GlobalChanged = null;
            Array.Clear(Levels, 0, Levels.Length);
        }
    }
}
