namespace Brawler
{
    /// <summary>What the fighter's body is doing. Part 2+ systems read this; only ActiveRagdollController writes it.</summary>
    public enum RagdollState
    {
        Standing,
        Moving,
        Airborne,
        Staggered,
        /// <summary>Limp on the floor, whatever the cause: a knockout or simply falling over.</summary>
        KO,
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
