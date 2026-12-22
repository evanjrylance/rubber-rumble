using UnityEngine;

namespace Brawler
{
    /// <summary>Steers a fighter with a BotBrain. Sends one command per physics step, exactly like a player.</summary>
    [DefaultExecutionOrder(-50)] // sends the command before the fighter's own physics step
    [DisallowMultipleComponent]
    public class BotInputDriver : MonoBehaviour, IFighterInputSource
    {
        FighterCombat fighter;
        BotDifficultySO difficulty;

        public BotBrain Brain { get; private set; }
        public bool InputEnabled { get; set; } = true;
        public BotPersonalitySO Personality { get; private set; }
        /// <summary>Null = follow the global difficulty.</summary>
        public BotDifficultySO DifficultyOverride { get => difficulty; set => difficulty = value; }
        public BotDifficultySO Difficulty => difficulty != null ? difficulty : BotDifficultySO.Current;

        public FighterCombat Fighter
        {
            get => fighter;
            set
            {
                if (fighter == value) return;
                Brain?.Dispose();
                fighter = value;
                Brain = value != null ? new BotBrain(this, Seed) : null;
            }
        }

        int Seed { get; set; }

        /// <summary>Adds a bot to a finished fighter.</summary>
        public static BotInputDriver Create(FighterCombat fighter, BotPersonalitySO personality, int seed)
        {
            if (!fighter.TryGetComponent(out BotInputDriver driver)) driver = fighter.gameObject.AddComponent<BotInputDriver>();
            driver.Personality = personality;
            driver.Seed = seed;
            driver.Fighter = fighter;
            return driver;
        }

        void OnEnable() => Brain?.Listen(true);

        void OnDisable()
        {
            Brain?.Listen(false);
            if (fighter != null) fighter.SetCommand(default);
        }

        void OnDestroy() => Brain?.Dispose();

        void FixedUpdate()
        {
            if (fighter == null || !fighter.isActiveAndEnabled) return;
            if (!InputEnabled)
            {
                Brain.Forget();
                fighter.SetCommand(default);
                return;
            }
            fighter.SetCommand(Brain.Step(Time.fixedDeltaTime));
        }
    }
}
