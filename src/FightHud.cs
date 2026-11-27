using UnityEngine;

namespace Tidekeeper
{
    // The tension bar under the crosshair while your fish is on the line, and the card while it hangs from the rod.
    // Look from our window standard (COMO-FAZEMOS-MODS.md 7b, the Recipe Book).
    internal static class FightHud
    {
        private static GUIStyle _label, _small, _hint, _title, _key, _keyText, _pct;
        private static Texture2D _bg, _panel, _slack, _ok, _warn, _top, _mark, _keyBg, _line, _good, _zoneGreen, _zoneRed, _needle;

        internal static readonly Color Gold = new Color(1f, 0.82f, 0.45f);
        internal static readonly Color Text = new Color(0.92f, 0.9f, 0.85f);
        internal static readonly Color Grey = new Color(0.7f, 0.68f, 0.62f);

        private static void Styles()
        {
            if (_label != null && _bg != null) return;
            _bg = Tex(new Color(0.08f, 0.07f, 0.06f, 0.94f));
            _panel = Tex(new Color(0f, 0f, 0f, 0.35f));
            _slack = Tex(new Color(0.55f, 0.55f, 0.55f, 0.9f));
            _ok = Tex(new Color(0.95f, 0.72f, 0.3f, 0.95f));
            _warn = Tex(new Color(1f, 0.45f, 0.15f, 0.95f));
            _top = Tex(new Color(0.9f, 0.12f, 0.08f, 1f));
            _mark = Tex(new Color(1f, 1f, 1f, 0.5f));
            _good = Tex(new Color(0.5f, 0.85f, 0.35f, 0.95f));
            _zoneGreen = Tex(new Color(0.3f, 0.6f, 0.25f, 0.35f));
            _zoneRed = Tex(new Color(0.7f, 0.15f, 0.1f, 0.35f));
            _needle = Tex(new Color(1f, 1f, 1f, 0.95f));
            _keyBg = Tex(new Color(0.95f, 0.72f, 0.3f, 0.85f));
            _line = Tex(new Color(1f, 0.82f, 0.45f, 0.35f));
            _label = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = Gold } };
            _small = new GUIStyle(GUI.skin.label) { fontSize = 14, alignment = TextAnchor.MiddleRight, normal = { textColor = Text } };
            _pct = new GUIStyle(_small) { alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.Bold };
            _hint = new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.MiddleCenter, normal = { textColor = Grey } };
            _title = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = Gold } };
            _key = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.black } };
            _keyText = new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.MiddleLeft, normal = { textColor = Text } };
        }

        internal static void Draw()
        {
            FightState st = Fight.Shown;
            if (st == null || Player.m_localPlayer == null) return;
            Styles();
            float s = Screen.height / 1080f;
            Matrix4x4 old = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(s, s, 1f));
            float sw = Screen.width / s, sh = Screen.height / s;

            if (st.Hanging) { DrawHang(st, sw, sh); DrawBanner(st, sw, sh, s); GUI.matrix = old; return; }

            const float W = 440f, H = 20f;
            Rect bar = new Rect((sw - W) / 2f, sh * 0.62f, W, H);
            if (Time.time < Fight.ShakeUntil) { bar.x += UnityEngine.Random.Range(-4f, 4f); bar.y += UnityEngine.Random.Range(-3f, 3f); }   // jitters with the camera
            GUI.DrawTexture(new Rect(bar.x - 4, bar.y - 4, W + 8, H + 8), _bg);

            // the zones: grey slack, green (the line comes in), red (too much)
            float g0 = Fight.GreenFrom, r0 = Fight.RedFrom;
            GUI.DrawTexture(new Rect(bar.x + W * g0, bar.y, W * (r0 - g0), H), _zoneGreen);
            GUI.DrawTexture(new Rect(bar.x + W * r0, bar.y, W * (1f - r0), H), _zoneRed);
            float t = Mathf.Clamp01(st.Tension);
            Texture2D fill = t < g0 ? _slack : (t < r0 ? _good : (t >= 1f ? _top : _warn));
            GUI.DrawTexture(new Rect(bar.x, bar.y + 4f, W * t, H - 8f), fill);
            GUI.DrawTexture(new Rect(bar.x + W * t - 2f, bar.y - 3f, 4f, H + 6f), _needle);

            string say;
            Color c = Gold;
            if (st.OverTime > 0f) { say = "Ease off!"; c = new Color(1f, 0.3f, 0.2f); }
            else if (st.Freeing || st.SnagTime > 0.6f) { say = "Snagged! Keep reeling to pull it free"; c = new Color(1f, 0.75f, 0.35f); }
            else if (st.Phase == 3) { say = "Head shake! Light taps"; c = new Color(1f, 0.85f, 0.3f); }
            else if (st.Phase == 4) { say = "It's swimming at you! Reel in fast!"; c = new Color(0.45f, 0.85f, 1f); }
            else if (st.Phase == 1) { say = st.Reeling ? "Surge! Let go!" : "Surge! Wait for it..."; c = new Color(1f, 0.5f, 0.25f); }
            else if (t >= r0) { say = "Too tight: ease off"; c = new Color(1f, 0.45f, 0.2f); }
            else if (t < g0) { say = st.SlackTime > 1.5f ? "Slack line: reel in!" : "Line is loose: reel in"; c = new Color(0.8f, 0.8f, 0.8f); }
            else if (st.Phase == 2) { say = st.Reeling ? "Tired: keep reeling!" : "Tired: reel in fast!"; c = new Color(0.6f, 1f, 0.5f); }
            else say = st.Reeling ? "Reeling in..." : "Reel in";
            _label.normal.textColor = c;
            GUI.Label(new Rect(bar.x, bar.y - 34f, W, 30f), say, _label);
            // (test 11: the "Tension N%" label was removed, the user: it is not the real line strain)
            GUI.Label(new Rect(bar.x, bar.y + H + 4f, W, 22f), st.Line.ToString("0.0") + " m", _small);

            GUI.matrix = old;
        }

        // the fish on the rod tip: a small card in the window style, with its name, level, the two choices and the time left
        private static void DrawHang(FightState st, float sw, float sh)
        {
            const float W = 380f, H = 200f;
            Rect box = new Rect((sw - W) / 2f, sh * 0.8f, W, H);
            GUI.DrawTexture(box, _bg);
            GUI.DrawTexture(box, _bg);   // twice, so it is solid (window standard)
            GUI.DrawTexture(new Rect(box.x, box.y, W, 2f), _line);

            string name = st.Fish != null ? Localization.instance.Localize(st.Fish.GetHoverName()) : "Fish";
            GUI.Label(new Rect(box.x, box.y + 10f, W, 30f), name, _title);
            GUI.Label(new Rect(box.x, box.y + 38f, W, 18f), "Level " + st.Quality + "  -  " + st.LenCm.ToString("0") + " cm  -  " + Journal.Weight(st.Kg), _hint);
            // the log step: a first catch or a new best, so you can keep it or let it go for the record
            if (st.FirstCatch || st.NewRecord)
            {
                _label.normal.textColor = Gold;
                GUI.Label(new Rect(box.x, box.y + 58f, W, 26f), st.FirstCatch ? "First one in the log!" : "New record!", _label);
            }

            Rect inner = new Rect(box.x + 14f, box.y + 92f, W - 28f, 64f);
            GUI.DrawTexture(inner, _panel);
            if (Time.time - st.HangStart < 0.7f)
                GUI.Label(new Rect(inner.x, inner.y, inner.width, inner.height), "Lifting...", _hint);
            else
            {
                float half = inner.width / 2f;
                Choice(new Rect(inner.x + 10f, inner.y + 18f, half - 14f, 28f), Localization.instance.Localize("$KEY_Use"), "Keep it");
                Choice(new Rect(inner.x + half + 4f, inner.y + 18f, half - 14f, 28f), Localization.instance.Localize("$KEY_Hide"), "Let it go");
            }

            float left = Mathf.Clamp01(1f - (Time.time - st.HangStart) / Fight.HangSeconds);
            bool thrash = Time.time - st.HangStart > Fight.ThrashAfter;
            Rect timer = new Rect(box.x + 14f, box.y + 168f, W - 28f, 8f);
            GUI.DrawTexture(timer, _panel);
            GUI.DrawTexture(new Rect(timer.x, timer.y, timer.width * left, timer.height), thrash ? _warn : _ok);
            GUI.Label(new Rect(box.x, box.y + 178f, W, 18f), thrash ? "It's wriggling off the hook!" : "Decide before it wriggles free", _hint);
        }

        // a first catch or a new record: a big golden banner near the top with the fish's own icon. It pops in,
        // holds for a few seconds and fades out (the card keeps the line)
        private static GUIStyle _banner, _bannerSub;

        private static void DrawBanner(FightState st, float sw, float sh, float s)
        {
            float t = Time.time - st.BannerAt;
            if (t < 0f || t > 5f || !(st.FirstCatch || st.NewRecord)) return;
            if (_banner == null)
            {
                _banner = new GUIStyle(GUI.skin.label) { fontSize = 46, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = Gold } };
                _bannerSub = new GUIStyle(GUI.skin.label) { fontSize = 22, alignment = TextAnchor.MiddleCenter, normal = { textColor = Text } };
            }
            float alpha = t < 4f ? 1f : 1f - (t - 4f);
            // the user: "a wobble, growing and shrinking and tilting left and right, smooth and well done".
            // In: 0.45 s from nothing with a small overshoot (ease-out-back). Then a slow breathing scale and a
            // gentle rocking tilt on two unrelated speeds, so it never looks like a loop; both ease in after the pop.
            float pop;
            if (t < 0.45f)
            {
                float u = t / 0.45f - 1f;
                const float back = 1.9f;
                pop = 1f + (back + 1f) * u * u * u + back * u * u;   // ease-out-back: 0 -> ~1.1 -> 1
            }
            else pop = 1f;
            float settle = Mathf.SmoothStep(0f, 1f, (t - 0.3f) / 0.6f);
            float breathe = 1f + 0.045f * Mathf.Sin(t * 3.1f) * settle;
            float tilt = (4.5f * Mathf.Sin(t * 2.3f) + 1.2f * Mathf.Sin(t * 5.7f + 1f)) * settle;
            Color keep = GUI.color;
            Matrix4x4 m = GUI.matrix;
            Vector2 centre = new Vector2(sw / 2f, sh * 0.2f);
            Vector2 pivot = new Vector2(centre.x * s, centre.y * s);
            GUIUtility.ScaleAroundPivot(new Vector2(pop * breathe, pop * breathe), pivot);
            GUIUtility.RotateAroundPivot(tilt, pivot);

            const float W = 620f, H = 150f;
            Rect box = new Rect(centre.x - W / 2f, centre.y - H / 2f, W, H);
            GUI.color = new Color(1f, 1f, 1f, alpha * 0.9f);
            GUI.DrawTexture(box, _bg);
            GUI.DrawTexture(new Rect(box.x, box.y, W, 3f), _keyBg);
            GUI.DrawTexture(new Rect(box.x, box.y + H - 3f, W, 3f), _keyBg);
            GUI.color = new Color(1f, 1f, 1f, alpha);
            ItemDrop d = st.Fish != null ? st.Fish.GetComponent<ItemDrop>() : null;
            Sprite icon = d != null ? d.m_itemData.GetIcon() : null;
            if (icon != null)
            {
                Rect ir = new Rect(box.x + 24f, box.y + 23f, 104f, 104f);
                Texture tx = icon.texture;
                Rect uv = new Rect(icon.textureRect.x / tx.width, icon.textureRect.y / tx.height, icon.textureRect.width / tx.width, icon.textureRect.height / tx.height);
                GUI.DrawTextureWithTexCoords(ir, tx, uv);
            }
            float tx0 = box.x + 140f;
            GUI.Label(new Rect(tx0, box.y + 22f, W - 160f, 60f), st.FirstCatch ? "NEW FISH!" : "NEW RECORD!", _banner);
            string name = st.Fish != null ? Localization.instance.Localize(st.Fish.GetHoverName()) : "Fish";
            GUI.Label(new Rect(tx0, box.y + 84f, W - 160f, 30f), name + "  -  " + st.LenCm.ToString("0") + " cm  -  " + Journal.Weight(st.Kg), _bannerSub);
            GUI.color = keep;
            GUI.matrix = m;
        }

        private static void Choice(Rect r, string key, string what)
        {
            float kw = Mathf.Max(30f, _key.CalcSize(new GUIContent(key)).x + 12f);
            GUI.DrawTexture(new Rect(r.x, r.y, kw, r.height), _keyBg);
            GUI.Label(new Rect(r.x, r.y, kw, r.height), key, _key);
            GUI.Label(new Rect(r.x + kw + 8f, r.y, r.width - kw - 8f, r.height), what, _keyText);
        }

        internal static Texture2D Tex(Color c)
        {
            Texture2D t = new Texture2D(1, 1);
            t.SetPixel(0, 0, c);
            t.Apply();
            t.hideFlags = HideFlags.HideAndDontSave;   // else the game's texture clean-up deletes it (window standard 7b)
            return t;
        }
    }
}
