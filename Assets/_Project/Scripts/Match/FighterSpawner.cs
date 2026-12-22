using UnityEngine;

namespace Brawler
{
    /// <summary>Builds complete fighters at runtime and puts them back on their feet somewhere else.</summary>
    public static class FighterSpawner
    {
        static MuscleProfileLibrarySO muscles;
        static StrikeLibrarySO strikes;

        /// <summary>Position is the point on the floor between the feet.</summary>
        public static FighterCombat Spawn(CharacterId character, Vector3 position, Vector3 facing, bool visuals = true)
        {
            if (muscles == null) muscles = MuscleProfileLibrarySO.CreateDefault();
            if (strikes == null) strikes = StrikeLibrarySO.CreateDefault();
            facing.y = 0f;
            Quaternion rotation = facing.sqrMagnitude > 0.001f ? Quaternion.LookRotation(facing) : Quaternion.identity;
            GameObject fighter = RagdollRigFactory.Build(position, rotation, muscles, visuals);
            fighter.name = character.ToString();
            FighterCombat combat = FighterCombat.Attach(fighter, strikes);
            if (visuals) CharacterLook.Apply(combat, character);
            return combat;
        }

        /// <summary>Moves a fighter, standing, to a new place with full health and nobody holding on.</summary>
        public static void Teleport(FighterCombat fighter, Vector3 position, Vector3 facing)
        {
            // Whoever holds this fighter must let go, or the grab would be stretched across the arena.
            for (int i = 0; i < FighterCombat.All.Count; i++)
                if (FighterCombat.All[i] == fighter || FighterCombat.All[i].Grabs.HeldFighter == fighter) FighterCombat.All[i].Grabs.ReleaseAll();

            facing.y = 0f;
            Quaternion rotation = facing.sqrMagnitude > 0.001f ? Quaternion.LookRotation(facing) : Quaternion.identity;
            ActiveRagdollController controller = fighter.Controller;
            RagdollRig rig = fighter.Rig;
            fighter.Strikes.Cancel();
            fighter.SetCommand(default);
            controller.OverrideProfile(null);

            Vector3 bone = position;
            for (int i = 0; i < Bones.Count; i++) // parents come first
            {
                int parent = Bones.ParentIndex((BoneId)i);
                bone = (parent < 0 ? position : rig.Bodies[parent].position) + rotation * FighterRigDefinition.Get((BoneId)i).LocalPosition;
                Rigidbody body = rig.Bodies[i];
                body.transform.SetPositionAndRotation(bone, rotation);
                body.position = bone;
                body.rotation = rotation;
                if (body.isKinematic) continue;
                body.linearVelocity = body.angularVelocity = Vector3.zero;
            }

            controller.SetFacing(rotation * Vector3.forward);
            controller.CurrentMuscleWeight = 1f;
            controller.Recovery.Init(controller); // full-size helper ball, no leftover get-up
            rig.SetHelperBall(1f);
            controller.FinishRecovery();
            fighter.Health.ResetFull();
        }
    }
}
