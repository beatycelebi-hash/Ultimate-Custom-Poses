// MacTools — speech bubbles / captions and the one-click sticker pack.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MacTools
{
    public partial class Tools
    {
        // ---------- caption state ----------
        string _capText = "";
        int _capMode = 0;              // 0 = none, 3 = meme caption at the bottom
        float _capSize = 1f;
        Vector2 _capOff = new Vector2(1.55f, 0.55f);   // bubble centre relative to the face centre, in face heights (y up)
        bool _editing, _textHooked, _dragBubble, _stickerOutline = true, _stickerCaption = true, _busy;
        int _capLayer;                 // 1/2: draw only the caption on black/white (for alpha extraction)
        Rect _bubbleGui;               // last drawn bubble rect, GUI coords
        Vector2 _dragBubbleOff;
        Texture2D _tailTex; string _tailKey;
        static readonly string[] CapModes = { Lang.T("Без текста"), Lang.T("Пузырь речи"), Lang.T("Пузырь мыслей"), Lang.T("Подпись снизу") };
        static readonly string[] Phrases = { Lang.T("Привет!"), Lang.T("Ня~"), Lang.T("Мяу?"), Lang.T("Хозяин~"), Lang.T("Скучаю..."), Lang.T("Ой!"), Lang.T("Хм?"), Lang.T("Люблю <3"), Lang.T("Не смотри!"), Lang.T("Бип-буп"), Lang.T("Я занята"), Lang.T("Ещё!") };

        bool CaptionOn { get { return _capMode == 3 && _memeText.Trim().Length > 0; } }
        string _memeText = "";

        // ---------- text input (IMGUI TextField is stripped from the game) ----------
        void CaptionUpdate()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            if (!_textHooked) { kb.onTextInput += OnTextInput; _textHooked = true; }
            if (!_editing) return;
            if (kb.backspaceKey.wasPressedThisFrame) { if (_editTarget == 1) { if (_memeText.Length > 0) _memeText = _memeText.Substring(0, _memeText.Length - 1); } else if (_capText.Length > 0) _capText = _capText.Substring(0, _capText.Length - 1); }
            if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) { _editing = false; if (_editTarget == 0 && _capText.Trim().Length > 0) SayInGame(_capText); }
            if (kb.escapeKey.wasPressedThisFrame) _editing = false;
            if ((kb.leftCommandKey.isPressed || kb.rightCommandKey.isPressed || kb.ctrlKey.isPressed) && kb.vKey.wasPressedThisFrame)
            {
                var clip = GUIUtility.systemCopyBuffer;
                if (!string.IsNullOrEmpty(clip)) { clip = clip.Replace("\r", "").Replace("\n", " "); if (_editTarget == 1) _memeText += clip; else _capText += clip; }
            }
        }

        void OnTextInput(char ch)
        {
            if (!_editing) return;
            var kb = Keyboard.current;
            if (kb != null && (kb.leftCommandKey.isPressed || kb.rightCommandKey.isPressed || kb.ctrlKey.isPressed)) return;
            if (ch < 32 || ch == 127) return;        // control keys handled in CaptionUpdate
            if (_editTarget == 1) { if (_memeText.Length < 140) _memeText += ch; } else if (_capText.Length < 140) _capText += ch;
        }

        // ---------- text measuring / drawing ----------
        GUIStyle _capStyle;
        Font CapFont()
        {
            if (_capStyle == null) _capStyle = new GUIStyle(GUI.skin.label);
            return _capStyle.font ?? GUI.skin.font;
        }
        float TextWidth(string s, int size)
        {
            var f = CapFont();
            if (f == null) return s.Length * size * 0.55f;
            f.RequestCharactersInTexture(s, size);
            float w = 0;
            foreach (var ch in s) { CharacterInfo ci; w += f.GetCharacterInfo(ch, out ci, size) ? ci.advance : size * 0.5f; }
            return w;
        }
        List<string> Wrap(string text, int size, float maxW)
        {
            var lines = new List<string>(); var cur = "";
            foreach (var word in text.Split(' '))
            {
                if (word.Length == 0) continue;
                var tryLine = cur.Length == 0 ? word : cur + " " + word;
                if (cur.Length > 0 && TextWidth(tryLine, size) > maxW) { lines.Add(cur); cur = word; }
                else cur = tryLine;
            }
            if (cur.Length > 0) lines.Add(cur);
            if (lines.Count == 0) lines.Add("");
            return lines;
        }
        void DrawLines(List<string> lines, float cx, float top, int size, float lineH, Color col, float outline)
        {
            _capStyle.fontSize = size;
            for (int i = 0; i < lines.Count; i++)
            {
                float w = TextWidth(lines[i], size);
                var r = new Rect(cx - w / 2 - 2, top + i * lineH, w + size, lineH + size * 0.5f);
                if (outline > 0)
                {
                    _capStyle.normal.textColor = Color.black;
                    for (int k = 0; k < 8; k++)
                    {
                        float a = k * 0.785398f;
                        GUI.Label(new Rect(r.x + Mathf.Cos(a) * outline, r.y + Mathf.Sin(a) * outline, r.width, r.height), lines[i], _capStyle);
                    }
                }
                _capStyle.normal.textColor = col;
                GUI.Label(r, lines[i], _capStyle);
            }
        }

        static void Round(Rect r, Color c, float radius)
        {
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, c, 0, radius);
        }

        // ---------- the overlay ----------
        Rect _faceCache; float _faceAt;
        Rect FaceRect(Live2DController c)   // screen px, y up
        {
            if (Time.unscaledTime < _faceAt) return _faceCache;
            _faceAt = Time.unscaledTime + 0.05f;
            _faceCache = DrawablesRect(c, "SkinFace");
            return _faceCache;
        }

        Rect DrawablesRect(Live2DController c, string id)
        {
            var cam = Camera.main;
            if (cam == null || c == null) return new Rect();
            float x0 = 1e9f, y0 = 1e9f, x1 = -1e9f, y1 = -1e9f;
            foreach (var dr in c.Model.Drawables)
            {
                if (dr == null || dr.Id != id) continue;
                var vs = dr.VertexPositions; var tr = dr.transform;
                if (vs == null) continue;
                for (int i = 0; i < vs.Length; i++)
                {
                    var sp = cam.WorldToScreenPoint(tr.TransformPoint(vs[i]));
                    if (sp.x < x0) x0 = sp.x; if (sp.x > x1) x1 = sp.x; if (sp.y < y0) y0 = sp.y; if (sp.y > y1) y1 = sp.y;
                }
            }
            return x1 > x0 ? Rect.MinMaxRect(x0, y0, x1, y1) : new Rect();
        }

        // Called first in OnGUI with the identity matrix (screen pixels).
        void CaptionGUI()
        {
            var e = Event.current;
            if (_capLayer != 0 && e.type == EventType.Repaint)
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture, ScaleMode.StretchToFill, false, 0, _capLayer == 1 ? Color.black : Color.white, 0, 0);
            if (!CaptionOn) { _bubbleGui = new Rect(); return; }
            var c = Current();
            if (_capStyle == null) CapFont();
            var vp = GameViewport();
            float H = Screen.height;
            {
                int size = Mathf.Clamp((int)(vp.height * 0.06f * _capSize), 12, 400);
                var lines = Wrap(_memeText, size, vp.width * 0.9f);
                float lh = size * 1.25f;
                float top = (H - vp.yMin) - vp.height * 0.04f - lines.Count * lh;
                _bubbleGui = new Rect(vp.xMin, top, vp.width, lines.Count * lh);
                if (e.type == EventType.Repaint) DrawLines(lines, vp.center.x, top, size, lh, Color.white, Mathf.Max(2, size * 0.08f));
                return;
            }
            _bubbleGui = new Rect();
        }

        static Vector2 ClosestOnRect(Rect r, Vector2 p)
        {
            var c = r.center; var d = p - c;
            float sx = d.x != 0 ? (r.width / 2) / Mathf.Abs(d.x) : 1e9f, sy = d.y != 0 ? (r.height / 2) / Mathf.Abs(d.y) : 1e9f;
            return c + d * Mathf.Min(1f, Mathf.Min(sx, sy));
        }

        // Speech-bubble tail: a triangle from the bubble edge towards the mouth, rasterised into a texture.
        void DrawTail(Rect br, Vector2 mouth, int fs, float ol)
        {
            var c = br.center;
            var inner = new Rect(br.x + br.height * 0.3f, br.y + br.height * 0.3f, br.width - br.height * 0.6f, br.height * 0.4f);
            if (br.Contains(mouth)) return;
            var baseC = ClosestOnRect(inner, mouth);
            var edge = ClosestOnRect(br, mouth);
            var dir = (mouth - edge); float dist = dir.magnitude; if (dist < 1) return;
            dir /= dist;
            var apex = edge + dir * Mathf.Min(dist * 0.6f, fs * 2.2f);
            var perp = new Vector2(-dir.y, dir.x) * fs * 0.55f;
            var a = baseC + perp; var b = baseC - perp;
            float minX = Mathf.Min(a.x, Mathf.Min(b.x, apex.x)) - ol * 2, minY = Mathf.Min(a.y, Mathf.Min(b.y, apex.y)) - ol * 2;
            float maxX = Mathf.Max(a.x, Mathf.Max(b.x, apex.x)) + ol * 2, maxY = Mathf.Max(a.y, Mathf.Max(b.y, apex.y)) + ol * 2;
            int w = Mathf.Clamp((int)(maxX - minX) + 1, 2, 1024), h = Mathf.Clamp((int)(maxY - minY) + 1, 2, 1024);
            string key = (int)a.x + "," + (int)a.y + "," + (int)b.x + "," + (int)b.y + "," + (int)apex.x + "," + (int)apex.y + "," + (int)ol;
            if (key != _tailKey || _tailTex == null)
            {
                if (_tailTex == null || _tailTex.width != w || _tailTex.height != h) { if (_tailTex != null) Destroy(_tailTex); _tailTex = new Texture2D(w, h, TextureFormat.RGBA32, false); }
                var px = new Color32[w * h];
                var A = a - new Vector2(minX, minY); var B = b - new Vector2(minX, minY); var P = apex - new Vector2(minX, minY);
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        var q = new Vector2(x + 0.5f, y + 0.5f);
                        float sd = TriSignedDist(q, A, B, P);      // <0 inside
                        float aOut = Mathf.Clamp01(0.5f - (sd - ol));   // outline coverage
                        float aIn = Mathf.Clamp01(0.5f - sd);           // inner white
                        byte g = (byte)(255 * aIn);
                        // texture rows are bottom-up, GUI is top-down
                        px[(h - 1 - y) * w + x] = new Color32(g, g, g, (byte)(255 * aOut));
                    }
                _tailTex.SetPixels32(px); _tailTex.Apply();
                _tailKey = key;
            }
            GUI.DrawTexture(new Rect(minX, minY, w, h), _tailTex);
        }

        static float SegDist(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a; float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
            return (p - (a + ab * t)).magnitude;
        }
        static float Cross(Vector2 a, Vector2 b) { return a.x * b.y - a.y * b.x; }
        static float TriSignedDist(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d = Mathf.Min(SegDist(p, a, b), Mathf.Min(SegDist(p, b, c), SegDist(p, c, a)));
            float s1 = Cross(b - a, p - a), s2 = Cross(c - b, p - b), s3 = Cross(a - c, p - c);
            bool inside = (s1 >= 0 && s2 >= 0 && s3 >= 0) || (s1 <= 0 && s2 <= 0 && s3 <= 0);
            return inside ? -d : d;
        }

        // ---------- caption as an RGBA layer (draw on black, then on white, solve for alpha) ----------
        Color32[] _layer;
        System.Collections.IEnumerator CaptionLayerCo()
        {
            _layer = null;
            if (!CaptionOn) yield break;
            Texture2D a = null, b = null;
            _capLayer = 1; yield return null; yield return new WaitForEndOfFrame();
            a = ScreenCapture.CaptureScreenshotAsTexture();
            _capLayer = 2; yield return null; yield return new WaitForEndOfFrame();
            b = ScreenCapture.CaptureScreenshotAsTexture();
            _capLayer = 0;
            if (a == null || b == null || a.width != Screen.width || b.width != a.width) yield break;
            var pa = a.GetPixels32(); var pb = b.GetPixels32();
            var o = new Color32[pa.Length];
            for (int i = 0; i < pa.Length; i++)
            {
                int diff = ((pb[i].r - pa[i].r) + (pb[i].g - pa[i].g) + (pb[i].b - pa[i].b)) / 3;
                int al = Mathf.Clamp(255 - diff, 0, 255);
                if (al == 0) continue;
                o[i] = new Color32((byte)Math.Min(255, pa[i].r * 255 / al), (byte)Math.Min(255, pa[i].g * 255 / al), (byte)Math.Min(255, pa[i].b * 255 / al), (byte)al);
            }
            Destroy(a); Destroy(b);
            _layer = o;
        }

        // Composite a screen-sized straight-alpha layer over a k-times bigger premultiplied/opaque image.
        static void CompositeLayer(Color32[] dst, int w, int h, Color32[] layer, int lw, int lh)
        {
            if (layer == null || layer.Length != lw * lh) return;
            for (int y = 0; y < h; y++)
            {
                int ly = Mathf.Min(lh - 1, y * lh / h);
                for (int x = 0; x < w; x++)
                {
                    var s = layer[ly * lw + Mathf.Min(lw - 1, x * lw / w)];
                    if (s.a == 0) continue;
                    var d = dst[y * w + x]; int ia = 255 - s.a;
                    dst[y * w + x] = new Color32((byte)((s.r * s.a + d.r * ia) / 255), (byte)((s.g * s.a + d.g * ia) / 255), (byte)((s.b * s.a + d.b * ia) / 255), (byte)Math.Min(255, s.a + d.a * ia / 255));
                }
            }
        }

        // ---------- sticker pack ----------
        RectInt StickerRegion(Live2DController c, bool withCaption)
        {
            var F = FaceRect(c);
            Rect R;
            if (F.width > 0)
            {
                float top = F.yMax + F.height * 0.85f, bottom = F.yMin - F.height * 0.95f;
                float half = Mathf.Max(F.width * 1.45f, (top - bottom) * 0.5f);
                R = Rect.MinMaxRect(F.center.x - half, bottom, F.center.x + half, top);
            }
            else
            {
                var C = CharScreenRect(c); if (C.width <= 0) return new RectInt();
                R = Rect.MinMaxRect(C.xMin, C.yMax - C.height * 0.35f, C.xMax, C.yMax);
            }
            var gb = GameBubbleRect();
            if (withCaption && gb.width > 0)
            {
                float m = 12;
                var by = Rect.MinMaxRect(gb.xMin - m, gb.yMin - m, gb.xMax + m, gb.yMax + m);
                R = Rect.MinMaxRect(Mathf.Min(R.xMin, by.xMin), Mathf.Min(R.yMin, by.yMin), Mathf.Max(R.xMax, by.xMax), Mathf.Max(R.yMax, by.yMax));
            }
            return new RectInt((int)R.xMin, (int)R.yMin, (int)R.width, (int)R.height);
        }

        System.Collections.IEnumerator StickersCo()
        {
            var c = Current();
            if (c == null) { Say(Lang.T("Нет модели на экране")); yield break; }
            var dir = Path.Combine(_shotDir, Lang.T("Стикеры ") + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss"));
            Directory.CreateDirectory(dir);
            bool withCap = _stickerCaption && GameBubbleShown();
            // stash state
            var lk = LocksFor(c);
            var savedLocks = new Dictionary<string, float>(lk);
            var savedAnims = new List<string>(_animOn);
            bool sFollow = _follow, sSmooth = _smooth, sSlide = _slide, wasPhoto = _photo, wasShow = _show;
            float sZoom = _zoom; Vector2 sPan = _pan;
            _animOn.Clear(); _follow = false; _slide = false; _smooth = false; _show = false; _busy = true; _editing = false;
            int n = 0;
            // frame the head: zoom the camera so the sticker area fills the game view
            PhotoOn(true);
            for (int it = 0; it < 3; it++)
            {
                yield return null; yield return null; _faceAt = 0;
                var R = StickerRegion(c, withCap);
                if (R.width <= 0) break;
                var vp = GameViewport();
                float k = Mathf.Min(vp.height * 0.9f / R.height, vp.width * 0.9f / R.width);
                _pan += (new Vector2(R.x + R.width * 0.5f, R.y + R.height * 0.5f) - vp.center) * WorldPerPixel();
                SetZoom(_zoom * k);
            }
            yield return null; yield return null; _faceAt = 0;
            Color32[] layer = null;
            if (withCap) { HideUi(true); yield return null; }
            foreach (var pr in Catalog.Presets)
            {
                if (pr.Kind != 0) continue;
                ApplyPreset(c, pr);
                yield return new WaitForSecondsRealtime(0.3f);
                yield return new WaitForEndOfFrame();
                Texture2D tex = null;
                try
                {
                    _faceAt = 0;
                    var R = StickerRegion(c, withCap);
                    tex = CameraShot(true, 1, layer, R, true, withCap);
                    if (tex != null)
                    {
                        var st = MakeSticker(tex, 512, _stickerOutline);
                        n++;
                        File.WriteAllBytes(Path.Combine(dir, n.ToString("00") + " " + pr.Name.Replace("^^", "").Replace(":", "").Trim() + ".png"), ImageConversion.EncodeToPNG(st));
                        Destroy(st);
                    }
                }
                catch (Exception ex) { Loader.Log("sticker: " + ex); }
            }
            // restore
            if (withCap) RestoreUi();
            lk.Clear(); foreach (var kv in savedLocks) lk[kv.Key] = kv.Value;
            foreach (var a in savedAnims) _animOn.Add(a);
            _follow = sFollow; _smooth = sSmooth; _slide = sSlide; _show = wasShow; _busy = false;
            if (wasPhoto) { _zoom = sZoom; _pan = sPan; } else PhotoOn(false);
            Say(Lang.T("Стикерпак готов: ") + n + Lang.T(" шт. — папка «") + Path.GetFileName(dir) + "»");
            Application.OpenURL("file://" + dir);
        }

        // Fit into size x size (keeping aspect), optional white outline like Telegram stickers.
        static Texture2D MakeSticker(Texture2D t, int size, bool outline)
        {
            int sw = t.width, sh = t.height;
            var src = t.GetPixels32();
            Destroy(t);
            int pad = outline ? Math.Max(6, size / 48) + 2 : 2;
            float s = (float)(size - 2 * pad) / Math.Max(sw, sh);
            int dw = Math.Max(1, (int)(sw * s)), dh = Math.Max(1, (int)(sh * s));
            int W = dw + 2 * pad, H = dh + 2 * pad;
            var pr = new float[W * H]; var pg = new float[W * H]; var pb = new float[W * H]; var pa = new float[W * H];
            for (int y = 0; y < dh; y++)
            {
                int sy0 = y * sh / dh, sy1 = Math.Max(sy0 + 1, (y + 1) * sh / dh);
                for (int x = 0; x < dw; x++)
                {
                    int sx0 = x * sw / dw, sx1 = Math.Max(sx0 + 1, (x + 1) * sw / dw);
                    float r = 0, g = 0, b = 0, a = 0; int n = 0;
                    for (int yy = sy0; yy < sy1; yy++)
                        for (int xx = sx0; xx < sx1; xx++)
                        {
                            var p = src[yy * sw + xx]; float al = p.a / 255f;
                            r += p.r * al; g += p.g * al; b += p.b * al; a += al; n++;
                        }
                    int i = (y + pad) * W + x + pad;
                    pr[i] = r / n; pg[i] = g / n; pb[i] = b / n; pa[i] = a / n;   // premultiplied
                }
            }
            if (outline)
            {
                int rad = pad - 2;
                // dilate alpha with a disc: horizontal running maxima per half-width, then rows
                var hm = new float[rad + 1][];
                hm[0] = pa;
                for (int k = 1; k <= rad; k++)
                {
                    var prev = hm[k - 1]; var cur = new float[W * H];
                    for (int y = 0; y < H; y++)
                        for (int x = 0; x < W; x++)
                        {
                            int i = y * W + x; float m = prev[i];
                            if (x > 0 && prev[i - 1] > m) m = prev[i - 1];
                            if (x < W - 1 && prev[i + 1] > m) m = prev[i + 1];
                            cur[i] = m;
                        }
                    hm[k] = cur;
                }
                var dil = new float[W * H];
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        float m = 0;
                        for (int dy = -rad; dy <= rad; dy++)
                        {
                            int yy = y + dy; if (yy < 0 || yy >= H) continue;
                            int hw = (int)Mathf.Sqrt(rad * rad - dy * dy);
                            float v = hm[hw][yy * W + x]; if (v > m) m = v;
                        }
                        dil[y * W + x] = m;
                    }
                for (int i = 0; i < W * H; i++)
                {
                    float d = Mathf.Clamp01(dil[i] * 1.6f), ia = 1 - pa[i];
                    pr[i] += 255 * d * ia; pg[i] += 255 * d * ia; pb[i] += 255 * d * ia; pa[i] += d * ia;
                }
            }
            var o = new Color32[W * H];
            for (int i = 0; i < W * H; i++)
            {
                float a = pa[i]; if (a <= 0.001f) continue;
                o[i] = new Color32((byte)Mathf.Min(255, pr[i] / a), (byte)Mathf.Min(255, pg[i] / a), (byte)Mathf.Min(255, pb[i] / a), (byte)Mathf.Min(255, a * 255));
            }
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
            tex.SetPixels32(o); tex.Apply();
            return tex;
        }

        // ---------- the game's own speech bubble (Fungus SayDialog) ----------
        Fungus.SayDialog _say;
        bool _sayShown; float _sayProbeAt;
        // The small bubble next to her is a SayDialog with a SayDialogPopup component; the big box at the
        // bottom is Fungus' main SayDialog. Prefer the popup.
        Fungus.SayDialog GameSay()
        {
            if (_say != null && _say.GetComponentInParent<SayDialogPopup>(true) != null) return _say;
            Fungus.SayDialog best = null; int bestScore = -1;
            foreach (var sd in FindObjectsByType<Fungus.SayDialog>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (sd == null || !sd.gameObject.scene.IsValid()) continue;
                int score = 0;
                if (sd.GetComponentInParent<SayDialogPopup>(true) != null || sd.GetComponentInChildren<SayDialogPopup>(true) != null) score += 10;
                if (sd.GetComponentInParent<SayDialogMovement>(true) != null || sd.GetComponentInChildren<SayDialogMovement>(true) != null) score += 5;
                if (sd.name.IndexOf("Popup", StringComparison.OrdinalIgnoreCase) >= 0 || sd.name.IndexOf("Bubble", StringComparison.OrdinalIgnoreCase) >= 0) score += 3;
                if (sd == Fungus.SayDialog.MainSayDialog) score -= 5;
                if (score > bestScore) { bestScore = score; best = sd; }
            }
            _say = best;
            if (best != null) Loader.Log("say dialog: " + best.name + " score=" + bestScore);
            return _say;
        }
        string DumpSays()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var sd in FindObjectsByType<Fungus.SayDialog>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var path = sd.name; var t = sd.transform.parent; while (t != null) { path = t.name + "/" + path; t = t.parent; }
                sb.Append(path).Append(" active=").Append(sd.gameObject.activeInHierarchy).Append(" popup=").Append(sd.GetComponentInParent<SayDialogPopup>(true) != null || sd.GetComponentInChildren<SayDialogPopup>(true) != null)
                  .Append(" move=").Append(sd.GetComponentInParent<SayDialogMovement>(true) != null || sd.GetComponentInChildren<SayDialogMovement>(true) != null).Append(" main=").Append(sd == Fungus.SayDialog.MainSayDialog).Append('\n');
            }
            return sb.ToString();
        }
        void SayInGame(string text)
        {
            var sd = GameSay();
            _autoHideAt = 0;
            if (sd == null) { Say(Lang.T("Не нашла облачко игры")); return; }
            try
            {
                if (_uiHidden)   // F10 is on: bring back just her bubble, keep the rest of the game UI hidden
                    foreach (var cv in sd.GetComponentsInParent<Canvas>(true))
                        if (cv.isRootCanvas && _hiddenCanvases.Remove(cv)) { cv.enabled = true; HideBranch(cv.transform, sd.transform); }
                for (var t = sd.transform; t != null; t = t.parent) if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
                sd.SetActive(true);
                LipExpect(text);
                sd.Say(text, true, true, false, false, null);
                _sayShown = true;
            }
            catch (Exception e) { Loader.Log("say: " + e); Say(Lang.T("Облачко игры не ответило")); }
        }
        void HideGameSay()
        {
            var sd = GameSay();
            if (sd != null) { try { sd.Stop(); sd.SetActive(false); } catch (Exception e) { Loader.Log("say hide: " + e.Message); } }
            _sayShown = false;
        }
        bool GameBubbleShown() { var sd = _say; return _sayShown && sd != null && sd.isActiveAndEnabled; }

        // Screen rect (px, y up) of the visible bubble graphics.
        Rect GameBubbleRect() { return GameBubbleShown() ? BubbleRectRaw() : new Rect(); }
        Rect BubbleRectRaw()
        {
            if (_say == null || !_say.isActiveAndEnabled) return new Rect();
            float x0 = 1e9f, y0 = 1e9f, x1 = -1e9f, y1 = -1e9f;
            var corners = new Vector3[4];
            foreach (var g in _say.GetComponentsInChildren<UnityEngine.UI.Graphic>())
            {
                if (g == null || !g.isActiveAndEnabled || g.color.a < 0.05f) continue;
                var cv = g.canvas; var cam = cv != null && cv.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? cv.rootCanvas.worldCamera : null;
                g.rectTransform.GetWorldCorners(corners);
                float gx0 = 1e9f, gy0 = 1e9f, gx1 = -1e9f, gy1 = -1e9f;
                foreach (var w in corners)
                {
                    Vector3 sp = cam != null ? cam.WorldToScreenPoint(w) : w;
                    gx0 = Mathf.Min(gx0, sp.x); gx1 = Mathf.Max(gx1, sp.x); gy0 = Mathf.Min(gy0, sp.y); gy1 = Mathf.Max(gy1, sp.y);
                }
                if ((gx1 - gx0) * (gy1 - gy0) > Screen.width * Screen.height * 0.3f) continue;   // full-screen click catchers etc.
                x0 = Mathf.Min(x0, gx0); x1 = Mathf.Max(x1, gx1); y0 = Mathf.Min(y0, gy0); y1 = Mathf.Max(y1, gy1);
            }
            return x1 > x0 ? Rect.MinMaxRect(x0, y0, x1, y1) : new Rect();
        }

        // Keep the game's popup bubble next to her face (the game positions it for the default camera only).
        bool _bubbleFollow = true;
        void BubbleFollow()
        {
            if (!_bubbleFollow || _say == null || !_say.isActiveAndEnabled) return;
            if (_say.GetComponentInParent<SayDialogPopup>(true) == null && _say.GetComponentInChildren<SayDialogPopup>(true) == null) { _say = null; return; }   // never drag the big bottom box
            var c = Current(); if (c == null) return;
            var F = FaceRect(c); if (F.width <= 0) return;
            var B = BubbleRectRaw(); if (B.width <= 0) return;
            var vp = GameViewport();
            float gap = F.width * 0.12f;
            float tx = F.xMin - gap - B.width >= vp.xMin + 8 ? F.xMin - gap - B.width : F.xMax + gap;   // left of the face, else right
            tx = Mathf.Clamp(tx, vp.xMin + 8, Mathf.Max(vp.xMin + 8, vp.xMax - B.width - 8));
            float ty = Mathf.Clamp(F.center.y - B.height * 0.5f, vp.yMin + 8, Mathf.Max(vp.yMin + 8, vp.yMax - B.height - 8));
            var delta = new Vector2(tx - B.xMin, ty - B.yMin);
            if (delta.sqrMagnitude < 1f) return;
            Transform mover = null;
            var mv = _say.GetComponentInParent<SayDialogMovement>(true);
            if (mv == null) mv = _say.GetComponentInChildren<SayDialogMovement>(true);
            mover = mv != null ? mv.transform : _say.transform;
            var cv = _say.GetComponentInParent<Canvas>();
            Camera cam = cv != null && cv.rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? cv.rootCanvas.worldCamera : null;
            if (cam == null) { mover.position += new Vector3(delta.x, delta.y, 0); return; }
            var sp = cam.WorldToScreenPoint(mover.position);
            var w0 = cam.ScreenToWorldPoint(sp);
            var w1 = cam.ScreenToWorldPoint(new Vector3(sp.x + delta.x, sp.y + delta.y, sp.z));
            mover.position += w1 - w0;
        }

        // ---------- tabs ----------
        void TextBox(ref string text, Rect box, string placeholder)
        {
            var e = Event.current;
            bool hot = box.Contains(e.mousePosition);
            if (hot) _hint = Lang.T("Кликни и печатай. Enter — готово, Cmd+V — вставить.");
            if (e.type == EventType.Repaint) { Fill(box, _editing ? new Color(0.2f, 0.12f, 0.2f, 1) : CBtn); if (_editing) Fill(new Rect(box.x, box.yMax - 2, box.width, 2), COn); }
            string shown = text + (_editing && (int)(Time.unscaledTime * 2) % 2 == 0 ? "|" : "");
            Lbl(new Rect(box.x + 8, box.y + 5, box.width - 12, 24), shown.Length > 0 ? shown : (_editing ? "|" : placeholder));
            if (e.type == EventType.MouseDown && e.button == 0) { if (hot) { _editing = true; e.Use(); } else if (_panelRect.Contains(e.mousePosition)) _editing = false; }
        }

        void SpeechTab(Live2DController c, Rect r)
        {
            float x = r.x, y = r.y, iw = r.width;
            _editTarget = 0;
            H(new Rect(x, y, iw, 22), Lang.T("Что она скажет (в своём игровом облачке):"));
            y += 24;
            TextBox(ref _capText, new Rect(x, y, iw - 74, 30), Lang.T("(напиши фразу или выбери готовую ниже)"));
            if (Btn(new Rect(x + iw - 70, y, 70, 30), Lang.T("Стереть"), false, Lang.T("Очистить текст"))) _capText = "";
            y += 36;
            int col = 0; float pw = iw / 6;
            foreach (var ph in Phrases)
            {
                if (Btn(new Rect(x + col * pw, y, pw - 4, 26), ph, _capText == ph, Lang.T("Сказать эту фразу"))) { _capText = ph; SayInGame(ph); }
                if (++col == 6) { col = 0; y += 30; }
            }
            if (col != 0) y += 30;
            y += 6;
            if (Btn(new Rect(x, y, iw / 2 - 4, 32), Lang.T("Сказать!"), false, Lang.T("Показать текст в облачке игры"))) { _editing = false; if (_capText.Trim().Length > 0) SayInGame(_capText); }
            if (Btn(new Rect(x + iw / 2, y, iw / 2 - 4, 32), Lang.T("Убрать облачко"), false, Lang.T("Спрятать облачко"))) HideGameSay();
            y += 40;
            Lbl(new Rect(x, y, iw, 44), Lang.T("Облачко остаётся на экране — его видно на скриншотах и в GIF.\nF10 прячет интерфейс игры, но облачко оставляет."));
            y += 50;
            H(new Rect(x, y, iw, 22), Lang.T("Она живая:"));
            y += 24;
            float b3 = iw / 3;
            if (Btn(new Rect(x, y, b3 - 4, 30), _lipSync ? Lang.T("Губы при речи: ДА") : Lang.T("Губы при речи: нет"), _lipSync, Lang.T("Пока облачко печатает текст, рот двигается в такт буквам"))) { _lipSync = !_lipSync; SaveSettings(); }
            if (Btn(new Rect(x + b3, y, b3 - 4, 30), _chatter ? Lang.T("Болтает сама: ДА") : Lang.T("Болтает сама: нет"), _chatter, Lang.T("Если долго ничего не делать — что-нибудь скажет, зевнёт или потянется. Ночью сонная."))) { _chatter = !_chatter; SaveSettings(); }
        }

        int _editTarget;
        void ExtraTab(Live2DController c, Rect r)
        {
            float x = r.x, y = r.y, iw = r.width;
            _editTarget = 1;
            Lbl(new Rect(x, y, iw, 22), Lang.T("Стикерпак для Telegram: все эмоции, голова и плечи, 512 точек, прозрачный фон."));
            y += 24;
            if (Btn(new Rect(x, y, iw / 2 - 4, 32), _busy ? Lang.T("Делаю стикеры…") : Lang.T("Сделать стикерпак"), _busy, Lang.T("Камера сама приблизится к лицу, она по очереди покажет все эмоции. Не трогай игру ~10 секунд.")))
            { if (!_busy) StartCoroutine(StickersCo()); }
            if (Btn(new Rect(x + iw / 2, y, iw / 4 - 4, 32), _stickerOutline ? Lang.T("Обводка: да") : Lang.T("Обводка: нет"), _stickerOutline, Lang.T("Белая обводка вокруг стикера, как принято в Telegram"))) _stickerOutline = !_stickerOutline;
            if (Btn(new Rect(x + iw * 3 / 4, y, iw / 4, 32), _stickerCaption ? Lang.T("С облачком: да") : Lang.T("С облачком: нет"), _stickerCaption, Lang.T("Если облачко игры сейчас показано — добавить его на стикеры"))) _stickerCaption = !_stickerCaption;
            y += 48;
            H(new Rect(x, y, iw, 22), Lang.T("Надпись-мем внизу кадра (белые буквы с обводкой):"));
            y += 24;
            TextBox(ref _memeText, new Rect(x, y, iw - 74, 30), Lang.T("(пусто — надписи нет)"));
            if (Btn(new Rect(x + iw - 70, y, 70, 30), Lang.T("Стереть"), false, Lang.T("Убрать надпись"))) _memeText = "";
            y += 36;
            if (Btn(new Rect(x, y, 34, 26), " -", false, Lang.T("Мельче"))) _capSize = Mathf.Max(0.4f, _capSize - 0.15f);
            Lbl(new Rect(x + 40, y + 3, 150, 24), Lang.T("размер x") + _capSize.ToString("0.00"));
            if (Btn(new Rect(x + 180, y, 34, 26), " +", false, Lang.T("Крупнее"))) _capSize = Mathf.Min(3f, _capSize + 0.15f);
            _capMode = _memeText.Trim().Length > 0 ? 3 : 0;
        }
    }
}
