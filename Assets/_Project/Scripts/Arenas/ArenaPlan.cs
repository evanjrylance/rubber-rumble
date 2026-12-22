using UnityEngine;

namespace Brawler
{
    /// <summary>A solid box. Center and size in metres.</summary>
    public readonly struct Slab
    {
        public readonly string Name;
        public readonly Vector3 Center, Size;

        public Slab(string name, float x, float y, float z, float width, float height, float depth)
        {
            Name = name;
            Center = new Vector3(x, y, z);
            Size = new Vector3(width, height, depth);
        }
    }

    /// <summary>A walkable board from A to B. Both points lie on its upper side.</summary>
    public readonly struct Board
    {
        public readonly string Name;
        public readonly Vector3 A, B;
        public readonly float Width, Thickness;

        public Board(string name, float ax, float ay, float az, float bx, float by, float bz, float width, float thickness)
        {
            Name = name;
            A = new Vector3(ax, ay, az);
            B = new Vector3(bx, by, bz);
            Width = width;
            Thickness = thickness;
        }

        /// <summary>Local X runs from A to B.</summary>
        public Quaternion Rotation => Quaternion.LookRotation(Vector3.Cross(B - A, Vector3.up), Vector3.Cross(Vector3.Cross(B - A, Vector3.up), B - A));
        public Vector3 Size => new Vector3((B - A).magnitude, Thickness, Width);
        public Vector3 Center => (A + B) * 0.5f - Rotation * Vector3.up * (Thickness * 0.5f);
    }

    /// <summary>A breakable rail, 2 m long. Yaw 0 = runs along X. Foot = middle of its base.</summary>
    public readonly struct Fence
    {
        public readonly Vector3 Foot, Outward;
        public readonly float Yaw;

        public Fence(float x, float y, float z, float yaw, float outX, float outZ)
        {
            Foot = new Vector3(x, y, z);
            Yaw = yaw;
            Outward = new Vector3(outX, 0f, outZ);
        }
    }

    /// <summary>
    /// Every measurement of the three arenas in one place. Colliders are built from it, and Tools/Blender/arenas.py
    /// reads this file as text to model the same shapes: keep one entry per line and plain numbers.
    /// </summary>
    public static class ArenaPlan
    {
        // ------------------------------------------------------------------ Rooftop: 11 x 9 m, floor at 0

        public const float RoofWidth = 11f, RoofDepth = 9f;
        public const float RailLength = 2f, RailHeight = 0.9f, RailThickness = 0.12f;

        public static readonly Slab[] RooftopFloor =
        {
            new Slab("Roof West", -4.25f, -0.6f, 0f, 2.5f, 1.2f, 9f),
            new Slab("Roof Middle", 0f, -0.6f, 0f, 2.8f, 1.2f, 9f),
            new Slab("Roof East", 4.25f, -0.6f, 0f, 2.5f, 1.2f, 9f),
            new Slab("Roof A South", -2.2f, -0.6f, -3.4f, 1.6f, 1.2f, 2.2f),
            new Slab("Roof A North", -2.2f, -0.6f, 1.9f, 1.6f, 1.2f, 5.2f),
            new Slab("Roof B South", 2.2f, -0.6f, -2f, 1.6f, 1.2f, 5f),
            new Slab("Roof B North", 2.2f, -0.6f, 3.3f, 1.6f, 1.2f, 2.4f),
        };

        public static readonly Slab[] RooftopSkylights =
        {
            new Slab("Skylight A", -2.2f, -0.06f, -1.5f, 1.6f, 0.12f, 1.6f),
            new Slab("Skylight B", 2.2f, -0.06f, 1.3f, 1.6f, 0.12f, 1.6f),
        };

        public static readonly Slab[] RooftopParapets =
        {
            new Slab("Parapet NW", -4.05f, 0.225f, 4.325f, 2.9f, 0.45f, 0.35f),
            new Slab("Parapet NE", 4.05f, 0.225f, 4.325f, 2.9f, 0.45f, 0.35f),
            new Slab("Parapet SW", -4.55f, 0.225f, -4.325f, 1.9f, 0.45f, 0.35f),
            new Slab("Parapet SE", 4.55f, 0.225f, -4.325f, 1.9f, 0.45f, 0.35f),
            new Slab("Parapet W", -5.325f, 0.225f, 2.525f, 0.35f, 0.45f, 3.25f),
            new Slab("Parapet WS", -5.325f, 0.225f, -3.675f, 0.35f, 0.45f, 0.95f),
            new Slab("Parapet E", 5.325f, 0.225f, -2.525f, 0.35f, 0.45f, 3.25f),
            new Slab("Parapet EN", 5.325f, 0.225f, 3.675f, 0.35f, 0.45f, 0.95f),
        };

        public static readonly Slab[] RooftopUnits =
        {
            new Slab("HVAC Corner", -4.2f, 0.55f, 3.5f, 1.9f, 1.1f, 1.3f),
            new Slab("HVAC Middle", 0f, 0.5f, 2.55f, 1.3f, 1f, 1.1f),
            new Slab("HVAC Front", 4.35f, 0.5f, -3.6f, 1.6f, 1f, 1.1f),
        };

        public static readonly Fence[] RooftopRails =
        {
            new Fence(-1.6f, 0f, 4.35f, 0f, 0f, 1f),
            new Fence(1.6f, 0f, 4.35f, 0f, 0f, 1f),
            new Fence(0f, 0f, -4.35f, 0f, 0f, -1f),
            new Fence(-5.35f, 0f, -0.15f, 90f, -1f, 0f),
            new Fence(5.35f, 0f, 0.15f, 90f, 1f, 0f),
        };

        public static readonly Vector3 WindsockFoot = new Vector3(-5.3f, 0.45f, 4.3f);

