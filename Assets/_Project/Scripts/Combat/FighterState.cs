namespace Brawler
{
    /// <summary>Read-only snapshot for HUDs, AI and match rules.</summary>
    public struct FighterState
    {
        public float Health, MaxHealth, Stamina, MaxStamina, Grip, MaxGrip;
        /// <summary>Smash-style meter: all damage since the last respawn. Drives knockback.</summary>
        public float DamageTaken;
        public RagdollState Body;
        /// <summary>Seconds until wake-up, 0 when not knocked out.</summary>
        public float KOTimeLeft;
        /// <summary>Seconds of reduced damage left after a wake-up.</summary>
        public float ProtectionLeft;
        public bool Blocking, Dodging, Attacking, Grabbing, Clinching, Lifting;
        public float LastDamageTaken, LastHitSpeed;
    }
}
