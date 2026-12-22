using UnityEngine;

namespace Brawler
{
    /// <summary>The only object saved in an arena scene. Builds the arena, camera, effects, HUD and match when play starts.</summary>
    [DefaultExecutionOrder(-1000)]
    [DisallowMultipleComponent]
    public class ArenaBootstrap : MonoBehaviour
    {
        [SerializeField] ArenaId arena;
        [Tooltip("Off = just the arena, for looking around and for tests.")]
        [SerializeField] bool runMatch = true;

        public ArenaId Arena { get => arena; set => arena = value; }
        public bool RunMatch { get => runMatch; set => runMatch = value; }

        void Start()
        {
            MatchSetup setup = MatchSetup.Current;
            setup.Arena = arena; // pressing Play inside an arena scene works without the menu
            ArenaBuilder.Build(arena);
            AudioManager.Ensure();
            VFXPoolManager.Create();
            DynamicArenaCamera.Create();
            if (!runMatch) return;
            var match = new GameObject("Match").AddComponent<MatchManager>();
            MatchHUD.Create(); // subscribes before the first countdown
            match.Begin(setup);
        }
    }
}
