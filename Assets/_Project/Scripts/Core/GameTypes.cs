using System;
using System.Collections.Generic;
using UnityEngine;

namespace Brawler
{
    public enum ArenaId { Rooftop, OctagonRing, SkylineCrane }

    public enum ItemId
    {
        TrashCan, SteelPipe, LawnChair, BrickStack,
        FoldingChair, RingBell, SpitBucket, ChampionshipBelt,
        Sledgehammer, TrafficCone, WoodPlank, Toolbox
    }

    /// <summary>
    /// The ten fighters. All original characters.
    /// </summary>
    public enum CharacterId
    {
        ElLuchador, ChefSlam, GrannyKnuckles, CaptainQuack, SirBonk,
        DiscoDan, ProfessorPow, BigfootBob, NinjaNoodle, RoboRuckus
    }

    public enum BotDifficulty { Easy, Mid, Hard }

    public enum MatchMode { Rounds, Stocks }

    /// <summary>Something that hurts or throws fighters now or soon. Bots stay out of dangerous places.</summary>
    public interface IHazardZone
    {
        /// <summary>True when the point is dangerous now or within the next seconds.</summary>
        bool IsDangerous(Vector3 point, float lookAhead);
    }

    /// <summary>Every live hazard. Hazards add themselves in OnEnable and leave in OnDisable.</summary>
    public static class HazardRegistry
    {
        static readonly List<IHazardZone> Zones = new List<IHazardZone>();

        public static void Add(IHazardZone zone)
        {
            if (!Zones.Contains(zone)) Zones.Add(zone);
        }

        public static void Remove(IHazardZone zone) => Zones.Remove(zone);

        public static bool IsDangerous(Vector3 point, float lookAhead)
        {
            for (int i = 0; i < Zones.Count; i++)
                if (Zones[i].IsDangerous(point, lookAhead)) return true;
            return false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() => Zones.Clear();
    }

    /// <summary>One item strike or thrown-item impact on a fighter.</summary>
    public struct ItemHit
    {
        public ItemId Item;
        /// <summary>Null when nobody can be credited.</summary>
        public FighterCombat Attacker;
        /// <summary>Null for an impact on scenery (sound and dust only).</summary>
        public FighterCombat Target;
        public Vector3 Point;
        public float Damage, Impulse;
        public bool Thrown;
    }

    /// <summary>Global hooks beyond CombatEvents, for VFX, audio, camera, HUD and match rules.</summary>
    public static class GameEvents
    {
        /// <summary>Fighter, last attacker (null = own fault), position where it left the arena.</summary>
        public static event Action<FighterCombat, FighterCombat, Vector3> OnFighterEliminated;
        public static event Action<ItemHit> OnItemHit;
        public static event Action<ItemId, Vector3> OnItemBroken;
        /// <summary>A named arena moment (see the contract for the names), for sound, dust and camera shake. Strength 0..1.</summary>
        public static event Action<string, Vector3, float> OnArenaCue;
        /// <summary>A fighter started a taunt.</summary>
        public static event Action<FighterCombat> OnTaunt;

        public static void FighterEliminated(FighterCombat fighter, FighterCombat lastAttacker, Vector3 exit) => OnFighterEliminated?.Invoke(fighter, lastAttacker, exit);
        public static void ItemHit(in ItemHit hit) => OnItemHit?.Invoke(hit);
        public static void ItemBroken(ItemId item, Vector3 point) => OnItemBroken?.Invoke(item, point);
        public static void ArenaCue(string cue, Vector3 point, float strength) => OnArenaCue?.Invoke(cue, point, strength);
        public static void Taunt(FighterCombat fighter) => OnTaunt?.Invoke(fighter);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear()
        {
            OnFighterEliminated = null;
            OnItemHit = null;
            OnItemBroken = null;
            OnArenaCue = null;
            OnTaunt = null;
        }
    }

    /// <summary>What the menu chose. Survives scene loads; the match reads it at start.</summary>
    [Serializable]
    public class MatchSetup
    {
        public ArenaId Arena = ArenaId.Rooftop;
        public MatchMode Mode = MatchMode.Rounds;
        [Range(1, 5)] public int RoundsToWin = 3;
        [Range(1, 5)] public int Stocks = 3;
        [Range(1, 4)] public int Bots = 4;
        public BotDifficulty Difficulty = BotDifficulty.Mid;
        /// <summary>Null = random.</summary>
        public CharacterId? PlayerCharacter;
        /// <summary>False = bots only, for automated tests and the menu background.</summary>
        public bool HasPlayer = true;

        /// <summary>The next or running match.</summary>
        public static MatchSetup Current = new MatchSetup();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Clear() => Current = new MatchSetup();
    }
}
