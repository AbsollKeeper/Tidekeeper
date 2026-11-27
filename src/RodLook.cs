using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace Tidekeeper
{
    // The parts you can see on the rod (the user, 2026-11-26: "map the rod's parts so changing a part changes that
    // part's colour ... do it as we did with the drake: I map it in the 3D editor and you paint"). As Beastkeeper's
    // drake skin:
    // 1. Export: the first time you open a Rod Stand with the detailed log on, the rod's model (corners, texture
    //    coordinates, triangles and its texture) goes to BepInEx/config/Tidekeeper_models/FishingRod.json, for the
    //    painter page (editor/rod_painter.html).
    // 2. The user paints the mask there, one colour per part: red the line, green the reel, blue the grip, yellow
    //    the hook. It goes into the mod as res/rod_mask.png.
    // 3. Paint: on the rod in the stand and the one in your hand, each painted spot takes the metal of the part
    //    fitted there, keeping how light the game's texture is. Your own rod only: the others' game knows which rod
    //    you hold, not its parts.
    // Also the seat (how the rod rests in the stand), set in the adjust mode (F7 at the stand, detailed log on).
    [HarmonyPatch]
    internal static class RodLook
    {
        // ---- the seat, set in the seat editor page (editor/seat): where the rod's foot stands in the stand
        // (x across, h up, z front and back, in the stand's own metres) and how it is turned, in degrees: lean
        // (across, into the fork), tilt (front and back) and spin (round its own length)
        internal class Mark
        {
            public float X, H, Z, Lean, Tilt, Spin;
            public Mark(float x, float h, float z, float lean, float tilt, float spin) { X = x; H = h; Z = z; Lean = lean; Tilt = tilt; Spin = spin; }
            public Vector3 Pos { get { return new Vector3(X, H, Z); } }
            public Quaternion Rot { get { return Quaternion.Euler(0f, 0f, Lean) * Quaternion.Euler(Tilt, 0f, 0f) * Quaternion.Euler(0f, Spin, 0f); } }
        }
        internal static readonly Mark Seat = new Mark(0.22f, 0.2f, 0f, 3f, 0f, 0f);   // the user's seat from the seat editor, 2026-11-27 (fixed: no in-game adjusting)
        internal const float PostTop = 1.9f;   // the stand's post, from the same editor

        // ---- 3. painting. The rod's texture is a tiny shared palette, so the parts are marked on the model's
        // triangles (res/rod_parts.txt: one digit per triangle, 0 nothing, 1 line, 2 reel, 3 grip, 4 hook). The
        // mesh is split into one piece per part; a fitted part's piece gets a copy of the material in the metal.
        // The grip is two pieces: the handle (res/rod_handle.txt) and the long shaft the line runs along. With a
        // Bronze or Iron grip the shaft only is a bit dirty (res/rod_worn.png on coordinates round and along it;
        // the user: "the shaft a bit dirtier, only it, and only in bronze and iron").

        private const int Pieces = 6;   // 0 nothing, 1 line, 2 reel, 3 handle, 4 hook, 5 shaft
        private static byte[] _parts;
        private static bool[] _handle;
        private static Texture2D _worn;
        private static bool _tried;
        private static readonly Dictionary<string, Mesh> SplitOf = new Dictionary<string, Mesh>();  // original mesh (+ dirty) -> split copy
        private static readonly Dictionary<Mesh, Mesh> OriginalMesh = new Dictionary<Mesh, Mesh>(); // split copy -> original
        private static readonly Dictionary<string, Material> Mats = new Dictionary<string, Material>();
        private static readonly Dictionary<Material, Material> OriginalOf = new Dictionary<Material, Material>();
        private static readonly HashSet<string> Told = new HashSet<string>();

        private static bool Map()
        {
            if (_tried) return _parts != null;
            _tried = true;
            string text = Text("rod_parts.txt");
            if (text == null) { Plugin.Detail("[rodlook] no rod parts map in the mod: the rod keeps the game's colours"); return false; }
            _parts = new byte[text.Length];
            int[] count = new int[5];
            for (int i = 0; i < text.Length; i++)
            {
                int v = text[i] - '0';
                if (v < 0 || v > 4) v = 0;
                _parts[i] = (byte)v;
                count[v]++;
            }
            string hand = Text("rod_handle.txt");
            _handle = new bool[_parts.Length];
            bool mapped = hand != null && hand.Length == _parts.Length;
            int handles = 0;
            for (int i = 0; i < _parts.Length; i++)
            {
                _handle[i] = !mapped || hand[i] == '1';   // no handle map: all the grip is the handle
                if (_parts[i] == 3 && _handle[i]) handles++;
            }
            _worn = mapped ? Png("rod_worn.png") : null;
            Plugin.Detail("[rodlook] rod parts map: " + _parts.Length + " triangles; line " + count[1] + ", reel " + count[2] + ", grip " + count[3]
                + " (handle " + handles + "), hook " + count[4] + "; dirty shaft " + (_worn != null));
            return true;
        }

        private static string Text(string name)
        {
            using (Stream s = typeof(RodLook).Assembly.GetManifestResourceStream("Tidekeeper." + name))
                return s == null ? null : new StreamReader(s).ReadToEnd().Trim();
        }

        private static Texture2D Png(string name)
        {
            using (Stream s = typeof(RodLook).Assembly.GetManifestResourceStream("Tidekeeper." + name))
            {
                if (s == null) return null;
                byte[] data = new byte[s.Length];
                int read = 0;
                while (read < data.Length) { int n = s.Read(data, read, data.Length - read); if (n <= 0) break; read += n; }
                Texture2D t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(t, data)) { Object.Destroy(t); return null; }
                t.hideFlags = HideFlags.HideAndDontSave;
                return t;
            }
        }

        private static int GripIndex { get { return System.Array.IndexOf(Parts.Slots, Parts.Slot.Grip); } }
        internal static int MetalIndex(int tier) { return Mathf.Clamp(tier - Parts.FirstTier, 0, Parts.MetalColor.Length - 1); }
        private static int PieceOf(int t) { int p = _parts[t]; return p == 3 && !_handle[t] ? 5 : p; }

        // each part of the rod in the metal fitted there (the game's look where nothing is fitted)
        internal static void Paint(GameObject model, ItemDrop.ItemData rod)
        {
            if (model == null || rod == null || !Parts.Takes(rod) || !Map()) return;
            int[] tiers = new int[Parts.Slots.Length];
            for (int i = 0; i < tiers.Length; i++) tiers[i] = Parts.TierOn(rod, Parts.Slots[i]);
            int grip = GripIndex >= 0 ? tiers[GripIndex] : 0;
            bool dirty = grip > 0 && MetalIndex(grip) <= 1 && _worn != null;   // Bronze or Iron
            foreach (MeshFilter f in model.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh split = Split(f.sharedMesh, f.name, dirty);
                if (split == null) continue;
                Renderer r = f.GetComponent<Renderer>();
                if (r == null) continue;
                Material src = r.sharedMaterials.Length > 0 ? r.sharedMaterials[0] : null;
                if (src != null && OriginalOf.ContainsKey(src)) src = OriginalOf[src];
                if (src == null) continue;
                f.sharedMesh = split;
                r.sharedMaterials = Materials(src, tiers, dirty ? OriginalMesh[split] : null);
            }
            foreach (SkinnedMeshRenderer sk in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Mesh split = Split(sk.sharedMesh, sk.name, dirty);
                if (split == null) continue;
                Material src = sk.sharedMaterials.Length > 0 ? sk.sharedMaterials[0] : null;
                if (src != null && OriginalOf.ContainsKey(src)) src = OriginalOf[src];
                if (src == null) continue;
                sk.sharedMesh = split;
                sk.sharedMaterials = Materials(src, tiers, dirty ? OriginalMesh[split] : null);
            }
        }

        // the mesh in its pieces (Pieces). Only a mesh with as many triangles as the map (the rod the user painted);
        // any other is told once in the log and left alone. "dirty": the shaft's corners get their own copies with
        // texture coordinates round (u) and along (v) the shaft, for the dirt pattern.
        private static Mesh Split(Mesh m, string where, bool dirty)
        {
            if (m == null) return null;
            Mesh orig;
            if (OriginalMesh.TryGetValue(m, out orig)) m = orig;
            string key = m.GetInstanceID() + (dirty ? "d" : "");
            Mesh done;
            if (SplitOf.TryGetValue(key, out done) && done != null) return done;
            if (!m.isReadable || m.subMeshCount != 1)
            {
                if (Told.Add("lock" + m.name)) Plugin.Detail("[rodlook] " + where + "'s mesh " + m.name + " can't be split (readable " + m.isReadable + ", pieces " + m.subMeshCount + ")");
                return null;
            }
            int[] tri = m.triangles;
            if (tri.Length / 3 != _parts.Length)
            {
                if (Told.Add("count" + m.name)) Plugin.Detail("[rodlook] " + where + "'s mesh " + m.name + " has " + tri.Length / 3 + " triangles, the map " + _parts.Length + ": not painted");
                return null;
            }
            List<int>[] groups = new List<int>[Pieces];
            for (int g = 0; g < Pieces; g++) groups[g] = new List<int>();
            Mesh s;
            if (!dirty)
            {
                for (int t = 0; t < _parts.Length; t++) { List<int> l = groups[PieceOf(t)]; l.Add(tri[t * 3]); l.Add(tri[t * 3 + 1]); l.Add(tri[t * 3 + 2]); }
                s = Object.Instantiate(m);
                s.subMeshCount = Pieces;
                for (int g = 0; g < Pieces; g++) s.SetTriangles(groups[g], g, false);
            }
            else
            {
                List<Vector3> v = new List<Vector3>(m.vertices), n = new List<Vector3>(m.normals);
                List<Vector4> tg = new List<Vector4>(m.tangents);
                List<Vector2> uv = new List<Vector2>(m.uv);
                List<BoneWeight> bw = new List<BoneWeight>(m.boneWeights);   // the rod in the hand bends: keep its bones
                Bounds b = m.bounds;
                int ax = b.size.x >= b.size.y && b.size.x >= b.size.z ? 0 : (b.size.y >= b.size.z ? 1 : 2);
                int a1 = (ax + 1) % 3, a2 = (ax + 2) % 3;
                Vector3 c = b.center;
                float lo = float.MaxValue, hi = float.MinValue;   // the shaft's own length along the rod
                for (int t = 0; t < _parts.Length; t++)
                {
                    if (PieceOf(t) != 5) continue;
                    for (int k = 0; k < 3; k++) { float z = v[tri[t * 3 + k]][ax]; lo = Mathf.Min(lo, z); hi = Mathf.Max(hi, z); }
                }
                for (int t = 0; t < _parts.Length; t++)
                {
                    List<int> l = groups[PieceOf(t)];
                    if (PieceOf(t) != 5) { l.Add(tri[t * 3]); l.Add(tri[t * 3 + 1]); l.Add(tri[t * 3 + 2]); continue; }
                    float[] us = new float[3];
                    for (int k = 0; k < 3; k++)
                    {
                        Vector3 p = v[tri[t * 3 + k]];
                        us[k] = Mathf.Atan2(p[a2] - c[a2], p[a1] - c[a1]) / (2f * Mathf.PI) + 0.5f;
                    }
                    if (Mathf.Max(us[0], Mathf.Max(us[1], us[2])) - Mathf.Min(us[0], Mathf.Min(us[1], us[2])) > 0.5f)
                        for (int k = 0; k < 3; k++) if (us[k] < 0.5f) us[k] += 1f;   // across the seam
                    for (int k = 0; k < 3; k++)
                    {
                        int vi = tri[t * 3 + k];
                        v.Add(v[vi]);
                        if (n.Count > vi) n.Add(n[vi]);
                        if (tg.Count > vi) tg.Add(tg[vi]);
                        if (bw.Count > vi) bw.Add(bw[vi]);
                        uv.Add(new Vector2(us[k], (v[vi][ax] - lo) / Mathf.Max(0.001f, hi - lo)));
                        l.Add(v.Count - 1);
                    }
                }
                s = new Mesh();
                if (v.Count > 65000) s.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                s.SetVertices(v);
                if (n.Count == v.Count) s.SetNormals(n);
                if (tg.Count == v.Count) s.SetTangents(tg);
                s.SetUVs(0, uv);
                if (bw.Count == v.Count) { s.boneWeights = bw.ToArray(); s.bindposes = m.bindposes; }
                s.subMeshCount = Pieces;
                for (int g = 0; g < Pieces; g++) s.SetTriangles(groups[g], g, false);
                s.RecalculateBounds();
            }
            s.name = "TK " + m.name + (dirty ? " dirty" : "");
            s.hideFlags = HideFlags.HideAndDontSave;
            SplitOf[key] = s;
            OriginalMesh[s] = m;
            Plugin.Detail("[rodlook] " + where + "'s mesh " + m.name + " split into its parts" + (dirty ? ", the shaft dirty" : ""));
            return s;
        }

        // dirtyFrom: the original mesh when the shaft is dirty (its own texture coordinates tell the shaft's colour)
        private static Material[] Materials(Material src, int[] tiers, Mesh dirtyFrom)
        {
            Material[] mats = new Material[Pieces];
            mats[0] = src;
            for (int k = 0; k < 4; k++) mats[k + 1] = tiers[k] > 0 ? Metal(src, tiers[k], k + 1) : src;   // slots Line, Reel, Grip, Hook = pieces 1..4
            int grip = GripIndex >= 0 ? tiers[GripIndex] : 0;
            mats[5] = grip <= 0 ? src : (dirtyFrom != null ? Dirty(src, grip, dirtyFrom) : Metal(src, grip, 5));
            return mats;
        }

        // how each metal sits on the rod (the user: "not 100% paint, a soft mask that follows the texture; a light
        // metal sheen for high tiers, matte like leather for low ones"): how much of the metal's colour, the gloss
        // per metal: Bronze, Iron, Silver, Black metal, Eitr. k = Floor + the spot's lightness * Span
        private static readonly float[] Tint = { 0.38f, 0.42f, 0.45f, 0.5f, 0.5f };
        private static readonly float[] Floor = { 0.1f, 0.1f, 0.1f, 0.1f, 0.1f };
        private static readonly float[] Span = { 1.5f, 1.5f, 1.5f, 1.5f, 1.5f };
        private static readonly float[] Gloss = { 0.12f, 0.25f, 0.5f, 0.45f, 0.6f };
        private static readonly float[] Shine = { 0.05f, 0.25f, 0.45f, 0.5f, 0.55f };
        // a few pieces in a few metals look their own way (the user, 2026-11-27):
        // - silver on the handle: "too grey, it has to be real silver with a metal gleam"; the shaft a darker,
        //   duller silver ("silver needs some change of colour between the handle and the shaft")
        // - iron on the handle: "blacker"
        // - black metal on the line: "too green, strange": a dark, barely green line
        // - eitr on the line: "the line can glow"
        internal class Look
        {
            public float Tint, Floor, Span, Gloss, Shine, Glow;
            public Color Color;
            public string Name;
        }
        internal static Look LookOf(int mi, int piece)
        {
            Look l = new Look { Tint = Tint[mi], Floor = Floor[mi], Span = Span[mi], Gloss = Gloss[mi], Shine = Shine[mi], Color = Parts.MetalColor[mi], Name = "" };
            if (piece == 3 && mi == 2) { l.Tint = 0.8f; l.Floor = 0.78f; l.Span = 0.45f; l.Gloss = 0.8f; l.Shine = 0.85f; l.Name = "_handle"; }
            else if (piece == 5 && mi == 2) { l.Tint = 0.75f; l.Floor = 0.5f; l.Span = 0.45f; l.Gloss = 0.55f; l.Shine = 0.6f; l.Color = new Color(0.78f, 0.8f, 0.86f); l.Name = "_shaft"; }
            else if (piece == 3 && mi == 1) { l.Tint = 0.7f; l.Floor = 0.05f; l.Span = 0.8f; l.Color = new Color(0.16f, 0.16f, 0.17f); l.Gloss = 0.3f; l.Shine = 0.3f; l.Name = "_handle"; }
            else if (piece == 1 && mi == 3) { l.Tint = 0.5f; l.Color = new Color(0.17f, 0.24f, 0.19f); l.Name = "_line"; }
            else if (piece == 1 && mi == 4) { l.Tint = 0.85f; l.Floor = 0.7f; l.Span = 0.6f; l.Color = new Color(0.55f, 0.85f, 1f); l.Gloss = 0.7f; l.Shine = 0.2f; l.Glow = 1.75f; l.Name = "_line"; }
            return l;
        }

        // the material with its texture tinted toward the metal, keeping each spot's own colour and light.
        // piece: 1 line, 2 reel, 3 handle, 4 hook, 5 shaft
        internal static Material Metal(Material src, int tier, int piece)
        {
            int mi = MetalIndex(tier);
            Look l = LookOf(mi, piece);
            string key = src.GetInstanceID() + "_" + tier + l.Name;
            Material m;
            if (Mats.TryGetValue(key, out m) && m != null) return m;
            Texture source = src.mainTexture;
            if (source == null) return src;
            Color32[] px = Tinted(source, l);
            Texture2D t = new Texture2D(source.width, source.height, TextureFormat.RGBA32, true);
            t.name = "TK_Rod_" + key;
            t.SetPixels32(px);
            t.Apply(true, true);
            t.hideFlags = HideFlags.HideAndDontSave;
            m = Made(src, key, t, l.Gloss, l.Shine);
            if (l.Glow > 0f)
            {
                bool can = m.HasProperty("_EmissionColor");
                if (!can)
                {
                    // the rod's shader has no glow: the line takes the Standard shader, which has
                    Shader std = Shader.Find("Standard");
                    if (std != null) { m.shader = std; m.mainTexture = t; can = m.HasProperty("_EmissionColor"); }
                }
                if (can) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", l.Color * l.Glow); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; }
                if (Told.Add("glow" + src.shader.name)) Plugin.Detail("[rodlook] line glow on shader " + src.shader.name + ": " + can);
            }
            return m;
        }

        private static Color32[] Tinted(Texture source, Look l)
        {
            Color metal = l.Color;
            float a = l.Tint, floor = l.Floor, span = l.Span;
            Color32[] px = Copy(source, source.width, source.height);
            for (int i = 0; i < px.Length; i++)
            {
                Color32 b = px[i];
                // the metal at the spot's own lightness, mixed over the spot: the texture's detail stays
                float lum = (0.3f * b.r + 0.59f * b.g + 0.11f * b.b) / 255f;
                float k = Mathf.Min(1.2f, floor + lum * span) * 255f;
                px[i] = new Color32(
                    (byte)Mathf.Clamp(Mathf.Lerp(b.r, metal.r * k, a), 0f, 255f),
                    (byte)Mathf.Clamp(Mathf.Lerp(b.g, metal.g * k, a), 0f, 255f),
                    (byte)Mathf.Clamp(Mathf.Lerp(b.b, metal.b * k, a), 0f, 255f), b.a);
            }
            return px;
        }

        // the shaft with a Bronze or Iron grip: the colour it has now (the tinted texture where the shaft samples
        // it), a bit dirty: the grey pattern darkens it in blotches, scratches and grime toward the hand
        private const float DirtStrength = 0.9f, DirtClean = 0.8f, DirtBrown = 0.35f, DirtDull = 0.8f;
        private static readonly Color DirtColor = new Color(0.22f, 0.17f, 0.11f);
        private static Material Dirty(Material src, int tier, Mesh orig)
        {
            string key = src.GetInstanceID() + "_" + tier + "_dirty";
            Material m;
            if (Mats.TryGetValue(key, out m) && m != null) return m;
            Texture source = src.mainTexture;
            if (source == null) return src;
            int mi = MetalIndex(tier);
            Color32[] tinted = Tinted(source, LookOf(mi, 0));   // the shaft's colour before the per-piece looks
            int w = source.width, h = source.height;
            Vector2[] ouv = orig.uv;
            int[] tri = orig.triangles;
            double r = 0, g = 0, bl = 0;
            int nn = 0;
            for (int t = 0; t < _parts.Length && ouv.Length > 0; t++)
            {
                if (PieceOf(t) != 5) continue;
                for (int k = 0; k < 3; k++)
                {
                    Vector2 q = ouv[tri[t * 3 + k]];
                    int x = ((int)Mathf.Floor(q.x * w) % w + w) % w, y = ((int)Mathf.Floor(q.y * h) % h + h) % h;
                    Color32 c = tinted[y * w + x];
                    r += c.r; g += c.g; bl += c.b; nn++;
                }
            }
            if (nn == 0) return Metal(src, tier, 5);
            Color shaft = new Color((float)(r / nn) / 255f, (float)(g / nn) / 255f, (float)(bl / nn) / 255f);
            Color32[] px = _worn.GetPixels32();
            for (int i = 0; i < px.Length; i++)
            {
                float d = Mathf.Clamp(1f - DirtStrength * (DirtClean - px[i].r / 255f), 0.55f, 1.08f);
                Color c = Color.Lerp(shaft * d, DirtColor, Mathf.Clamp01((1f - d) * DirtBrown));
                px[i] = new Color32((byte)Mathf.Clamp(c.r * 255f, 0f, 255f), (byte)Mathf.Clamp(c.g * 255f, 0f, 255f), (byte)Mathf.Clamp(c.b * 255f, 0f, 255f), 255);
            }
            Texture2D tex = new Texture2D(_worn.width, _worn.height, TextureFormat.RGBA32, true);
            tex.name = "TK_Rod_" + key;
            tex.SetPixels32(px);
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.Apply(true, true);
            tex.hideFlags = HideFlags.HideAndDontSave;
            Material made = Made(src, key, tex, Gloss[mi] * DirtDull, Shine[mi] * DirtDull);
            made.mainTextureScale = Vector2.one;
            made.mainTextureOffset = Vector2.zero;
            Plugin.Detail("[rodlook] dirty shaft for tier " + tier + ", its colour " + shaft);
            return made;
        }

        private static Material Made(Material src, string key, Texture2D t, float gloss, float shine)
        {
            Material m = new Material(src);
            m.name = "TK " + src.name + " " + key;
            m.mainTexture = t;
            m.hideFlags = HideFlags.HideAndDontSave;
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", gloss);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", shine);
            if (Told.Add("shader" + src.shader.name)) Plugin.Detail("[rodlook] rod shader " + src.shader.name + ": gloss " + m.HasProperty("_Glossiness") + ", metallic " + m.HasProperty("_Metallic"));
            Mats[key] = m;
            OriginalOf[m] = src;
            return m;
        }

        // game textures can't be read: copy it on the GPU, at the given size
        private static Color32[] Copy(Texture source, int w, int h)
        {
            RenderTexture rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture prev = RenderTexture.active;
            Graphics.Blit(source, rt);
            RenderTexture.active = rt;
            Texture2D copy = new Texture2D(w, h, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            copy.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            Color32[] px = copy.GetPixels32();
            Object.Destroy(copy);
            return px;
        }

        // ---- the rod in your hand

        private static readonly FieldInfo FRightInstance = AccessTools.Field(typeof(VisEquipment), "m_rightItemInstance");

        [HarmonyPatch(typeof(VisEquipment), "SetRightHandEquipped"), HarmonyPostfix]
        private static void InHand(VisEquipment __instance, bool __result)
        {
            if (!__result || !Plugin.RodParts.Value) return;
            Player p = Player.m_localPlayer;
            if (p == null || __instance.gameObject != p.gameObject) return;
            Hand(p, __instance);
        }

        internal static void RefreshHand()
        {
            Player p = Player.m_localPlayer;
            if (p != null) Hand(p, p.GetComponent<VisEquipment>());
        }

        private static void Hand(Player p, VisEquipment ve)
        {
            if (ve == null || FRightInstance == null) return;
            GameObject inst = FRightInstance.GetValue(ve) as GameObject;
            ItemDrop.ItemData w = p.GetCurrentWeapon();
            if (inst != null && Parts.Takes(w)) Paint(inst, w);
        }

        // ---- 1. the export for the painter page

        private static bool _exported;

        internal static void Export(GameObject model, string name)
        {
            if (_exported || !Plugin.DetailedLog.Value || model == null) return;
            _exported = true;
            ExportTo(model, name, false);
        }

        // F8 with the detailed log on: the rod in your hand as it is right now (cast, bent, reeling), for the
        // painter page to check the parts map on it (the user: "load the cast rod in the editor with my map")
        internal static void Snapshot()
        {
            if (!Plugin.DetailedLog.Value || !Input.GetKeyDown(KeyCode.F8)) return;
            Player p = Player.m_localPlayer;
            VisEquipment ve = p != null ? p.GetComponent<VisEquipment>() : null;
            GameObject inst = ve != null && FRightInstance != null ? FRightInstance.GetValue(ve) as GameObject : null;
            if (inst == null) { Plugin.Log.LogInfo("[export] F8: nothing in your right hand"); return; }
            StringBuilder what = new StringBuilder();
            foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(true))
            {
                Mesh m = r is SkinnedMeshRenderer ? ((SkinnedMeshRenderer)r).sharedMesh : (r.GetComponent<MeshFilter>() != null ? r.GetComponent<MeshFilter>().sharedMesh : null);
                what.Append(" " + r.GetType().Name + " " + r.name + (m != null ? "(" + m.name + ", " + m.vertexCount + " verts, " + (m.isReadable ? (m.triangles.Length / 3).ToString() : "?") + " tris)" : "") + (r.enabled && r.gameObject.activeInHierarchy ? "" : " [hidden]"));
            }
            Plugin.Log.LogInfo("[export] F8: in your hand " + inst.name + ":" + what);
            ExportTo(inst, "FishingRod_cast", true);
        }

        private static void ExportTo(GameObject model, string name, bool overwrite)
        {
            string dir = Path.Combine(BepInEx.Paths.ConfigPath, "Tidekeeper_models");
            string file = Path.Combine(dir, name + ".json");
            if (!overwrite && File.Exists(file)) return;
            try
            {
                StringBuilder sb = new StringBuilder("{\"name\":\"" + name + "\",\"parts\":[");
                bool first = true;
                foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
                {
                    if (!r.enabled || !r.gameObject.activeInHierarchy) continue;
                    Mesh mesh = null;
                    Matrix4x4 mx = model.transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
                    SkinnedMeshRenderer sk = r as SkinnedMeshRenderer;
                    if (sk != null)
                    {
                        // as it is posed right now, with the triangles in the game's own order
                        Mesh keep = sk.sharedMesh, orig;
                        if (keep == null) continue;
                        if (OriginalMesh.TryGetValue(keep, out orig)) sk.sharedMesh = orig;
                        mesh = new Mesh();
                        sk.BakeMesh(mesh);
                        sk.sharedMesh = keep;
                        mx = model.transform.worldToLocalMatrix * Matrix4x4.TRS(r.transform.position, r.transform.rotation, Vector3.one);
                    }
                    else if (r is MeshRenderer)
                    {
                        MeshFilter f = r.GetComponent<MeshFilter>();
                        Mesh m = f != null ? f.sharedMesh : null, orig;
                        if (m != null && OriginalMesh.TryGetValue(m, out orig)) m = orig;
                        mesh = Readable(m);
                    }
                    if (mesh == null || mesh.vertexCount == 0) continue;
                    if (!first) sb.Append(",");
                    first = false;
                    Vector3[] v = mesh.vertices;
                    Vector2[] uv = mesh.uv;
                    int[] tri = mesh.triangles;
                    sb.Append("{\"name\":\"").Append(r.name).Append("\",\"v\":[");
                    for (int i = 0; i < v.Length; i++) { Vector3 q = mx.MultiplyPoint3x4(v[i]); if (i > 0) sb.Append(","); sb.Append(F(q.x)).Append(",").Append(F(q.y)).Append(",").Append(F(q.z)); }
                    sb.Append("],\"uv\":[");
                    for (int i = 0; i < uv.Length; i++) { if (i > 0) sb.Append(","); sb.Append(F(uv[i].x)).Append(",").Append(F(uv[i].y)); }
                    sb.Append("],\"t\":[");
                    for (int i = 0; i < tri.Length; i++) { if (i > 0) sb.Append(","); sb.Append(tri[i]); }
                    Material mat = r.sharedMaterials.Length > 0 ? r.sharedMaterials[0] : null, om;
                    if (mat != null && OriginalOf.TryGetValue(mat, out om)) mat = om;
                    Texture tex = mat != null ? mat.mainTexture : null;
                    sb.Append("],\"texW\":").Append(tex != null ? tex.width : 0).Append(",\"texH\":").Append(tex != null ? tex.height : 0);
                    sb.Append(",\"tex\":\"").Append(PngData(tex)).Append("\"}");
                }
                sb.Append("]}");
                if (first) { Plugin.Log.LogWarning("[export] " + name + ": no readable mesh"); return; }
                Directory.CreateDirectory(dir);
                File.WriteAllText(file, sb.ToString());
                Plugin.Log.LogInfo("[export] " + name + " saved for the painter: " + file);
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("[export] " + name + ": " + e); }
        }

        // the game's meshes are often locked for reading: bake a copy through a skinned renderer then
        private static Mesh Readable(Mesh m)
        {
            if (m == null) return null;
            if (m.isReadable) return m;
            GameObject tmp = null;
            try
            {
                tmp = new GameObject("TK_ExportTmp");
                SkinnedMeshRenderer sk = tmp.AddComponent<SkinnedMeshRenderer>();
                sk.sharedMesh = m;
                Mesh baked = new Mesh();
                sk.BakeMesh(baked);
                Plugin.Log.LogInfo("[export] the rod's mesh is locked; baked copy: " + baked.vertexCount + " corners");
                return baked.vertexCount > 0 ? baked : null;
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("[export] the rod's mesh is locked and could not be baked: " + e.Message); return null; }
            finally { if (tmp != null) Object.Destroy(tmp); }
        }

        private static string PngData(Texture tex)
        {
            if (tex == null) return "";
            int w = Mathf.Min(2048, tex.width), h = Mathf.Min(2048, tex.height);
            RenderTexture rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture prev = RenderTexture.active;
            Graphics.Blit(tex, rt);
            RenderTexture.active = rt;
            Texture2D t = new Texture2D(w, h, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            t.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            byte[] png = ImageConversion.EncodeToPNG(t);
            Object.Destroy(t);
            return "data:image/png;base64," + System.Convert.ToBase64String(png);
        }

        private static string F(float v) { return v.ToString("0.#####", CultureInfo.InvariantCulture); }
    }
}
