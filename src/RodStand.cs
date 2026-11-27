using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace Tidekeeper
{
    // The Rod Stand: a wooden post built with the hammer (Misc tab) near a workbench, the same way as Beastkeeper's
    // Beast Totem. E opens the rod parts window (RodWindow); while it is open your rod stands in it.
    // Phase A of the plan: the 3D look (camera over the shoulder, outlined parts, slots beside them) comes later.
    [HarmonyPatch]
    internal class RodStand : MonoBehaviour, Hoverable, Interactable
    {
        internal const string PrefabName = "TK_RodStand";
        private const string Title = "Rod Stand";
        private const float PostTop = RodLook.PostTop;
        private static GameObject _prefab;
        private static bool _dressed;

        private GameObject _shown;   // the rod standing in it while the window is open (only here, not on the network)

        private static GameObject Prefab()
        {
            if (_prefab == null) _prefab = BuildPrefab();
            return _prefab;
        }

        [HarmonyPatch(typeof(ZNetScene), "Awake"), HarmonyPostfix]
        private static void RegisterPrefab(ZNetScene __instance)
        {
            if (!Plugin.RodParts.Value) return;
            GameObject p = Prefab();
            if (!__instance.m_prefabs.Contains(p)) __instance.m_prefabs.Add(p);
            Dictionary<int, GameObject> named = AccessTools.Field(typeof(ZNetScene), "m_namedPrefabs").GetValue(__instance) as Dictionary<int, GameObject>;
            if (named != null) named[PrefabName.GetStableHashCode()] = p;
            if (ObjectDB.instance != null) AddToHammer(ObjectDB.instance);
        }

        [HarmonyPatch(typeof(ObjectDB), "Awake"), HarmonyPostfix]
        private static void DBAwake(ObjectDB __instance) { AddToHammer(__instance); }

        [HarmonyPatch(typeof(ObjectDB), "CopyOtherDB"), HarmonyPostfix]
        private static void DBCopy(ObjectDB __instance) { AddToHammer(__instance); }

        private static void AddToHammer(ObjectDB db)
        {
            if (!Plugin.RodParts.Value || db == null || db.m_items == null || db.m_items.Count == 0) return;
            GameObject hammer = db.GetItemPrefab("Hammer");
            PieceTable table = hammer != null ? hammer.GetComponent<ItemDrop>().m_itemData.m_shared.m_buildPieces : null;
            if (table == null) return;
            GameObject p = Prefab();
            Dress(db);
            Piece piece = p.GetComponent<Piece>();
            List<Piece.Requirement> reqs = new List<Piece.Requirement>();
            foreach (string[] kv in new[] { new[] { "Wood", "6" }, new[] { "Resin", "2" } })
            {
                GameObject ip = db.GetItemPrefab(kv[0]);
                if (ip != null) reqs.Add(new Piece.Requirement { m_resItem = ip.GetComponent<ItemDrop>(), m_amount = int.Parse(kv[1]), m_recover = true });
            }
            piece.m_resources = reqs.ToArray();
            GameObject sp = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab("piece_workbench") : null;
            piece.m_craftingStation = sp != null ? sp.GetComponent<CraftingStation>() : null;
            if (piece.m_icon == null)
            {
                GameObject rod = db.GetItemPrefab("FishingRod");
                Sprite[] icons = rod != null ? rod.GetComponent<ItemDrop>().m_itemData.m_shared.m_icons : null;
                if (icons != null && icons.Length > 0) piece.m_icon = icons[0];
            }
            if (!table.m_pieces.Contains(p)) table.m_pieces.Add(p);
        }

        // ---- the model: a base, a post and a fork at the top, in the game's wood

        private static GameObject BuildPrefab()
        {
            GameObject holder = new GameObject("Tidekeeper_RodStandHolder");
            holder.SetActive(false);
            DontDestroyOnLoad(holder);
            GameObject root = new GameObject(PrefabName);
            root.transform.SetParent(holder.transform, false);
            int layer = LayerMask.NameToLayer("piece");
            if (layer < 0) layer = 0;
            root.layer = layer;
            ZNetView nv = root.AddComponent<ZNetView>();
            nv.m_persistent = true;
            Part(root.transform, "base", PrimitiveType.Cylinder, new Vector3(0f, 0.05f, 0f), new Vector3(0.5f, 0.05f, 0.5f), Vector3.zero, layer, true);
            Part(root.transform, "post", PrimitiveType.Cylinder, new Vector3(0f, PostTop / 2f, 0f), new Vector3(0.1f, PostTop / 2f, 0.1f), Vector3.zero, layer, true);
            Part(root.transform, "forkL", PrimitiveType.Cube, new Vector3(0f, PostTop + 0.08f, -0.07f), new Vector3(0.06f, 0.18f, 0.04f), new Vector3(-20f, 0f, 0f), layer, false);   // prongs front and back: the rod rests across the notch
            Part(root.transform, "forkR", PrimitiveType.Cube, new Vector3(0f, PostTop + 0.08f, 0.07f), new Vector3(0.06f, 0.18f, 0.04f), new Vector3(20f, 0f, 0f), layer, false);
            Part(root.transform, "cup", PrimitiveType.Cylinder, new Vector3(0.22f, 0.16f, 0f), new Vector3(0.12f, 0.06f, 0.12f), Vector3.zero, layer, false);
            GameObject at = new GameObject("rod");
            at.layer = layer;
            at.transform.SetParent(root.transform, false);
            at.transform.localPosition = new Vector3(0.22f, 0.2f, 0f);
            Piece piece = root.AddComponent<Piece>();
            piece.m_name = Title;
            piece.m_description = "Stand your fishing rod in it to fit parts: a line, a reel, a grip and a hook, made at the forge.";
            piece.m_category = Piece.PieceCategory.Misc;
            piece.m_groundOnly = false;
            root.AddComponent<RodStand>();
            return root;
        }

        private static void Part(Transform parent, string name, PrimitiveType shape, Vector3 at, Vector3 size, Vector3 euler, int layer, bool keepCollider)
        {
            GameObject g = GameObject.CreatePrimitive(shape);
            g.name = name;
            g.layer = layer;
            g.transform.SetParent(parent, false);
            g.transform.localPosition = at;
            g.transform.localScale = size;
            g.transform.localEulerAngles = euler;
            Collider col = g.GetComponent<Collider>();
            if (col != null && !keepCollider) DestroyImmediate(col);
        }

        private static void Dress(ObjectDB db)
        {
            if (_dressed) return;
            GameObject wood = db.GetItemPrefab("Wood");
            Renderer wr = wood != null ? wood.GetComponentInChildren<MeshRenderer>(true) : null;
            if (wr == null) return;
            _dressed = true;
            foreach (MeshRenderer r in Prefab().GetComponentsInChildren<MeshRenderer>(true)) r.sharedMaterial = wr.sharedMaterial;
        }

        // ---- in the world

        public string GetHoverName() { return Title; }
        public float GetHoverOffset() { return PostTop + 0.15f; }

        public string GetHoverText()
        {
            return Title + "\n[<color=yellow><b>$KEY_Use</b></color>] Fit rod parts";
        }

        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            if (hold || user != Player.m_localPlayer) return false;
            RodWindow.Show(this);
            return true;
        }

        public bool UseItem(Humanoid user, ItemDrop.ItemData item) { return false; }

        // the rod stands in it, upright, while you work on it
        internal void ShowRod(ItemDrop.ItemData rod)
        {
            HideRod();
            if (rod == null || rod.m_dropPrefab == null) return;
            Transform at = transform.Find("rod");
            if (at == null) return;
            // the seat (RodLook.Seat, set in the adjust mode): the foot in the cup, leaning into the fork
            at.localPosition = RodLook.Seat.Pos;
            at.localRotation = RodLook.Seat.Rot;
            Transform src = rod.m_dropPrefab.transform.Find("attach");
            if (src == null)
            {
                // never the whole item prefab here: it has a network view
                StringBuilder kids = new StringBuilder();
                foreach (Transform t in rod.m_dropPrefab.transform) kids.Append(" " + t.name);
                Plugin.Detail("[stand] the rod " + rod.m_dropPrefab.name + " has no 'attach' model to stand up; its children:" + kids);
                return;
            }
            GameObject model = Instantiate(src.gameObject, at, false);
            model.name = "standing rod";
            foreach (Collider c in model.GetComponentsInChildren<Collider>(true)) Destroy(c);
            foreach (Rigidbody b in model.GetComponentsInChildren<Rigidbody>(true)) Destroy(b);
            foreach (MonoBehaviour b in model.GetComponentsInChildren<MonoBehaviour>(true)) Destroy(b);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.SetActive(true);
            // stand it on its longest side: the long axis of its meshes points up
            Bounds b2 = new Bounds();
            bool any = false;
            StringBuilder parts = new StringBuilder();
            foreach (MeshFilter f in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (f.sharedMesh == null) continue;
                parts.Append(" " + f.name + "(" + f.sharedMesh.name + ", " + f.sharedMesh.vertexCount + " verts)");
                Bounds mb = f.sharedMesh.bounds;
                Matrix4x4 w = model.transform.worldToLocalMatrix * f.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 pt = w.MultiplyPoint3x4(corner);
                    if (!any) { b2 = new Bounds(pt, Vector3.zero); any = true; } else b2.Encapsulate(pt);
                }
            }
            if (any)
            {
                Vector3 sz = b2.size;
                Quaternion turn = Quaternion.identity;
                if (sz.x >= sz.y && sz.x >= sz.z) turn = Quaternion.Euler(0f, 0f, 90f);
                else if (sz.z >= sz.y && sz.z >= sz.x) turn = Quaternion.Euler(-90f, 0f, 0f);
                model.transform.localRotation = turn;
                // centred over the cup, the low end resting in it. Test 1 of the stand: the model has a scale of its
                // own, which the old sums left out (the rod stood beside the fork instead of in it)
                Vector3 sc = model.transform.localScale;
                Vector3 c = turn * Vector3.Scale(b2.center, sc);
                float half = Mathf.Abs((turn * Vector3.Scale(b2.extents, sc)).y);
                model.transform.localPosition = new Vector3(-c.x, half - c.y, -c.z);
                _len = half * 2f;
            }
            // for phase B: what the rod's model is made of (one mesh, or separate parts)
            Plugin.Detail("[stand] the rod " + rod.m_dropPrefab.name + " stands in the stand; size " + b2.size.ToString("0.00") + ", its scale " + model.transform.localScale.ToString("0.000") + ", meshes:" + parts);
            _shown = model;
            RodLook.Export(model, Utils.GetPrefabName(rod.m_dropPrefab.name));
            RodLook.Paint(model, rod);
        }

        private float _len;

        // where the standing rod starts and ends in the world: along the seat, so it follows the stand's turn
        // and the rod's lean (the user: "the rod has to follow the block's rotation")
        internal bool RodEnds(out Vector3 bottom, out Vector3 top)
        {
            bottom = top = transform.position;
            Transform at = transform.Find("rod");
            if (_shown == null || at == null || _len <= 0f) return false;
            bottom = at.position;
            top = at.TransformPoint(new Vector3(0f, _len, 0f));
            return true;
        }

        internal void HideRod()
        {
            if (_shown != null) Destroy(_shown);
            _shown = null;
        }

        private void OnDestroy() { HideRod(); }
    }
}
