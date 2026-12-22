using UnityEngine;

namespace Brawler
{
    /// <summary>
    /// Builds a whole arena from code: colliders and hazards from ArenaPlan, looks from Resources/Models/Arenas
    /// (made by Tools/Blender/arenas.py from the same numbers).
    /// </summary>
    public static class ArenaBuilder
    {
        const string Models = "Arenas/";

        /// <param name="look">False = colliders and logic only, for headless tests.</param>
        public static ArenaRuntime Build(ArenaId arena, bool look = true)
        {
            var runtime = new GameObject("Arena " + arena).AddComponent<ArenaRuntime>();
            runtime.Definition = ArenaDefinitionSO.CreateDefault(arena);
            runtime.ItemSpawnPoints = runtime.Definition.ItemSpawnPoints;
            BlastZoneEliminator.Attach(runtime);
            runtime.ArenaReset += ArenaDebris.RemoveAll;

            ArenaDressing dressing = look ? ArenaDressing.Attach(runtime) : null;
            switch (arena)
            {
                case ArenaId.Rooftop:
                    BuildRooftop(runtime, dressing);
                    break;
                case ArenaId.OctagonRing:
                    BuildRing(runtime, dressing);
                    break;
                default:
                    BuildCrane(runtime, dressing);
                    break;
            }

            Physics.SyncTransforms(); // the searches below need the new colliders in place
            runtime.FindSafeSpots();
            if (look) ArenaLook.Apply(runtime);
            return runtime;
        }

        // ------------------------------------------------------------------ rooftop

        static void BuildRooftop(ArenaRuntime runtime, ArenaDressing dressing)
        {
            Transform root = runtime.transform;
            Solids(ArenaPlan.RooftopFloor, root);
            Solids(ArenaPlan.RooftopParapets, root);
            Solids(ArenaPlan.RooftopUnits, root);

            foreach (Slab slab in ArenaPlan.RooftopSkylights)
            {
                var pane = ArenaParts.Solid(slab, root).AddComponent<SkylightPane>();
                pane.MinSpeed = 2.8f;
                pane.DamagePerSpeed = 14f;
                GameObject whole = null, clear = null, cracked = null;
                if (dressing != null)
                {
                    whole = Child("Glass", pane.transform);
                    clear = ModelLibrary.Spawn(Models + "SkylightClear", whole.transform);
                    cracked = ModelLibrary.Spawn(Models + "SkylightCracked", whole.transform);
                }
                pane.Init(runtime, Vector3.down, whole, "glass_break", Models + "DebrisGlass", new Vector3(0.24f, 0.04f, 0.2f), 9);
                pane.SetGlass(clear, cracked);
            }
            Rails(ArenaPlan.RooftopRails, runtime, dressing != null);

            var wind = Child("Wind", root).AddComponent<WindGusts>();
            wind.PauseSeconds = new Vector2(13f, 4.5f);
            wind.FirstPause = 10f;
            wind.WarnSeconds = 1.6f;
            wind.ActiveSeconds = 2.6f;
            wind.Init(runtime);

            if (dressing == null) return;
            dressing.Model("RooftopBase", true);
            dressing.Model("RooftopBackdrop", false);
            dressing.Model("Skyline", false).transform.localPosition = new Vector3(0f, -16f, 0f);
            dressing.AddFans();
            dressing.AddWindsock(wind);
        }

        static void Rails(Fence[] fences, ArenaRuntime runtime, bool look)
        {
            for (int i = 0; i < fences.Length; i++)
            {
                Fence fence = fences[i];
                var size = new Vector3(ArenaPlan.RailLength, ArenaPlan.RailHeight, ArenaPlan.RailThickness);
                Quaternion turn = Quaternion.Euler(0f, fence.Yaw, 0f);
                GameObject go = ArenaParts.Solid("Rail " + (i + 1), runtime.transform, fence.Foot + Vector3.up * (size.y * 0.5f), turn, size);
                GameObject model = look ? ModelLibrary.Spawn(Models + "Rail", go.transform, Vector3.down * (size.y * 0.5f)) : null;
                go.AddComponent<BreakableBarrier>().Init(runtime, fence.Outward, model, "rail_break", Models + "DebrisPipe", new Vector3(0.5f, 0.09f, 0.09f), 6);
            }
        }

        // ------------------------------------------------------------------ ring

