using System.Collections.Generic;
using UnityEngine;

namespace Tidekeeper
{
    // Our own icons for the rod parts (the user, 2026-11-26: "we'll have to improve the parts' icons"; they were
    // game items recoloured). Drawn in code from round shapes, each shaded like a small cylinder and outlined:
    // - Line: a wooden spool wound with cord in the metal's tint, a loose end;
    // - Reel: a metal wheel with spokes, a crank and a wooden knob;
    // - Grip: a wooden handle wrapped in metal bands, a metal pommel and collar;
    // - Hook: a metal hook with its eye and barb.
    internal static class PartIcons
    {
        private const int N = 128;

        // one round stroke: a capsule from A to B (a disc when A == B), or a ring (part of it with an arc limit)
        private class Shape
        {
            public Vector2 A, B;
            public float R;            // capsule radius, or ring thickness / 2
            public float Ring = -1f;   // > 0: a ring of this radius around A
            public float MinY = -1e9f; // ring: only the part below this y (image y grows down)
            public Color Col;
            public bool Stripes;       // cord wound around it
        }

        private static readonly Color Wood = new Color(0.52f, 0.34f, 0.2f), DarkWood = new Color(0.36f, 0.22f, 0.12f);

        private static List<Shape> Shapes(Parts.Slot s, Color metal)
        {
            List<Shape> l = new List<Shape>();
            Color cord = Color.Lerp(new Color(0.9f, 0.86f, 0.76f), metal, 0.55f);
            switch (s)
            {
                case Parts.Slot.Line:
                    l.Add(Cap(64, 38, 64, 90, 24, cord, true));                  // the wound cord
                    l.Add(Cap(34, 33, 94, 33, 7, Wood, false));                  // the spool's flanges
                    l.Add(Cap(34, 95, 94, 95, 7, Wood, false));
                    l.Add(Cap(86, 70, 100, 84, 2.6f, cord, false));              // the loose end
                    l.Add(Cap(100, 84, 108, 104, 2.6f, cord, false));
                    break;
                case Parts.Slot.Reel:
                    l.Add(Ring(58, 62, 32, 6.5f, metal));                        // the wheel
                    l.Add(Cap(58, 62, 58, 33, 3.2f, metal, false));             // spokes
                    l.Add(Cap(58, 62, 83, 77, 3.2f, metal, false));
                    l.Add(Cap(58, 62, 33, 77, 3.2f, metal, false));
                    l.Add(Cap(58, 62, 58, 62, 10f, Color.Lerp(metal, Color.white, 0.2f), false));   // the hub
                    l.Add(Cap(58, 62, 100, 100, 4.5f, metal, false));           // the crank
                    l.Add(Cap(102, 102, 102, 102, 9f, Wood, false));             // its knob
                    break;
                case Parts.Slot.Grip:
                    l.Add(Cap(40, 96, 90, 30, 14, Wood, false));                 // the handle
                    for (int i = 0; i < 4; i++)                                   // the metal bands round it
                    {
                        Vector2 c = Vector2.Lerp(new Vector2(48, 85), new Vector2(82, 41), i / 3f);
                        Vector2 across = new Vector2(66, 50).normalized * 15f;   // across the handle
                        l.Add(new Shape { A = c - across, B = c + across, R = 3.4f, Col = metal });
                    }
                    l.Add(Cap(34, 104, 34, 104, 13, metal, false));              // the pommel
                    l.Add(Cap(91, 29, 98, 20, 9, metal, false));                 // the collar at the top
                    break;
                default:
                    l.Add(Ring(64, 20, 8, 3.2f, metal));                         // the eye
                    l.Add(Cap(64, 28, 64, 84, 5f, metal, false));                // the shank
                    Shape bend = Ring(48, 84, 16, 5f, metal);                    // the bend
                    bend.MinY = 84f;
                    l.Add(bend);
                    l.Add(Cap(32, 84, 32, 64, 4.6f, metal, false));              // up to the point
                    l.Add(Cap(32, 62, 42, 74, 2.8f, metal, false));              // the barb
                    break;
            }
            return l;
        }

        private static Shape Cap(float ax, float ay, float bx, float by, float r, Color c, bool stripes)
        {
            return new Shape { A = new Vector2(ax, ay), B = new Vector2(bx, by), R = r, Col = c, Stripes = stripes };
        }

        private static Shape Ring(float cx, float cy, float radius, float half, Color c)
        {
            return new Shape { A = new Vector2(cx, cy), B = new Vector2(cx, cy), Ring = radius, R = half, Col = c };
        }

