namespace Brawler
{
    /// <summary>Whoever steers a fighter: a player or a bot. Match rules only switch it on and off.</summary>
    public interface IFighterInputSource
    {
        FighterCombat Fighter { get; set; }
        /// <summary>False during countdowns and after the match: the fighter gets an empty command.</summary>
        bool InputEnabled { get; set; }
    }
}
