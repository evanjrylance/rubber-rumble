using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Brawler
{
    /// <summary>Everything in an arena that is only looked at and moves a little: fans, windsock, crowd. Not used in headless tests.</summary>
    [DisallowMultipleComponent]
    public class ArenaDressing : MonoBehaviour
    {
        const string Models = "Arenas/";
        const int CrowdGroups = 4, SockParts = 4;

        readonly List<Transform> fans = new List<Transform>();
        readonly List<Material> owned = new List<Material>();
        readonly Transform[] crowd = new Transform[CrowdGroups];
        readonly Transform[] sock = new Transform[SockParts];
        Transform sockHead;
        WindGusts wind;
        CrowdShockwave wave;
        float sockYaw, sockLift, excitement;

        public static ArenaDressing Attach(ArenaRuntime arena) => arena.gameObject.AddComponent<ArenaDressing>();

        /// <summary>Adds a fixed model. Never null: a missing file leaves an empty object.</summary>
        public GameObject Model(string model, bool castsShadows)
        {
            GameObject go = ModelLibrary.Spawn(Models + model, transform);
            if (go == null)
            {
                go = new GameObject(model);
                go.transform.SetParent(transform, false);
                return go;
            }
            go.isStatic = true;
            if (!castsShadows) go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        /// <summary>Destroys the material together with the arena.</summary>
        public Material Own(Material material)
        {
            if (material != null) owned.Add(material);
            return material;
        }

        void OnDestroy()
        {
            for (int i = 0; i < owned.Count; i++) Destroy(owned[i]);
        }

        public MeshFilter RopeRenderer(Transform side, float height)
        {
            var go = new GameObject("Rope Look");
            go.transform.SetParent(side, false);
            go.transform.localPosition = Vector3.down * (height * 0.5f);
            go.AddComponent<MeshRenderer>().sharedMaterials = new[] { ToyMaterials.Get("white"), ToyMaterials.Get("red") };
            return go.AddComponent<MeshFilter>();
        }

        public void AddFans()
        {
            foreach (Slab unit in ArenaPlan.RooftopUnits)
            {
                bool two = unit.Size.x > 1.8f;
                Vector3 top = unit.Center + Vector3.up * (unit.Size.y * 0.5f - 0.05f);
                for (int i = 0; i < (two ? 2 : 1); i++)
                {
                    GameObject fan = ModelLibrary.Spawn(Models + "Fan", transform, top + Vector3.right * (two ? (i - 0.5f) * 0.9f : 0f));
                    if (fan != null) fans.Add(fan.transform);
                }
            }
        }

        public void AddWindsock(WindGusts gusts)
        {
            wind = gusts;
            sockHead = new GameObject("Windsock").transform;
            sockHead.SetParent(transform, false);
            sockHead.localPosition = ArenaPlan.WindsockFoot + Vector3.up * 1.9f;
            Transform parent = sockHead;
            for (int i = 0; i < SockParts; i++)
            {
                sock[i] = new GameObject("Part " + (i + 1)).transform;
                sock[i].SetParent(parent, false);
                sock[i].localPosition = Vector3.forward * (i == 0 ? 0.08f : 0.26f);
                ModelLibrary.Spawn(Models + "Windsock" + (i + 1), sock[i]);
                parent = sock[i];
            }
        }

        public void AddCrowd(CrowdShockwave shockwave)
        {
            wave = shockwave;
            for (int i = 0; i < CrowdGroups; i++) crowd[i] = Model("Crowd" + (i + 1), false).transform;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            float gust = wind != null ? wind.Strength : 0f;
            for (int i = 0; i < fans.Count; i++) fans[i].Rotate(0f, (300f + 700f * gust) * dt, 0f);
            if (sockHead != null) MoveWindsock(dt, gust);
            if (wave != null) MoveCrowd(dt);
        }

        void MoveWindsock(float dt, float gust)
        {
            bool resting = wind.State == HazardCycle.Phase.Resting;
            float wanted = resting ? 0.15f : wind.State == HazardCycle.Phase.Warning ? 0.8f : 0.8f + 0.3f * gust;
            sockLift = Mathf.MoveTowards(sockLift, wanted, dt * 1.5f);
            float yaw = Mathf.Atan2(wind.Direction.x, wind.Direction.z) * Mathf.Rad2Deg;
            sockYaw = Mathf.MoveTowardsAngle(sockYaw, yaw + (resting ? Mathf.Sin(Time.time * 0.7f) * 20f : 0f), dt * 240f);
            sockHead.localRotation = Quaternion.Euler(0f, sockYaw, 0f);
            for (int i = 0; i < SockParts; i++)
            {
                float flutter = Mathf.Sin(Time.time * (4f + 14f * sockLift) - i * 1.1f) * (3f + 6f * sockLift);
                float droop = i == 0 ? Mathf.Lerp(62f, -4f, sockLift) : Mathf.Lerp(8f, 0f, sockLift);
                sock[i].localRotation = Quaternion.Euler(droop + flutter * 0.6f, flutter, 0f);
            }
        }

        void MoveCrowd(float dt)
        {
            excitement = Mathf.MoveTowards(excitement, wave.Excitement, dt * 3f);
            for (int i = 0; i < CrowdGroups; i++)
            {
                // Calm: everybody bobs in their own time. Stomping: all jump together.
                float own = Mathf.Abs(Mathf.Sin(Time.time * 2.6f + i * 0.9f)) * 0.09f;
                float together = Mathf.Abs(Mathf.Sin(Time.time * 9f)) * 0.3f;
                crowd[i].localPosition = Vector3.up * Mathf.Lerp(own, together, excitement);
                crowd[i].localRotation = Quaternion.Euler(0f, Mathf.Sin(Time.time * 1.3f + i * 1.7f) * 0.6f, 0f);
            }
        }
    }
}