        // ------------------------------------------------------------------ Ring: a regular octagon, canvas at 0

        /// <summary>Distance from the centre to the middle of a side.</summary>
        public const float ApronApothem = 4.9f, RopeApothem = 4.2f;
        public const float RingThickness = 1.2f, RopeTop = 0.95f, PostHeight = 1.25f, PostRadius = 0.13f;
        /// <summary>Half a side of an octagon with apothem 1 (tan 22.5°).</summary>
        public const float HalfSide = 0.41421356f;

        // ------------------------------------------------------------------ Crane: main deck at 0, scaffolds at 0.6 and 0.9

        public static readonly Slab[] CraneDecks =
        {
            new Slab("Main Deck", 0f, -0.2f, -0.65f, 5.2f, 0.4f, 5.3f),
            new Slab("Scaffold Low", -5f, 0.4f, 0.6f, 2.4f, 0.4f, 6f),
            new Slab("Scaffold High", 4.9f, 0.7f, 0.9f, 2.4f, 0.4f, 5.4f),
        };

        public static readonly Slab[] CraneCover =
        {
            new Slab("Cement Bags", 1.95f, 0.3f, 1.45f, 1f, 0.6f, 0.8f),
        };

        public static readonly Board[] CraneRamps =
        {
            new Board("Ramp High", 1.9f, 0f, -1.1f, 3.7f, 0.9f, -1.1f, 1.3f, 0.12f),
        };

        public static readonly Board[] CranePlanks =
        {
            new Board("Plank Low A", -2.6f, 0f, -1.35f, -3.8f, 0.6f, -1.35f, 0.78f, 0.1f),
            new Board("Plank Low B", -2.6f, 0f, -0.55f, -3.8f, 0.6f, -0.55f, 0.78f, 0.1f),
            new Board("Plank Back 1", -3.8f, 0.6f, 3.05f, -2.55f, 0.65f, 3.05f, 1.1f, 0.1f),
            new Board("Plank Back 2", -2.55f, 0.65f, 3.05f, -1.3f, 0.7f, 3.05f, 1.1f, 0.1f),
            new Board("Plank Back 3", -1.3f, 0.7f, 3.05f, -0.05f, 0.75f, 3.05f, 1.1f, 0.1f),
            new Board("Plank Back 4", -0.05f, 0.75f, 3.05f, 1.2f, 0.8f, 3.05f, 1.1f, 0.1f),
            new Board("Plank Back 5", 1.2f, 0.8f, 3.05f, 2.45f, 0.85f, 3.05f, 1.1f, 0.1f),
            new Board("Plank Back 6", 2.45f, 0.85f, 3.05f, 3.7f, 0.9f, 3.05f, 1.1f, 0.1f),
        };

        public static readonly Fence[] CraneRails =
        {
            new Fence(-1.5f, 0f, -3.18f, 0f, 0f, -1f),
            new Fence(1.5f, 0f, -3.18f, 0f, 0f, -1f),
            new Fence(-6.1f, 0.6f, -0.9f, 90f, -1f, 0f),
            new Fence(-6.1f, 0.6f, 2f, 90f, -1f, 0f),
            new Fence(6f, 0.9f, 0f, 90f, 1f, 0f),
            new Fence(6f, 0.9f, 2.5f, 90f, 1f, 0f),
        };

        /// <summary>The beam hangs from (0, BeamPivot, lane) on cables of this length and swings along X.</summary>
        public const float BeamPivot = 9f, BeamCable = 8f;
        public const float BeamLength = 2.8f, BeamHeight = 0.5f, BeamWidth = 0.42f, BeamSwing = 52f;

        // ------------------------------------------------------------------ Mood

        /// <summary>Sky from top to bottom, sun colour, strength, pitch and yaw, ambient light from top to bottom, fog colour, start and end.</summary>
        public static readonly Mood[] Moods =
        {
            new Mood(0x35407E, 0xFF9E6B, 0x6A4A7A, 0xFFC08A, 1.55f, 34f, -38f, 0x7C82C4, 0x9A6F86, 0x4A3A5C, 0xC67F80, 22f, 120f),
            new Mood(0x0B0A1C, 0x2A1F4A, 0x07060F, 0xFFEBD0, 1.25f, 62f, -28f, 0x4C4A86, 0x3E3560, 0x231B36, 0x1A1430, 16f, 60f),
            new Mood(0x3A94DC, 0xFFEFD2, 0xB4DDEE, 0xFFEBC8, 1.6f, 48f, -42f, 0xA6CDF2, 0xA6B0C4, 0x86746C, 0xBFDDEC, 26f, 150f),
        };
    }

    /// <summary>Colours of light, sky and fog of one arena, as hex.</summary>
    public readonly struct Mood
    {
        public readonly int SkyTop, SkyHorizon, SkyBottom, Sun, AmbientTop, AmbientSide, AmbientBottom, Fog;
        public readonly float SunStrength, SunPitch, SunYaw, FogStart, FogEnd;

        public Mood(int skyTop, int skyHorizon, int skyBottom, int sun, float sunStrength, float sunPitch, float sunYaw,
            int ambientTop, int ambientSide, int ambientBottom, int fog, float fogStart, float fogEnd)
        {
            SkyTop = skyTop;
            SkyHorizon = skyHorizon;
            SkyBottom = skyBottom;
            Sun = sun;
            SunStrength = sunStrength;
            SunPitch = sunPitch;
            SunYaw = sunYaw;
            AmbientTop = ambientTop;
            AmbientSide = ambientSide;
            AmbientBottom = ambientBottom;
            Fog = fog;
            FogStart = fogStart;
            FogEnd = fogEnd;
        }
    }
}