        // the distance from p to the shape's middle line
        private static float Dist(Shape sh, Vector2 p)
        {
            if (sh.Ring > 0f)
            {
                if (p.y < sh.MinY)
                {
                    // the open ends of a half ring: round caps at both sides
                    Vector2 l = sh.A + new Vector2(-sh.Ring, 0f), r = sh.A + new Vector2(sh.Ring, 0f);
                    return Mathf.Min(Vector2.Distance(p, l), Vector2.Distance(p, r));
                }
                return Mathf.Abs(Vector2.Distance(p, sh.A) - sh.Ring);
            }
            Vector2 ab = sh.B - sh.A;
            float t = ab.sqrMagnitude > 0.0001f ? Mathf.Clamp01(Vector2.Dot(p - sh.A, ab) / ab.sqrMagnitude) : 0f;
            return Vector2.Distance(p, sh.A + ab * t);
        }

        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        internal static Sprite Make(Parts.Slot s, Color metal, string name)
        {
            Sprite sp;
            if (Cache.TryGetValue(name, out sp) && sp != null) return sp;
            Texture2D t = Paint(Shapes(s, metal), 1f);
            sp = Sprite.Create(t, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f);
            sp.name = name;
            Cache[name] = sp;
            return sp;
        }

        // the empty slot: the same shape in plain white (drawn faint)
        private static readonly Dictionary<Parts.Slot, Texture2D> Empties = new Dictionary<Parts.Slot, Texture2D>();

        internal static Texture2D Empty(Parts.Slot s)
        {
            Texture2D t;
            if (Empties.TryGetValue(s, out t) && t != null) return t;
            t = Paint(Shapes(s, Color.white), 0f);
            Empties[s] = t;
            return t;
        }

        private static Texture2D Paint(List<Shape> shapes, float shade)
        {
            Color[] px = new Color[N * N];
            // two passes: every dark outline first, then every fill, so the outlines never cut across the parts
            for (int pass = 0; pass < 2; pass++)
                foreach (Shape sh in shapes)
                {
                    float grow = pass == 0 ? 3f : 0f;
                    float r = sh.R + grow;
                    float minX = Mathf.Min(sh.A.x, sh.B.x) - r - (sh.Ring > 0 ? sh.Ring : 0) - 2, maxX = Mathf.Max(sh.A.x, sh.B.x) + r + (sh.Ring > 0 ? sh.Ring : 0) + 2;
                    float minY = Mathf.Min(sh.A.y, sh.B.y) - r - (sh.Ring > 0 ? sh.Ring : 0) - 2, maxY = Mathf.Max(sh.A.y, sh.B.y) + r + (sh.Ring > 0 ? sh.Ring : 0) + 2;
                    for (int y = Mathf.Max(0, (int)minY); y < Mathf.Min(N, (int)maxY + 1); y++)
                        for (int x = Mathf.Max(0, (int)minX); x < Mathf.Min(N, (int)maxX + 1); x++)
                        {
                            Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                            float d = Dist(sh, p);
                            float a = Mathf.Clamp01(r - d + 0.5f);
                            if (a <= 0f) continue;
                            Color c;
                            if (pass == 0) c = shade > 0f ? new Color(sh.Col.r * 0.22f, sh.Col.g * 0.2f, sh.Col.b * 0.18f, 1f) : new Color(1f, 1f, 1f, 0.5f);
                            else
                            {
                                // round like a cylinder: light along the middle, darker to the sides, a little light from the top left
                                float n = Mathf.Clamp01(d / Mathf.Max(0.5f, sh.R));
                                float k = Mathf.Lerp(1f, Mathf.Lerp(0.55f, 1.18f, Mathf.Sqrt(1f - n * n)), shade);
                                k *= Mathf.Lerp(1f, 1.08f - 0.16f * (p.x + p.y) / (2f * N), shade);
                                if (sh.Stripes && shade > 0f && Mathf.Repeat(p.y + 0.35f * (p.x - 64f), 5f) < 1.4f) k *= 0.72f;   // the turns of cord
                                c = new Color(Mathf.Clamp01(sh.Col.r * k), Mathf.Clamp01(sh.Col.g * k), Mathf.Clamp01(sh.Col.b * k), 1f);
                            }
                            int i = (N - 1 - y) * N + x;   // image y goes down, the texture's up
                            Color under = px[i];
                            float outA = a + under.a * (1f - a);
                            px[i] = outA <= 0f ? under : new Color(
                                (c.r * a + under.r * under.a * (1f - a)) / outA,
                                (c.g * a + under.g * under.a * (1f - a)) / outA,
                                (c.b * a + under.b * under.a * (1f - a)) / outA, outA);
                        }
                }
            Texture2D t = new Texture2D(N, N, TextureFormat.RGBA32, false);
            t.SetPixels(px);
            t.Apply();
            t.hideFlags = HideFlags.HideAndDontSave;
            return t;
        }
    }
}
