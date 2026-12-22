using UnityEngine;

namespace Brawler
{
    /// <summary>Texts and body colours of one character.</summary>
    public sealed class CharacterDefinition
    {
        public readonly CharacterId Id;
        public readonly string Name, Tagline, VictoryQuip;
        /// <summary>Body colour, also used for HUD plates.</summary>
        public readonly Color Skin;
        /// <summary>Mittens and boots.</summary>
        public readonly Color Accent;

        public CharacterDefinition(CharacterId id, string name, int skin, int accent, string tagline, string victoryQuip)
        {
            Id = id;
            Name = name;
            Skin = ToyMaterials.Rgb(skin);
            Accent = ToyMaterials.Rgb(accent);
            Tagline = tagline;
            VictoryQuip = victoryQuip;
        }
    }

    /// <summary>The ten characters. Their models come from Tools/Blender/characters.py, which uses the same body colours.</summary>
    public static class CharacterTable
    {
        // Indexed by CharacterId.
        static readonly CharacterDefinition[] Definitions =
        {
            new CharacterDefinition(CharacterId.ElLuchador, "El Luchador", 0xE5383B, 0xFFCB2E, "Never unmasked. Rarely upright.", "The cape did most of the work!"),
            new CharacterDefinition(CharacterId.ChefSlam, "Chef Slam", 0xFFE0BC, 0xE5383B, "Serves knuckle sandwiches, extra crust.", "Compliments to the chef!"),
            new CharacterDefinition(CharacterId.GrannyKnuckles, "Granny Knuckles", 0xFF8FC4, 0xFFF1E0, "Bakes cookies. Breaks noses.", "Now eat your vegetables, dear."),
            new CharacterDefinition(CharacterId.CaptainQuack, "Captain Quack", 0xFFD02E, 0xFF7A1F, "All paws on deck. Wait, feet.", "Quack means victory!"),
            new CharacterDefinition(CharacterId.SirBonk, "Sir Bonk", 0x2F7BFF, 0xD5DEEA, "Noble heart. Borrowed bucket.", "The bucket hath spoken!"),
            new CharacterDefinition(CharacterId.DiscoDan, "Disco Dan", 0x8A3FFC, 0xFFF6E6, "Hits the floor. Often face first.", "Stayin' upright, baby!"),
            new CharacterDefinition(CharacterId.ProfessorPow, "Professor Pow", 0x1FC7B2, 0xFF7A1F, "Has a PhD in punching.", "Hypothesis confirmed: pow!"),
            new CharacterDefinition(CharacterId.BigfootBob, "Bigfoot Bob", 0x8B5530, 0xE2A869, "Blurry in every photo.", "Bob win. Bob want snack."),
            new CharacterDefinition(CharacterId.NinjaNoodle, "Ninja Noodle", 0x45C463, 0xFFF1D6, "Silent, deadly, al dente.", "You got served. With broth."),
            new CharacterDefinition(CharacterId.RoboRuckus, "Robo Ruckus", 0xFF7A1F, 0x4A536B, "Batteries included. Manners not.", "Beep boop. Get wrecked.")
        };

        public static int Count => Definitions.Length;

        public static CharacterDefinition Get(CharacterId id) => Definitions[(int)id];
    }
}
