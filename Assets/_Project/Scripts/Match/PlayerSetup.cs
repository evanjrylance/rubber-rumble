namespace Brawler
{
    /// <summary>Gives the human their fighter. The only file of the match that knows the Input System layer.</summary>
    public static class PlayerSetup
    {
        public static IFighterInputSource Attach(FighterCombat fighter) => PlayerInputDriver.Create(fighter);
    }
}
