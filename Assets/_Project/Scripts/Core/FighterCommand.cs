using UnityEngine;

namespace Brawler
{
    /// <summary>One frame of intent. Players, tests and (Part 3+) AI all drive a fighter through this.</summary>
    public struct FighterCommand
    {
        /// <summary>World-space direction on the XZ plane, magnitude 0..1.</summary>
        public Vector3 Move;
        public bool Sprint;
        /// <summary>True for the single physics step in which a jump is requested.</summary>
        public bool Jump;
    }
}
