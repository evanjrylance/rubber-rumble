using System;

namespace Brawler
{
    /// <summary>The 12 bones, parents always before children. Names match the Blender armature exactly.</summary>
    public enum BoneId
    {
        Hips, Spine, Chest, Head,
        UpperArm_L, LowerArm_L, UpperArm_R, LowerArm_R,
        Thigh_L, Shin_L, Thigh_R, Shin_R
    }

    public static class Bones
    {
        public const int Count = 12;

        public static readonly BoneId[] All = (BoneId[])Enum.GetValues(typeof(BoneId));

        static readonly string[] Names = Enum.GetNames(typeof(BoneId));

        static readonly int[] Parents = { -1, 0, 1, 2, 2, 4, 2, 6, 0, 8, 0, 10 };

        public static string Name(BoneId bone) => Names[(int)bone];

        /// <summary>Index of the parent bone, or -1 for Hips.</summary>
        public static int ParentIndex(BoneId bone) => Parents[(int)bone];

        public static bool TryParse(string name, out BoneId bone)
        {
            int index = Array.IndexOf(Names, name);
            bone = index >= 0 ? (BoneId)index : BoneId.Hips;
            return index >= 0;
        }
    }
}
