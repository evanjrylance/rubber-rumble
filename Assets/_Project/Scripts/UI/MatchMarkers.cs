using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Brawler
{
    /// <summary>Things that follow fighters on screen: the P1 arrow with a ring on the floor, and arrows to fighters outside the view. Has its own canvas, because it moves all the time.</summary>
    sealed class MatchMarkers
    {
        // The fighter cards lie at the bottom, on a phone at the top. A phone also has a notch.
        static float SideMargin => TouchInput.IsActive ? 230f : 78f;
        static float TopMargin => TouchInput.IsActive ? 230f : 150f;
        static float BottomMargin => TouchInput.IsActive ? 120f : 270f;
        const float HeadRoom = 0.42f; // metres above the head

        sealed class Arrow
        {
            public MatchEntrant Entrant;
            public RectTransform Root, Tip;
            public FaceBadge Face;
            public bool Shown;
        }

        readonly RectTransform canvas;
        readonly List<Arrow> arrows = new List<Arrow>();
        readonly RectTransform you;
        readonly FloorRing ring;
        Camera view;
        bool youShown = true;

        public MatchMarkers(Transform parent)
        {
            canvas = UiKit.Canvas("Markers", parent, 5);
            Object.Destroy(canvas.GetComponent<GraphicRaycaster>()); // nothing to click
            you = UiKit.Empty("You", canvas);
            UiKit.Place(you, UiKit.Middle, UiKit.Bottom, Vector2.zero, new Vector2(120f, 70f));
            TMP_Text label = UiKit.Label(you, "P1", 40f, UiKit.Yellow, TextAlignmentOptions.Center, true);
            UiKit.Place(label, UiKit.Top, Vector2.zero, new Vector2(120f, 40f));
            Tip(you, UiKit.Ink, 38f, -3f);
            Tip(you, UiKit.Yellow, 28f, 1f);
            ring = new FloorRing(parent, UiKit.Yellow);
            HideYou();
        }

        static void Tip(RectTransform parent, Color color, float size, float y)
        {
            Image tip = UiKit.Shape("Tip", parent, UiSprites.Triangle, color);
            UiKit.Place(tip, UiKit.Bottom, UiKit.Middle, new Vector2(0f, 14f + y), new Vector2(size, size));
            tip.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 180f);
        }

        public void Add(MatchEntrant entrant)
        {
            var arrow = new Arrow { Entrant = entrant, Root = UiKit.Empty("Arrow " + entrant.Name, canvas) };
            UiKit.Place(arrow.Root, UiKit.Middle, Vector2.zero, new Vector2(76f, 76f));
            arrow.Tip = UiKit.Fill(UiKit.Empty("Direction", arrow.Root)).GetComponent<RectTransform>();
            Image edge = UiKit.Shape("Edge", arrow.Tip, UiSprites.Triangle, UiKit.Cream);
            UiKit.Place(edge, UiKit.Middle, new Vector2(0f, 47f), new Vector2(56f, 46f));
            Image tip = UiKit.Shape("Tip", arrow.Tip, UiSprites.Triangle, entrant.Color);
            UiKit.Place(tip, UiKit.Middle, new Vector2(0f, 46f), new Vector2(42f, 34f));
            arrow.Face = new FaceBadge(arrow.Root, entrant.Color);
            UiKit.Fill(arrow.Face.Rect);
            arrow.Root.gameObject.SetActive(false);
            arrows.Add(arrow);
        }

        /// <summary>After the camera moved.</summary>
        public void Refresh(bool show)
        {
            if (view == null) view = Camera.main;
            bool youVisible = false;
            for (int i = 0; i < arrows.Count; i++)
            {
                Arrow arrow = arrows[i];
                MatchEntrant e = arrow.Entrant;
                bool outside = false;
                if (show && view != null && e.Fighter != null && e.Fighter.Rig != null && !e.IsOut && e.IsInArena)
                {
                    Vector3 head = e.Fighter.Rig.Bone(BoneId.Head).position;
                    Vector3 point = view.WorldToViewportPoint(e.Fighter.Rig.Bone(BoneId.Chest).position);
                    outside = point.z < 0f || point.x < 0f || point.x > 1f || point.y < 0f || point.y > 1f;
                    if (outside) PointAt(arrow, point);
                    else if (e.IsPlayer)
                    {
                        youVisible = true;
                        ring.Follow(e.Fighter.Rig.Body(BoneId.Hips).position);
                        Vector3 above = view.WorldToViewportPoint(head + Vector3.up * HeadRoom);
                        Vector2 size = canvas.rect.size;
                        you.anchoredPosition = new Vector2((above.x - 0.5f) * size.x, Mathf.Min((above.y - 0.5f) * size.y, size.y * 0.5f - 74f));
                    }
                }
                if (outside == arrow.Shown) continue;
                arrow.Shown = outside;
                arrow.Root.gameObject.SetActive(outside);
            }
            if (!youVisible) ring.Hide();
            if (youVisible == youShown) return;
            youShown = youVisible;
            you.gameObject.SetActive(youVisible);
        }

        void PointAt(Arrow arrow, Vector3 point)
        {
            Vector2 half = canvas.rect.size * 0.5f;
            var target = new Vector2((point.x - 0.5f) * 2f * half.x, (point.y - 0.5f) * 2f * half.y);
            if (point.z < 0f) target = -target; // behind the camera everything is mirrored
            if (target.sqrMagnitude < 1f) target = Vector2.down;

            // Pull the point straight towards the middle of the free area until it lies on its border.
            var middle = new Vector2(0f, (BottomMargin - TopMargin) * 0.5f);
            Vector2 direction = target - middle;
            float x = half.x - SideMargin, y = half.y - (TopMargin + BottomMargin) * 0.5f;
            float scale = Mathf.Min(x / Mathf.Max(Mathf.Abs(direction.x), 0.01f), y / Mathf.Max(Mathf.Abs(direction.y), 0.01f));
            arrow.Root.anchoredPosition = middle + direction * scale;
            arrow.Tip.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg - 90f);
        }

        void HideYou()
        {
            youShown = false;
            you.gameObject.SetActive(false);
        }
    }

    /// <summary>A soft ring on the floor under one fighter.</summary>
    sealed class FloorRing
    {
        const float Size = 1.5f, Lift = 0.03f, Range = 6f, Opacity = 0.6f;

        readonly GameObject root;
        readonly int floor = LayerMask.GetMask(ToyShapes.GroundLayer);
        bool shown = true;

        public FloorRing(Transform parent, Color color)
        {
            root = GameObject.CreatePrimitive(PrimitiveType.Quad);
            root.name = "P1 Ring";
            Object.Destroy(root.GetComponent<Collider>());
            root.transform.SetParent(parent, false);
            root.transform.localScale = new Vector3(Size, Size, 1f);
            var renderer = root.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            Material shared = ParticleKit.RingMaterial;
            if (shared != null)
            {
                color.a = Opacity;
                var material = new Material(shared) { name = "P1 Ring" };
                material.SetColor("_BaseColor", color);
                renderer.sharedMaterial = material;
            }
            else renderer.enabled = false;
            Hide();
        }

        public void Follow(Vector3 hips)
        {
            if (!Physics.Raycast(hips, Vector3.down, out RaycastHit hit, Range, floor, QueryTriggerInteraction.Ignore))
            {
                Hide(); // over the edge
                return;
            }
            root.transform.SetPositionAndRotation(hit.point + hit.normal * Lift, Quaternion.LookRotation(-hit.normal, Vector3.forward));
            Show(true);
        }

        public void Hide() => Show(false);

        void Show(bool on)
        {
            if (on == shown) return;
            shown = on;
            root.SetActive(on);
        }
    }
}