        static void BuildRing(ArenaRuntime runtime, ArenaDressing dressing)
        {
            Transform root = runtime.transform;
            // Four crossed boxes are exactly an octagon.
            float width = 2f * ArenaPlan.ApronApothem, side = width * ArenaPlan.HalfSide;
            for (int i = 0; i < 4; i++)
                ArenaParts.Solid("Canvas " + (i + 1), root, Vector3.down * (ArenaPlan.RingThickness * 0.5f), Quaternion.Euler(0f, 45f * i, 0f),
                    new Vector3(side, ArenaPlan.RingThickness, width));

            float half = ArenaPlan.RopeApothem * ArenaPlan.HalfSide, corner = Mathf.Sqrt(ArenaPlan.RopeApothem * ArenaPlan.RopeApothem + half * half);
            for (int i = 0; i < 8; i++)
            {
                Quaternion turn = Quaternion.Euler(0f, 45f * i, 0f);
                Vector3 foot = turn * Quaternion.Euler(0f, 22.5f, 0f) * (Vector3.forward * corner);
                ToyShapes.Cylinder("Post " + (i + 1), root, foot + Vector3.up * (ArenaPlan.PostHeight * 0.5f), ArenaPlan.PostRadius, ArenaPlan.PostHeight);

                Vector3 middle = turn * (Vector3.forward * ArenaPlan.RopeApothem);
                var size = new Vector3(2f * (half - ArenaPlan.PostRadius), ArenaPlan.RopeTop, 0.08f);
                GameObject go = ArenaParts.Solid("Ropes " + (i + 1), root, middle + Vector3.up * (size.y * 0.5f), turn, size);
                var ropes = go.AddComponent<RingRopes>();
                ropes.MinSpeed = 2.9f;
                ropes.MaxHealth = 200f;
                ropes.DamagePerSpeed = 16f;
                ropes.Init(runtime, turn * Vector3.forward, null, "rope_break", null, Vector3.one, 0);
                if (dressing != null) ropes.SetMesh(dressing.RopeRenderer(go.transform, size.y), 2f * half);
            }

            var wave = Child("Crowd Shockwave", root).AddComponent<CrowdShockwave>();
            wave.PauseSeconds = new Vector2(13f, 5f);
            wave.FirstPause = 11f;
            wave.WarnSeconds = 1.7f;
            wave.ActiveSeconds = 0.9f;
            wave.Init(runtime);

            if (dressing == null) return;
            dressing.Model("RingBase", true);
            dressing.Model("Stadium", false);
            dressing.AddCrowd(wave);
            Material glow = dressing.Own(ArenaFade.Create("Shockwave", Color.white, true));
            wave.SetRing(ArenaFade.Show("Wave Ring", root, ArenaFade.Ring(), glow), glow);
        }

        // ------------------------------------------------------------------ crane

        static void BuildCrane(ArenaRuntime runtime, ArenaDressing dressing)
        {
            Transform root = runtime.transform;
            Solids(ArenaPlan.CraneDecks, root);
            Solids(ArenaPlan.CraneCover, root);
            foreach (Board ramp in ArenaPlan.CraneRamps) ArenaParts.Solid(ramp, root);
            foreach (Board board in ArenaPlan.CranePlanks)
            {
                GameObject go = ArenaParts.Solid(board, root);
                bool wide = board.Width > 1f;
                GameObject model = dressing != null ? ModelLibrary.Spawn(Models + (wide ? "PlankWide" : "PlankNarrow"), go.transform) : null;
                go.AddComponent<CollapsingPlank>().Init(runtime, model != null ? model.transform : null);
            }
            Rails(ArenaPlan.CraneRails, runtime, dressing != null);

            var size = new Vector3(ArenaPlan.BeamWidth, ArenaPlan.BeamHeight, ArenaPlan.BeamLength);
            var beam = ArenaParts.Solid("Swinging Beam", root, Vector3.up * 5f, Quaternion.identity, size).AddComponent<SwingingBeam>();
            beam.PauseSeconds = new Vector2(12f, 3.5f);
            beam.FirstPause = 9f;
            beam.WarnSeconds = 1.8f;
            beam.Init(runtime);

            if (dressing == null) return;
            dressing.Model("CraneBase", true);
            dressing.Model("CraneBackdrop", false);
            dressing.Model("Skyline", false).transform.localPosition = new Vector3(0f, -34f, 0f);
            ModelLibrary.Spawn(Models + "Beam", beam.transform);
            Transform cables = Child("Cables", root).transform;
            ModelLibrary.Spawn(Models + "Cables", cables);
            Material mark = dressing.Own(ArenaFade.Create("Beam Shadow", Color.black, false));
            beam.SetLook(cables, ArenaFade.Show("Beam Shadow", root, ArenaFade.Patch(), mark), mark);
        }

        // ------------------------------------------------------------------ helpers

        static void Solids(Slab[] slabs, Transform root)
        {
            foreach (Slab slab in slabs) ArenaParts.Solid(slab, root);
        }

        static GameObject Child(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go;
        }
    }
}
