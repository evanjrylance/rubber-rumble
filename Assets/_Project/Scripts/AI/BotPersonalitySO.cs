using UnityEngine;

namespace Brawler
{
    public enum BotPersonality { Brawler, Grappler, Wildcard, Opportunist, Heavyweight }

    /// <summary>What a bot likes to do. 1 = average. Difficulty decides how well it does it.</summary>
    [CreateAssetMenu(menuName = "Brawler/Bot Personality", fileName = "BotPersonality")]
    public class BotPersonalitySO : ScriptableObject
    {
        public BotPersonality Kind;

        [Header("Taste (1 = average)")]
        [Min(0f)] public float Punches = 1f;
        [Min(0f)] public float Overhands = 1f, Kicks = 1f, Grabs = 1f, Items = 1f, Blocks = 1f, Dodges = 1f, Spacing = 1f;
        [Tooltip("Part of its kicks that become dropkicks.")]
        [Range(0f, 1f)] public float DropkickShare = 0.2f;

        [Header("Character")]
        [Tooltip("Higher = shorter pauses and more approaching.")]
        [Range(0.3f, 2f)] public float Aggression = 1f;
        [Tooltip("Interest in knocked out and edge-near victims, wherever they are.")]
        [Range(0f, 2f)] public float Opportunism = 1f;
        [Tooltip("How long and how strongly it remembers who hit it.")]
        [Range(0f, 2f)] public float Grudge = 1f;
        [Tooltip("Chance to celebrate after a knockout or an elimination.")]
        [Range(0f, 1f)] public float TauntChance = 0.4f;
        [Tooltip("Random swings in its judgement. High = silly ideas.")]
        [Range(0f, 1f)] public float Chaos = 0.2f;

        static readonly BotPersonalitySO[] Defaults = new BotPersonalitySO[5];

        /// <summary>Shared instance, do not change it.</summary>
        public static BotPersonalitySO Get(BotPersonality kind)
        {
            int i = (int)kind;
            if (Defaults[i] == null) Defaults[i] = CreateDefault(kind);
            return Defaults[i];
        }

        public static BotPersonalitySO CreateDefault(BotPersonality kind)
        {
            var p = CreateInstance<BotPersonalitySO>();
            p.name = kind.ToString();
            p.Kind = kind;
            switch (kind)
            {
                case BotPersonality.Brawler:
                    p.Punches = 1.5f;
                    p.Aggression = 1.3f;
                    p.Grudge = 1.4f;
                    p.Blocks = 0.7f;
                    p.Spacing = 0.7f;
                    break;
                case BotPersonality.Grappler:
                    p.Grabs = 1.7f;
                    p.Punches = 0.8f;
                    p.Kicks = 0.7f;
                    p.Items = 0.6f;
                    break;
                case BotPersonality.Wildcard:
                    p.Kicks = 1.5f;
                    p.DropkickShare = 0.55f;
                    p.Items = 1.3f;
                    p.Dodges = 1.4f;
                    p.Chaos = 0.6f;
                    p.TauntChance = 0.75f;
                    break;
                case BotPersonality.Opportunist:
                    p.Items = 1.6f;
                    p.Opportunism = 1.7f;
                    p.Spacing = 1.4f;
                    p.Aggression = 0.85f;
                    p.Grudge = 0.4f;
                    break;
                case BotPersonality.Heavyweight:
                    p.Overhands = 1.9f;
                    p.Grabs = 1.2f;
                    p.Punches = 0.8f;
                    p.Dodges = 0.4f;
                    p.Blocks = 1.4f;
                    p.Aggression = 0.9f;
                    p.TauntChance = 0.55f;
                    break;
            }
            return p;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() => System.Array.Clear(Defaults, 0, Defaults.Length);
    }
}
