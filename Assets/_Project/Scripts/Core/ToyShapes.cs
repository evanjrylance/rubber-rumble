using UnityEngine;

namespace Brawler
{
    /// <summary>Building blocks for arenas and items: solid colliders with an optional visible primitive.</summary>
    public static class ToyShapes
    {
        public const string GroundLayer = "Ground", PropLayer = "Props";

        /// <summary>A solid box. Material null = invisible (the look comes from a model).</summary>
        public static GameObject Box(string name, Transform parent, Vector3 center, Vector3 size, string material = null, string layer = GroundLayer) =>
            Solid(PrimitiveType.Cube, name, parent, center, size, material, layer);

        /// <summary>A solid upright cylinder with a capsule collider.</summary>
        public static GameObject Cylinder(string name, Transform parent, Vector3 center, float radius, float height, string material = null, string layer = GroundLayer) =>
            Solid(PrimitiveType.Cylinder, name, parent, center, new Vector3(radius * 2f, height * 0.5f, radius * 2f), material, layer);

        static GameObject Solid(PrimitiveType shape, string name, Transform parent, Vector3 center, Vector3 scale, string material, string layer)
        {
            GameObject go = GameObject.CreatePrimitive(shape);
            Place(go, name, parent, center, scale, material);
            int index = LayerMask.NameToLayer(layer);
            if (index >= 0) go.layer = index;
            return go;
        }

        /// <summary>A primitive that is only looked at.</summary>
        public static GameObject Decoration(PrimitiveType shape, string name, Transform parent, Vector3 center, Vector3 scale, string material)
        {
            GameObject go = GameObject.CreatePrimitive(shape);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            Place(go, name, parent, center, scale, material);
            return go;
        }

        static void Place(GameObject go, string name, Transform parent, Vector3 center, Vector3 scale, string material)
        {
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.transform.localScale = scale;
            var renderer = go.GetComponent<MeshRenderer>();
            if (material == null) renderer.enabled = false;
            else renderer.sharedMaterial = ToyMaterials.Get(material);
        }
    }
}
