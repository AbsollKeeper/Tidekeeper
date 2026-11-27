using UnityEngine;

namespace Tidekeeper
{
    // While you draw the rod: the cast power bar and a marker on the spot where the float will land
    // (agreed with the user, 2026-11-26: the marker is right, the metres were not, so back to "Cast power").
    internal static class CastHud
    {
        private static GUIStyle _label, _mark;
        private static Texture2D _bg, _fill, _tick, _ring, _dot;

        internal static void Draw()
        {
            float pct;
            if (!CastTweaks.Drawing(out pct)) return;
            if (_label == null || _bg == null)
            {
                _bg = FightHud.Tex(new Color(0.08f, 0.07f, 0.06f, 0.85f));
                _fill = FightHud.Tex(new Color(0.95f, 0.72f, 0.3f, 0.95f));
                _tick = FightHud.Tex(new Color(1f, 1f, 1f, 0.35f));
                _ring = FightHud.Tex(new Color(1f, 0.82f, 0.45f, 0.95f));
                _dot = FightHud.Tex(new Color(0f, 0f, 0f, 0.6f));
                _label = new GUIStyle(GUI.skin.label) { fontSize = 18, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = FightHud.Gold } };
                _mark = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, normal = { textColor = FightHud.Gold } };
            }

            // the marker where the float lands (drawn in screen pixels)
            Camera cam = Utils.GetMainCamera();
            if (CastTweaks.LastHit && cam != null)
            {
                Vector3 sp = cam.WorldToScreenPoint(CastTweaks.LastLanding);
                if (sp.z > 0f)
                {
                    float k = Screen.height / 1080f;
                    float x = sp.x, y = Screen.height - sp.y, r = 9f * k, w = 3f * k;
                    GUI.DrawTexture(new Rect(x - r - w, y - r - w, 2 * (r + w), 2 * (r + w)), _dot);
                    GUI.DrawTexture(new Rect(x - r, y - r, 2 * r, w), _ring);
                    GUI.DrawTexture(new Rect(x - r, y + r - w, 2 * r, w), _ring);
                    GUI.DrawTexture(new Rect(x - r, y - r, w, 2 * r), _ring);
                    GUI.DrawTexture(new Rect(x + r - w, y - r, w, 2 * r), _ring);
                }
            }

            // the bar under the crosshair
            float s = Screen.height / 1080f;
            Matrix4x4 old = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(s, s, 1f));
            float sw = Screen.width / s, sh = Screen.height / s;
            const float W = 340f, H = 14f;
            Rect bar = new Rect((sw - W) / 2f, sh * 0.62f, W, H);
            GUI.DrawTexture(new Rect(bar.x - 3, bar.y - 3, W + 6, H + 6), _bg);
            GUI.DrawTexture(new Rect(bar.x, bar.y, W * Mathf.Clamp01(pct), H), _fill);
            for (int i = 1; i < 4; i++) GUI.DrawTexture(new Rect(bar.x + W * i / 4f, bar.y, 1f, H), _tick);
            string say = "Cast power " + Mathf.RoundToInt(pct * 100f) + "%";
            GUI.Label(new Rect(bar.x, bar.y - 30f, W, 26f), say, _label);
            GUI.matrix = old;
        }
    }
}
