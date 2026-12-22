namespace Brawler
{
    /// <summary>What the fighter's body is doing. Part 2+ systems read this; only ActiveRagdollController writes it.</summary>
    public enum RagdollState
    {
        Standing,
        Moving,
        Airborne,
        Staggered,
        KnockedDown,
        GettingUp
    }

    /// <summary>One entry per MuscleProfileSO asset.</summary>
    public enum MuscleProfileKind
    {
        Standing,
        Moving,
        AttackReady,
        Staggered,
        KnockdownKO,
        GettingUp
    }
}
