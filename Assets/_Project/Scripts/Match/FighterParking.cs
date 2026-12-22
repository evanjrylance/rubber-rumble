using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// Puts eliminated fighters away and takes them out again. The object stays active, because switching joints off
    /// and on would make Unity measure their rest pose anew. Everything that acts is off and the body is frozen.
    /// </summary>
    public static class FighterParking
    {
        static readonly Vector3 Lot = new Vector3(0f, -400f, 0f);

        public static void Park(FighterCombat fighter, int slot)
        {
            FighterSpawner.Teleport(fighter, Lot + Vector3.right * (4f * slot), Vector3.forward); // everybody lets go
            fighter.enabled = false;
            fighter.Controller.enabled = false;
            Freeze(fighter, true);
        }

        /// <summary>Back into the arena, standing and with full health.</summary>
        public static void Place(FighterCombat fighter, Vector3 position, Vector3 facing)
        {
            Freeze(fighter, false);
            fighter.Controller.enabled = true;
            fighter.enabled = true;
            FighterSpawner.Teleport(fighter, position, facing);
        }

        static void Freeze(FighterCombat fighter, bool frozen)
        {
            Rigidbody[] bodies = fighter.Rig.Bodies;
            for (int i = 0; i < bodies.Length; i++) bodies[i].isKinematic = frozen;
        }
    }
}
