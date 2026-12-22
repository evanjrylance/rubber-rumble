using UnityEngine;

namespace Brawler
{
    /// <summary>How a fighter left the arena.</summary>
    public enum ExitCause { Slip, Strike, Throw, Item, Hazard }

    /// <summary>Writes the sentences of the kill feed. {0} = attacker, {1} = victim, {2} = item or hazard.</summary>
    public static class KillFeedText
    {
        static readonly string[] Throws =
        {
            "{0} launched {1}!", "{0} took out the trash: {1}!", "{0} taught {1} to fly!", "{0} mailed {1} to another postcode!", "{0} yeeted {1}!"
        };
        static readonly string[] Strikes =
        {
            "{0} punted {1} into orbit!", "{0} bonked {1} off the map!", "{0} showed {1} the exit!", "{0} flattened {1}!", "{0} swatted {1} away!"
        };
        static readonly string[] Kicks =
        {
            "{0} booted {1} out!", "{0} gave {1} the boot!", "{0} drop-kicked {1} into next week!"
        };
        static readonly string[] Items =
        {
            "{0} sent {1} flying with a {2}!", "{0} introduced {1} to a {2}!", "{0} settled it with a {2}. Sorry, {1}!"
        };
        static readonly string[] Hazards =
        {
            "{1} lost an argument with {2}!", "{2} got {1}!", "{1} was no match for {2}!"
        };
        static readonly string[] HazardsWithHelp =
        {
            "{0} fed {1} to {2}!", "{0} and {2} teamed up on {1}!"
        };
        static readonly string[] OwnGoals =
        {
            "{1} forgot about the floor!", "{1} went for a walk. A long one!", "{1} defeated {1}!", "{1} left without saying goodbye!", "{1} tested gravity. It works!"
        };

        public static string Write(ExitCause cause, string attacker, string victim, string thing, bool kick, System.Random random)
        {
            string[] lines = cause == ExitCause.Hazard ? (attacker != null ? HazardsWithHelp : Hazards)
                : attacker == null ? OwnGoals
                : cause == ExitCause.Throw ? Throws
                : cause == ExitCause.Item ? Items
                : kick ? Kicks : Strikes;
            string sentence = string.Format(lines[random.Next(lines.Length)], attacker, victim, thing);
            return char.ToUpperInvariant(sentence[0]) + sentence.Substring(1);
        }

        /// <summary>Spoken name of an arena cue that can throw people out, or null.</summary>
        public static string HazardOf(string cue)
        {
            switch (cue)
            {
                case "wind": return "the wind";
                case "glass_break": return "a glass roof";
                case "rail_break": return "a wobbly railing";
                case "rope_break": return "a worn-out rope";
                case "shockwave": return "the shockwave";
                case "beam_hit": return "a swinging beam";
                case "plank_fall": return "a loose plank";
                case "slip": return "a slippery puddle";
                default: return null;
            }
        }

        /// <summary>"SteelPipe" becomes "steel pipe".</summary>
        public static string NameOf(ItemId item)
        {
            string name = item.ToString();
            var text = new System.Text.StringBuilder(name.Length + 2);
            for (int i = 0; i < name.Length; i++)
            {
                if (i > 0 && char.IsUpper(name[i])) text.Append(' ');
                text.Append(char.ToLowerInvariant(name[i]));
            }
            return text.ToString();
        }
    }
}
