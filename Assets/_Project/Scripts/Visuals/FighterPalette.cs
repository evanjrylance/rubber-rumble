using UnityEngine;

namespace Brawler
{
    /// <summary>The six fighter colours. Saturated, so they stand out against the warm grey arena.</summary>
    public static class FighterPalette
    {
        public static readonly Color Tangerine = Rgb(0xFB5607);
        public static readonly Color MintTeal = Rgb(0x2EC4B6);
        public static readonly Color CoralRed = Rgb(0xF25C54);
        public static readonly Color MarigoldYellow = Rgb(0xFFBE0B);
        public static readonly Color PlumPurple = Rgb(0x8338EC);
        public static readonly Color CobaltBlue = Rgb(0x3A86FF);

        /// <summary>Mittens, boots and comb, the same on every fighter.</summary>
        public static readonly Color Cream = Rgb(0xFFE3B8);
        public static readonly Color EyeWhite = Rgb(0xFFFBF2);
        public static readonly Color EyeDark = Rgb(0x1B1622);

        public static readonly Color[] All = { CoralRed, CobaltBlue, MarigoldYellow, MintTeal, PlumPurple, Tangerine };
        public static readonly string[] Names = { "Coral Red", "Cobalt Blue", "Marigold Yellow", "Mint Teal", "Plum Purple", "Tangerine" };

        static Color Rgb(int hex) =>
            new Color(((hex >> 16) & 255) / 255f, ((hex >> 8) & 255) / 255f, (hex & 255) / 255f);
    }
}
