using UnityEngine;

namespace Brawler
{
    /// <summary>One step of combat intent. Players, tests and (Part 3+) AI all fight through this.</summary>
    public struct CombatCommand
    {
        /// <summary>World-space direction on the XZ plane, magnitude 0..1.</summary>
        public Vector3 Move;
        public bool Sprint, Jump;

        // Pressed: true for one step. FighterCombat remembers them briefly, so no press gets lost.
        public bool Jab, Cross, Overhand, FrontKick, Roundhouse, Headbutt, Dodge, Taunt;

        public bool AnyStrike => Jab || Cross || Overhand || FrontKick || Roundhouse || Headbutt;

        // Held: true for as long as the button is down.
        public bool Block, GrabLeft, GrabRight, Lift;
    }
}
