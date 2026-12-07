// MacTools — screenshot / pose tool for My Dystopian Robot Girlfriend (macOS, Mono build).
// Loaded by MacToolsLoader.dylib right after the Mono root domain is created.
// Note: the game is built with heavy managed code stripping — GUILayout, GUI sliders/windows,
// File.ReadAllLines etc. do not exist, so the UI is hand-drawn with GUI.DrawTexture/Label.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;
using Live2D.Cubism.Core;

namespace MacTools
{
    public static class Loader
    {
        public static string Home = Environment.GetEnvironmentVariable("HOME") ?? "/tmp";
        // packaged launcher sets MACTOOLS_DATA; the author's own setup keeps the old folder
        public static string Dir = Environment.GetEnvironmentVariable("MACTOOLS_DATA") ?? Path.Combine(Home, "Documents/MDRG_modding/MacTools/data");

        public static void Log(string s)
        {
            try { File.AppendAllText(Path.Combine(Dir, "log.txt"), DateTime.Now.ToString("HH:mm:ss ") + s + "\n"); } catch { }
        }

        // Called from native code during mono_jit_init_version: no file IO / UnityEngine calls yet.
        public static void Init() { HookScene(); }
        static void HookScene() { SceneManager.sceneLoaded += OnSceneLoaded; }

        static void OnSceneLoaded(Scene s, LoadSceneMode m)
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(Path.Combine(Dir, "log.txt"), "MacTools start " + DateTime.Now + "\n");
                var go = new GameObject("MacTools");
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.AddComponent<Tools>();
                Log("Tools created in scene " + s.name);
            }
            catch (Exception e) { Log("create failed: " + e); }
        }
    }

    [DefaultExecutionOrder(32000)]
    public partial class Tools : MonoBehaviour
    {
        static readonly System.Globalization.CultureInfo CI = System.Globalization.CultureInfo.InvariantCulture;

        bool _show, _uiHidden;
        Rect _win = new Rect(20, 20, 640, 640);
        float _scale = -1;
        int _ctrlIndex, _tab, _group, _first, _poseFirst;
        string _hint = "";
        readonly Dictionary<string, Dictionary<string, float>> _locks = new Dictionary<string, Dictionary<string, float>>();
        readonly List<Canvas> _hiddenCanvases = new List<Canvas>();
        string _status = "";
        float _statusUntil, _nextCmdCheck;
        string _shotDir, _poseDir, _cmdPath;

        void Start()
        {
            _shotDir = Path.Combine(Loader.Home, Lang.T("Desktop/MDRG Скриншоты"));
            _poseDir = Path.Combine(Loader.Dir, "poses");
            _cmdPath = Path.Combine(Loader.Dir, "cmd.txt");
            Directory.CreateDirectory(_poseDir);
            LoadSettings();
            Say(Lang.T("Ultimate Custom Poses: F9 — панель, F10 — скрыть интерфейс, F12 — скриншот"));
        }

        // ---------- settings ----------
        string SettingsPath { get { return Path.Combine(Loader.Dir, "settings.txt"); } }
        void LoadSettings()
        {
            try
            {
                if (!File.Exists(SettingsPath)) return;
                foreach (var line in File.ReadAllText(SettingsPath).Split('\n'))
                {
                    var i = line.IndexOf('='); if (i < 0) continue;
                    float v; if (!float.TryParse(line.Substring(i + 1), System.Globalization.NumberStyles.Float, CI, out v)) continue;
                    var k = line.Substring(0, i).Trim();
                    if (k == "scale") _scale = v; else if (k == "x") _win.x = v; else if (k == "y") _win.y = v; else if (k == "tab") _tab = (int)v; else if (k == "super") _superSize = Mathf.Clamp((int)v, 1, 3); else if (k == "smooth") _smooth = v > 0; else if (k == "bg") _bgMode = (int)v; else if (k == "gif") _gifSize = (int)v; else if (k == "speed") _animSpeed = v; else if (k == "lip") _lipSync = v > 0; else if (k == "chatter") _chatter = v > 0; else if (k == "boom") _gifBoom = v > 0; else if (k == "mini") _mini = v > 0;
                }
            }
            catch (Exception e) { Loader.Log("settings: " + e); }
        }
        void SaveSettings()
        {
            try { File.WriteAllText(SettingsPath, "scale=" + _scale.ToString(CI) + "\nx=" + _win.x.ToString(CI) + "\ny=" + _win.y.ToString(CI) + "\ntab=" + _tab + "\nsuper=" + _superSize + "\nsmooth=" + (_smooth ? 1 : 0) + "\nbg=" + _bgMode + "\ngif=" + _gifSize + "\nspeed=" + _animSpeed.ToString(CI) + "\nlip=" + (_lipSync ? 1 : 0) + "\nchatter=" + (_chatter ? 1 : 0) + "\nboom=" + (_gifBoom ? 1 : 0) + "\nmini=" + (_mini ? 1 : 0) + "\n"); } catch { }
        }

        void Say(string s) { _status = s; _statusUntil = Time.unscaledTime + 4f; Loader.Log(s); }

        static bool Pressed(Key k) { var kb = Keyboard.current; return kb != null && kb[k].wasPressedThisFrame; }

        void Update()
        {
            try
            {
                if (Pressed(Key.F9)) _show = !_show;
                if (Pressed(Key.F10)) ToggleUi();
                if (Pressed(Key.F12)) Shot(false);
                CaptionUpdate();
                FunUpdate();
                LifeUpdate();
                if (Time.unscaledTime > _nextCmdCheck) { _nextCmdCheck = Time.unscaledTime + 0.5f; Commands(); }
            }
            catch (Exception e) { Loader.Log("Update: " + e); }
        }

        // ---------- controllers / parameters ----------
        List<Live2DController> Controllers()
        {
            var list = new List<Live2DController>();
            foreach (var c in FindObjectsByType<Live2DController>(FindObjectsSortMode.None))
                if (c != null && c.isActiveAndEnabled && c.Model != null) list.Add(c);
            return list;
        }
        static string Key2(Live2DController c) { return c.ControllerEnum.ToString(); }
        Live2DController Current()
        {
            var cs = Controllers();
            if (cs.Count == 0) return null;
            if (_ctrlIndex >= cs.Count) _ctrlIndex = 0;
            return cs[_ctrlIndex];
        }
        Dictionary<string, float> LocksFor(Live2DController c)
        {
            Dictionary<string, float> lk;
            if (!_locks.TryGetValue(Key2(c), out lk)) { lk = new Dictionary<string, float>(); _locks[Key2(c)] = lk; }
            return lk;
        }
        static CubismParameter Find(Live2DController c, string id)
        {
            foreach (var p in c.Model.Parameters) if (p.Id == id) return p;
            return null;
        }

        void LateUpdate()
        {
            try
            {
                FunLateUpdate();
                var cur = Current();
                foreach (var c in Controllers()) ApplyParams(c, c == cur);
                try { if (_say == null && Time.unscaledTime > _sayProbeAt) { _sayProbeAt = Time.unscaledTime + 2f; GameSay(); } BubbleFollow(); } catch (Exception e) { Loader.Log("bubble: " + e.Message); _bubbleFollow = false; }
            }
            catch (Exception e) { Loader.Log("LateUpdate: " + e); }
        }

        void ApplyPreset(Live2DController c, Preset pr)
        {
            var lk = LocksFor(c);
            foreach (var id in Catalog.SetFor(pr.Kind))
            {
                var p = Find(c, id);
                if (p != null) lk[id] = p.DefaultValue;
            }
            foreach (var kv in pr.Values)
            {
                var p = Find(c, kv.Key);
                if (p != null) lk[kv.Key] = Mathf.Clamp(kv.Value, p.MinimumValue, p.MaximumValue);
            }
            _lastPreset[pr.Kind] = pr.Name;
            Say(Catalog.KindNames[pr.Kind] + ": " + pr.Name);
        }

        readonly Dictionary<int, string> _lastPreset = new Dictionary<int, string>();
        bool IsLast(Preset pr) { string n; return _lastPreset.TryGetValue(pr.Kind, out n) && n == pr.Name; }
        void ReleaseSet(Live2DController c, string[] set)
        {
            for (int k = 0; k < 5; k++) if (Catalog.SetFor(k) == set) _lastPreset.Remove(k);
            var lk = LocksFor(c);
            foreach (var id in set) lk.Remove(id);
        }

        // ---------- screenshots ----------
        string NewShotPath(string suffix)
        {
            Directory.CreateDirectory(_shotDir);
            return Path.Combine(_shotDir, "MDRG " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss") + suffix + ".png");
        }

        void Shot(bool noBackground, string path = null)
        {
            StartCoroutine(ShotCo(path ?? NewShotPath(noBackground ? Lang.T(" без фона") : ""), noBackground));
        }

        int _superSize = 1;

        System.Collections.IEnumerator ShotCo(string path, bool noBg)
        {
            bool wasShow = _show;
            _show = false;
            _statusUntil = 0;
            Color32[] layer = null;
            if (CaptionOn && (noBg || _superSize > 1)) { yield return StartCoroutine(CaptionLayerCo()); layer = _layer; }
            bool keepBubble = noBg && GameBubbleShown();
            bool tempHide = keepBubble && !_uiHidden;
            if (keepBubble && !_uiHidden) HideUi(true);
            yield return null;
            yield return new WaitForEndOfFrame();
            try
            {
                Texture2D tex = noBg ? CameraShot(true, layer != null ? 1 : Math.Max(2, _superSize), layer, default(RectInt), false, keepBubble) : _superSize > 1 ? CameraShot(false, _superSize, layer) : ScreenCapture.CaptureScreenshotAsTexture();
                if (tex != null && !noBg) tex = CropToViewport(tex);
                if (tex != null)
                {
                    File.WriteAllBytes(path, ImageConversion.EncodeToPNG(tex));
                    Say(Lang.T("Сохранено: ") + Path.GetFileName(path) + " (" + tex.width + "x" + tex.height + ")");
                    Destroy(tex);
                }
            }
            catch (Exception e) { Loader.Log("shot: " + e); Say(Lang.T("Не получилось сохранить скриншот")); }
            if (tempHide) RestoreUi();
            _show = wasShow;
        }

        static int CharacterLayer(Live2DController c)
        {
            foreach (var r in c.GetComponentsInChildren<Renderer>()) return r.gameObject.layer;
            return c.gameObject.layer;
        }

        // Re-renders the scene cameras into a big RenderTexture.
        // characterOnly: every renderer that is not part of the model and all UI canvases are switched off
        // for the duration of the render, background cleared to transparent.
        Texture2D CameraShot(bool characterOnly, int k, Color32[] overlay = null, RectInt region = default(RectInt), bool forceTransparent = false, bool keepUi = false)
        {
            int w = Screen.width * k, h = Screen.height * k;
            var cams = new List<Camera>(FindObjectsByType<Camera>(FindObjectsSortMode.None));
            cams.Sort((a, b) => a.depth.CompareTo(b.depth));
            var hiddenR = new List<Renderer>(); var hiddenC = new List<Canvas>();
            if (characterOnly)
            {
                var c = Current();
                if (c == null) { Say(Lang.T("Нет модели на экране")); return null; }
                var mine = new HashSet<Renderer>(c.GetComponentsInChildren<Renderer>());
                foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                    if (r != null && r.enabled && !mine.Contains(r)) { r.enabled = false; hiddenR.Add(r); }
                if (!keepUi)
                    foreach (var cv in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                        if (cv != null && cv.enabled && cv.isRootCanvas) { cv.enabled = false; hiddenC.Add(cv); }
            }
            // characterOnly: render twice, over black and over white, and take alpha from the difference.
            // (Some Live2D layers — e.g. her legs/stockings — draw colour without writing alpha, so the
            // render texture's own alpha channel can't be trusted.)
            Color32[] onBlack = null;
            int used = 0;
            Texture2D tex = null;
            try
            {
                for (int pass = 0; pass < (characterOnly ? 2 : 1); pass++)
                {
                    var rt = new RenderTexture(w, h, 24);
                    rt.Create();
                    bool first = true; used = 0;
                    foreach (var cam in cams)
                    {
                        if (cam == null || !cam.enabled || !cam.gameObject.activeInHierarchy || cam.targetTexture != null) continue;
                        var oldFlags = cam.clearFlags; var oldBg = cam.backgroundColor;
                        cam.targetTexture = rt;
                        if (characterOnly)
                        {
                            if (first) { cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = pass == 0 ? new Color(0, 0, 0, 1) : new Color(1, 1, 1, 1); }
                            else cam.clearFlags = CameraClearFlags.Depth;
                        }
                        else if (first) { cam.clearFlags = oldFlags == CameraClearFlags.Nothing || oldFlags == CameraClearFlags.Depth ? CameraClearFlags.SolidColor : oldFlags; }
                        cam.Render();
                        cam.targetTexture = null; cam.clearFlags = oldFlags; cam.backgroundColor = oldBg;
                        first = false; used++;
                    }
                    if (used == 0) { Destroy(rt); break; }
                    var prev = RenderTexture.active;
                    RenderTexture.active = rt;
                    if (tex == null) tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                    tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                    RenderTexture.active = prev;
                    Destroy(rt);
                    if (characterOnly && pass == 0) onBlack = tex.GetPixels32();
                    else if (characterOnly)
                    {
                        var wpx = tex.GetPixels32();
                        for (int i = 0; i < wpx.Length; i++)
                        {
                            var b = onBlack[i]; var wh = wpx[i];
                            int a = 255 - ((wh.r - b.r) + (wh.g - b.g) + (wh.b - b.b)) / 3;
                            a = a < 0 ? 0 : a > 255 ? 255 : a;
                            onBlack[i] = new Color32(b.r, b.g, b.b, (byte)a);   // premultiplied colour over black + matte alpha
                        }
                        tex.SetPixels32(onBlack);
                    }
                }
            }
            finally
            {
                foreach (var r in hiddenR) if (r != null) r.enabled = true;
                foreach (var cv in hiddenC) if (cv != null) cv.enabled = true;
            }
            if (used == 0 || tex == null) { if (tex != null) Destroy(tex); Say(Lang.T("Не нашла камеру для снимка")); return null; }
            if (overlay != null) { var px = tex.GetPixels32(); CompositeLayer(px, w, h, overlay, Screen.width, Screen.height); tex.SetPixels32(px); }
            tex.Apply();
            if (characterOnly) tex = CropToAlpha(tex, forceTransparent ? new Color32(0, 0, 0, 0) : BgColors[_bgMode % BgColors.Length], new RectInt(region.x * k, region.y * k, region.width * k, region.height * k));
            return tex;
        }

        // Trim transparent borders; either un-premultiply colour (Live2D draws premultiplied alpha)
        // or composite onto a solid background.
        static Texture2D CropToAlpha(Texture2D t, Color32 bg, RectInt region)
        {
            var px = t.GetPixels32();
            int w = t.width, h = t.height, x0 = w, y0 = h, x1 = -1, y1 = -1;
            int rx0 = 0, ry0 = 0, rx1 = w, ry1 = h;
            if (region.width > 0) { rx0 = Mathf.Clamp(region.xMin, 0, w); ry0 = Mathf.Clamp(region.yMin, 0, h); rx1 = Mathf.Clamp(region.xMax, rx0, w); ry1 = Mathf.Clamp(region.yMax, ry0, h); }
            for (int y = ry0; y < ry1; y++)
                for (int x = rx0; x < rx1; x++)
                    if (px[y * w + x].a > 2) { if (x < x0) x0 = x; if (x > x1) x1 = x; if (y < y0) y0 = y; if (y > y1) y1 = y; }
            if (x1 < 0) return t;
            int pad = region.width > 0 ? 0 : Math.Max(8, (x1 - x0) / 20);
            x0 = Math.Max(rx0, x0 - pad); y0 = Math.Max(ry0, y0 - pad); x1 = Math.Min(rx1 - 1, x1 + pad); y1 = Math.Min(ry1 - 1, y1 + pad);
            int cw = x1 - x0 + 1, ch = y1 - y0 + 1;
            var outPx = new Color32[cw * ch];
            bool solid = bg.a > 0;
            for (int y = 0; y < ch; y++)
                for (int x = 0; x < cw; x++)
                {
                    var p = px[(y + y0) * w + (x + x0)];
                    if (solid)
                    {
                        int ia = 255 - p.a;
                        p.r = (byte)Math.Min(255, p.r + bg.r * ia / 255); p.g = (byte)Math.Min(255, p.g + bg.g * ia / 255); p.b = (byte)Math.Min(255, p.b + bg.b * ia / 255); p.a = 255;
                    }
                    else if (p.a > 0 && p.a < 255)
                    {
                        float f = 255f / p.a;
                        p.r = (byte)Math.Min(255, p.r * f); p.g = (byte)Math.Min(255, p.g * f); p.b = (byte)Math.Min(255, p.b * f);
                    }
                    outPx[y * cw + x] = p;
                }
            var o = new Texture2D(cw, ch, TextureFormat.RGBA32, false);
            o.SetPixels32(outPx);
            o.Apply();
            Destroy(t);
            return o;
        }

        // ---------- UI hide ----------
        readonly List<GameObject> _hiddenGos = new List<GameObject>();
        // Hide the game UI; keepBubble: keep the branch that holds the game's speech bubble visible.
        void HideUi(bool keepBubble)
        {
            Transform keep = keepBubble && GameBubbleShown() ? _say.transform : null;
            foreach (var cv in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (cv == null || !cv.enabled || !cv.isRootCanvas || cv.renderMode == RenderMode.WorldSpace) continue;
                if (keep != null && keep.IsChildOf(cv.transform)) HideBranch(cv.transform, keep);
                else { cv.enabled = false; _hiddenCanvases.Add(cv); }
            }
        }
        void HideBranch(Transform t, Transform keep)
        {
            for (int i = 0; i < t.childCount; i++)
            {
                var ch = t.GetChild(i);
                if (ch == keep) continue;
                if (keep.IsChildOf(ch)) { HideBranch(ch, keep); continue; }
                if (ch.gameObject.activeSelf) { ch.gameObject.SetActive(false); _hiddenGos.Add(ch.gameObject); }
            }
        }
        void RestoreUi()
        {
            foreach (var cv in _hiddenCanvases) if (cv != null) cv.enabled = true;
            foreach (var go in _hiddenGos) if (go != null) go.SetActive(true);
            _hiddenCanvases.Clear(); _hiddenGos.Clear();
        }
        void ToggleUi()
        {
            if (_uiHidden) { RestoreUi(); _uiHidden = false; Say(Lang.T("Интерфейс показан")); return; }
            HideUi(true);
            _uiHidden = true;
            Say(Lang.T("Интерфейс скрыт — F10, чтобы вернуть"));
        }

        // ---------- pose files ----------
        List<string> PoseFiles(string key)
        {
            var l = new List<string>(Directory.GetFiles(_poseDir, key + " *.txt"));
            l.Sort((a, b) => File.GetCreationTime(a).CompareTo(File.GetCreationTime(b)));
            return l;
        }

        void SavePose(Live2DController c)
        {
            var lk = LocksFor(c);
            if (lk.Count == 0) foreach (var p in c.Model.Parameters) lk[p.Id] = p.Value;   // nothing frozen: take the whole current pose
            int n = PoseFiles(Key2(c)).Count + 1;
            var path = Path.Combine(_poseDir, Key2(c) + Lang.T(" Поза ") + n + " (" + DateTime.Now.ToString("dd.MM HH.mm") + ").txt");
            var sb = new StringBuilder();
            foreach (var kv in lk) sb.Append(kv.Key).Append('=').Append(kv.Value.ToString(CI)).Append('\n');
            File.WriteAllText(path, sb.ToString());
            Say(Lang.T("Сохранено: ") + PoseTitle(path));
        }

        void LoadPose(Live2DController c, string path)
        {
            var lk = LocksFor(c);
            lk.Clear();
            foreach (var line in File.ReadAllText(path).Split('\n'))
            {
                var i = line.IndexOf('=');
                float v;
                if (i > 0 && float.TryParse(line.Substring(i + 1), System.Globalization.NumberStyles.Float, CI, out v)) lk[line.Substring(0, i).Trim()] = v;
            }
            Say(Lang.T("Загружено: ") + PoseTitle(path));
        }

        static string PoseTitle(string path)
        {
            var n = Path.GetFileNameWithoutExtension(path);
            var i = n.IndexOf(' ');
            return i > 0 ? n.Substring(i + 1) : n;
        }

        // ---------- command file (automation / calibration) ----------
        // data/cmd.txt, one command per line:  set <id> <v> | release [id] | preset <name> | shot <path> | nobg <path> | ui hide|show | panel on|off | params <path>
        void Commands()
        {
            if (!File.Exists(_cmdPath)) return;
            string text;
            try { text = File.ReadAllText(_cmdPath); File.Delete(_cmdPath); } catch { return; }
            var c = Current();
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                try
                {
                    var parts = line.Split(' ');
                    var cmd = parts[0];
                    var arg = line.Length > cmd.Length ? line.Substring(cmd.Length + 1).Trim() : "";
                    if (cmd == "ui") { if ((arg == "hide") != _uiHidden) ToggleUi(); }
                    else if (cmd == "panel") _show = arg == "on";
                    else if (cmd == "shot") Shot(false, arg);
                    else if (cmd == "nobg") Shot(true, arg);
                    else if (cmd == "super") _superSize = int.Parse(arg);
                    else if (cmd == "cams")
                    {
                        var sb = new StringBuilder();
                        foreach (var cam in FindObjectsByType<Camera>(FindObjectsSortMode.None))
                            sb.Append("cam ").Append(cam.name).Append(" en=").Append(cam.enabled).Append(" act=").Append(cam.gameObject.activeInHierarchy).Append(" depth=").Append(cam.depth).Append(" mask=").Append(cam.cullingMask).Append(" clear=").Append(cam.clearFlags).Append(" tex=").Append(cam.targetTexture ? cam.targetTexture.name + " " + cam.targetTexture.width : "-").Append('\n');
                        foreach (var cc in Controllers()) sb.Append("model ").Append(Key2(cc)).Append(" layer=").Append(CharacterLayer(cc)).Append('\n');
                        File.WriteAllText(arg, sb.ToString());
                    }
                    else if (FunCommand(cmd, arg, parts)) { }
                    else if (c == null) Loader.Log("cmd " + line + ": no model");
                    else if (cmd == "set") LocksFor(c)[parts[1]] = float.Parse(parts[2], CI);
                    else if (cmd == "release") { if (parts.Length > 1) LocksFor(c).Remove(parts[1]); else LocksFor(c).Clear(); }
                    else if (cmd == "preset") { foreach (var p in Catalog.Presets) if (p.Name == arg) ApplyPreset(c, p); }
                    else if (cmd == "params")
                    {
                        var sb = new StringBuilder();
                        foreach (var p in c.Model.Parameters) sb.Append(p.Id).Append(' ').Append(p.Value.ToString(CI)).Append(' ').Append(p.MinimumValue.ToString(CI)).Append(' ').Append(p.MaximumValue.ToString(CI)).Append('\n');
                        File.WriteAllText(arg, sb.ToString());
                    }
                    Loader.Log("cmd ok: " + line);
                }
                catch (Exception e) { Loader.Log("cmd fail: " + line + " " + e.Message); }
            }
        }

        // ---------- GUI helpers ----------
        string _dragSlider;
        bool _dragWin;
        Vector2 _dragOff;
        const float W = 640, RowH = 24;
        const int MaxRows = 18;
        static readonly Color CBg = new Color(0.07f, 0.05f, 0.09f, 0.92f), CHead = new Color(0.35f, 0.12f, 0.25f, 0.97f),
            CBtn = new Color(0.24f, 0.19f, 0.3f, 0.95f), CHot = new Color(0.45f, 0.3f, 0.55f, 0.95f), COn = new Color(0.75f, 0.25f, 0.45f, 0.95f);

        static void Fill(Rect r, Color c) { var old = GUI.color; GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = old; }

        float _contentBottom, _panelH;
        readonly Dictionary<int, float> _tabH = new Dictionary<int, float>();
        bool _mini;
        GUIStyle _hStyle;
        void Track(Rect r) { if (r.yMax > _contentBottom) _contentBottom = r.yMax; }
        void Lbl(Rect r, string text) { Track(new Rect(r.x, r.y, r.width, Mathf.Min(r.height, 22 * (1 + CountNl(text))))); GUI.Label(r, text); }
        static int CountNl(string s) { int n = 0; foreach (var ch in s) if (ch == '\n') n++; return n; }
        void H(Rect r, string text)   // section header in the accent colour
        {
            if (_hStyle == null) { _hStyle = new GUIStyle(GUI.skin.label); _hStyle.normal.textColor = new Color(1f, 0.62f, 0.82f); }
            Track(r);
            if (Event.current.type == EventType.Repaint) Fill(new Rect(r.x, r.y + 3, 3, 16), COn);
            GUI.Label(new Rect(r.x + 8, r.y, r.width - 8, r.height), text, _hStyle);
        }

        bool Btn(Rect r, string text, bool on = false, string hint = null)
        {
            var e = Event.current;
            bool hot = r.Contains(e.mousePosition);
            if (hot && hint != null) _hint = hint;
            Track(r);
            if (e.type == EventType.Repaint) Round(r, on ? COn : hot ? CHot : CBtn, 5);
            GUI.Label(new Rect(r.x + 6, r.y + 3, r.width - 8, r.height - 3), text);
            if (e.type == EventType.MouseDown && e.button == 0 && hot) { e.Use(); return true; }
            return false;
        }

        float Slider(string id, Rect r, float v, float min, float max, float def)
        {
            var e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition))
            {
                if (e.clickCount >= 2) { _dragSlider = null; e.Use(); return def; }
                _dragSlider = id; e.Use();
            }
            if (_dragSlider == id)
            {
                if (e.type == EventType.MouseDrag || e.type == EventType.MouseDown)
                {
                    v = min + Mathf.Clamp01((e.mousePosition.x - r.x) / r.width) * (max - min);
                    e.Use();
                }
                if (e.type == EventType.MouseUp) { _dragSlider = null; e.Use(); }
            }
            if (e.type == EventType.Repaint && max > min)
            {
                Fill(new Rect(r.x, r.y + r.height / 2 - 2, r.width, 4), new Color(1, 1, 1, 0.3f));
                float td = (def - min) / (max - min);
                Fill(new Rect(r.x + td * r.width - 1, r.y + 5, 2, r.height - 10), new Color(1, 1, 1, 0.55f));
                float t = (v - min) / (max - min);
                Fill(new Rect(r.x + t * r.width - 6, r.y + 3, 12, r.height - 6), _dragSlider == id ? new Color(1f, 0.55f, 0.8f) : new Color(0.92f, 0.9f, 1f));
            }
            return v;
        }

        void OnGUI()
        {
            if (_scale <= 0) _scale = Mathf.Max(1f, Mathf.Round(Screen.height / 900f * 4f) / 4f);
            var old = GUI.matrix;
            GUI.matrix = Matrix4x4.identity;
            try { CaptionGUI(); } catch (Exception ex) { Loader.Log("caption: " + ex); _capMode = 0; }
            if (_capLayer != 0) { GUI.matrix = old; return; }
            GUI.matrix = Matrix4x4.Scale(new Vector3(_scale, _scale, 1));
            try
            {
                if (_recording) { GUI.matrix = old; return; }
                FunOverlay();
                if (Time.unscaledTime < _statusUntil)
                {
                    var r = new Rect(10, Screen.height / _scale - 40, Mathf.Min(Screen.width / _scale - 20, 30 + _status.Length * 8.6f), 30);
                    Round(r, CBg, 8);
                    GUI.Label(new Rect(r.x + 8, r.y + 6, r.width - 10, 24), _status);
                }
                if (_show) Panel();
            }
            catch (Exception ex) { Loader.Log("GUI: " + ex); _show = false; }
            GUI.matrix = old;
        }

        // ---------- main panel ----------
        void Panel()
        {
            var e = Event.current;
            float sw = Screen.width / _scale, sh = Screen.height / _scale;
            float hMax = 150 + MaxRows * RowH + 100;
            float th; if (!_tabH.TryGetValue(_tab, out th)) th = _panelH;   // each tab remembers its own height: no jump when switching
            float h = _mini ? 72 : th > 0 ? Mathf.Clamp(th, 220, hMax) : hMax;
            var w = new Rect(Mathf.Clamp(_win.x, 0, Mathf.Max(0, sw - 120)), Mathf.Clamp(_win.y, 0, Mathf.Max(0, sh - 40)), W, h);
            _win = w; _panelRect = w;
            _contentBottom = 0;

            // title bar (drag) + scale/close
            var title = new Rect(w.x, w.y, w.width - 116, 28);
            if (e.type == EventType.MouseDown && e.button == 0 && title.Contains(e.mousePosition)) { _dragWin = true; _dragOff = e.mousePosition - w.position; e.Use(); }
            if (_dragWin && e.type == EventType.MouseDrag) { _win.position = e.mousePosition - _dragOff; e.Use(); }
            if (_dragWin && e.type == EventType.MouseUp) { _dragWin = false; SaveSettings(); e.Use(); }
            if (e.type == EventType.Repaint) { Round(w, CBg, 10); Round(new Rect(w.x, w.y, w.width, 28), CHead, 10); Fill(new Rect(w.x, w.y + 18, w.width, 10), CHead); }
            GUI.Label(new Rect(w.x + 8, w.y + 5, w.width - 160, 22), Lang.T("Ultimate Custom Poses   (F9 — скрыть, тащи за эту полосу)"));
            if (Btn(new Rect(w.x + w.width - 150, w.y + 3, 34, 22), _mini ? " +" : " –", _mini, _mini ? Lang.T("Развернуть панель") : Lang.T("Свернуть в мини-панель (самые нужные кнопки)"))) { _mini = !_mini; SaveSettings(); }
            if (Btn(new Rect(w.x + w.width - 112, w.y + 3, 34, 22), "A-", false, Lang.T("Уменьшить панель"))) { _scale = Mathf.Max(0.75f, _scale - 0.25f); SaveSettings(); }
            if (Btn(new Rect(w.x + w.width - 74, w.y + 3, 34, 22), "A+", false, Lang.T("Увеличить панель"))) { _scale = Mathf.Min(4f, _scale + 0.25f); SaveSettings(); }
            if (Btn(new Rect(w.x + w.width - 36, w.y + 3, 32, 22), " X", false, Lang.T("Закрыть панель (F9)"))) _show = false;

            float x = w.x + 8, y = w.y + 34, iw = w.width - 16;
            if (_mini) { MiniPanel(x, y, iw); return; }

            // tabs
            string[] tabs = { Lang.T("Заготовки"), Lang.T("Ползунки"), Lang.T("Оживить"), Lang.T("Реплики"), Lang.T("Фото/GIF"), Lang.T("Мои позы"), Lang.T("Ещё") };
            float tw = iw / tabs.Length;
            for (int i = 0; i < tabs.Length; i++)
                if (Btn(new Rect(x + i * tw, y, tw - 4, 26), " " + tabs[i], _tab == i)) { _tab = i; SaveSettings(); }
            y += 32;

            // common action row
            float b4 = iw / 4;
            if (Btn(new Rect(x, y, b4 - 34, 26), Lang.T("Скриншот (F12)"), false, Lang.T("Снимок экрана без панели. Папка «MDRG Скриншоты» на Рабочем столе."))) Shot(false);
            if (Btn(new Rect(x + b4 - 32, y, 28, 26), "x" + _superSize, _superSize > 1, Lang.T("Качество скриншота: x1 = как экран, x2/x3 = в 2–3 раза больше пикселей"))) { _superSize = _superSize % 3 + 1; SaveSettings(); }
            if (Btn(new Rect(x + b4, y, b4 - 4, 26), Lang.T("PNG без фона"), false, Lang.T("Только персонаж, с прозрачным фоном — для обоев, аватарок, стикеров."))) Shot(true);
            if (Btn(new Rect(x + 2 * b4, y, b4 - 4, 26), _uiHidden ? Lang.T("Показать UI") : Lang.T("Скрыть UI (F10)"), _uiHidden, Lang.T("Спрятать кнопки игры для чистого кадра"))) ToggleUi();
            if (Btn(new Rect(x + 3 * b4, y, b4 - 4, 26), Lang.T("Отпустить всё"), false, Lang.T("Вернуть управление игре: персонаж снова двигается сам"))) { var cc = Current(); if (cc != null) { LocksFor(cc).Clear(); _lastPreset.Clear(); Say(Lang.T("Всё отпущено")); } }
            y += 32;

            var c = Current();
            if (c == null)
            {
                Lbl(new Rect(x, y, iw, 22), Lang.T("Нет активной модели — зайди в комнату или сцену с ней."));
                if (e.type == EventType.Repaint) _panelH = y + 30 - w.y;
                return;
            }
            var cs = Controllers();
            if (cs.Count > 1)
            {
                float bw = iw / cs.Count;
                for (int i = 0; i < cs.Count; i++) if (Btn(new Rect(x + i * bw, y, bw - 4, 22), Key2(cs[i]), _ctrlIndex == i)) _ctrlIndex = i;
                y += 26;
            }
            var lk = LocksFor(c);
            var body = new Rect(x, y, iw, w.yMax - 34 - y);

            if (_tab == 0) PresetsTab(c, lk, body);
            else if (_tab == 1) SlidersTab(c, lk, body);
            else if (_tab == 2) AliveTab(c, body);
            else if (_tab == 3) SpeechTab(c, body);
            else if (_tab == 4) PhotoTab(c, body);
            else if (_tab == 6) ExtraTab(c, body);
            else PosesTab(c, body);
            if (e.type == EventType.Repaint && _contentBottom > 0) { _panelH = _contentBottom - w.y + 44; _tabH[_tab] = _panelH; }

            // hint line
            if (e.type == EventType.Repaint) { Round(new Rect(w.x, w.yMax - 30, w.width, 30), new Color(0, 0, 0, 0.35f), 10); }
            GUI.Label(new Rect(x, w.yMax - 26, iw, 24), _hintShown);
            if (e.type == EventType.Repaint) { _hintShown = _hint.Length > 0 ? _hint : Lang.T("Наведи на кнопку или ползунок — тут появится подсказка."); _hint = ""; }
        }
        string _hintShown = "";

        void MiniPanel(float x, float y, float iw)
        {
            float b = iw / 5;
            if (Btn(new Rect(x, y, b - 4, 28), Lang.T("Скриншот"), false, "F12")) Shot(false);
            if (Btn(new Rect(x + b, y, b - 4, 28), Lang.T("Без фона"), false, Lang.T("PNG только с ней"))) Shot(true);
            if (Btn(new Rect(x + 2 * b, y, b - 4, 28), _uiHidden ? Lang.T("Показать UI") : Lang.T("Скрыть UI"), _uiHidden, "F10")) ToggleUi();
            if (Btn(new Rect(x + 3 * b, y, b - 4, 28), Lang.T("GIF 5 с"), false, Lang.T("Записать 5 секунд"))) StartCoroutine(GifCo(5, NewShotPath("").Replace(".png", ".gif")));
            if (Btn(new Rect(x + 4 * b, y, b - 4, 28), Lang.T("Развернуть"), false, Lang.T("Вернуть полную панель"))) { _mini = false; SaveSettings(); }
        }

        void PresetsTab(Live2DController c, Dictionary<string, float> lk, Rect r)
        {
            float x = r.x, y = r.y, iw = r.width;
            for (int kind = 0; kind < 2; kind++)
            {
                H(new Rect(x, y, iw, 22), kind == 0 ? Lang.T("Эмоции (лицо):") : Lang.T("Позы (голова, тело, руки):"));
                y += 24;
                int col = 0; const int cols = 4; float bw = iw / cols;
                foreach (var pr in Catalog.Presets)
                {
                    if (pr.Kind != kind) continue;
                    if (Btn(new Rect(x + col * bw, y, bw - 4, 28), pr.Name, IsLast(pr),
                        (kind == 0 ? Lang.T("Эмоция застынет на лице. ") : Lang.T("Поза застынет. ")) + Lang.T("Подправить можно на вкладке «Ползунки».")))
                        ApplyPreset(c, pr);
                    if (++col == cols) { col = 0; y += 32; }
                }
                if (col != 0) y += 32;
                if (Btn(new Rect(x, y, iw / 2 - 4, 26), kind == 0 ? Lang.T("Лицо — снова живое") : Lang.T("Тело — снова живое"), false,
                    Lang.T("Отпустить только ") + (kind == 0 ? Lang.T("лицо (моргание и эмоции игры вернутся)") : Lang.T("позу (тело снова двигается само)"))))
                { ReleaseSet(c, kind == 0 ? Catalog.FaceSet : Catalog.PoseSet); Say(kind == 0 ? Lang.T("Лицо отпущено") : Lang.T("Поза отпущена")); }
                if (Btn(new Rect(x + iw / 2, y, iw / 2 - 4, 26), Lang.T("Заморозить как сейчас"), false, Lang.T("Зафиксировать текущее положение всего тела и лица")))
                { foreach (var p in c.Model.Parameters) if (Catalog.Get(p.Id).Group != Catalog.Service) lk[p.Id] = p.Value; Say(Lang.T("Заморожено как сейчас")); }
                y += 40;
            }
            if (Btn(new Rect(x, y, iw / 2 - 4, 30), Lang.T("Рулетка: случайно!"), false, Lang.T("Случайная эмоция + случайная поза"))) Roulette(c);
            Lbl(new Rect(x + iw / 2 + 4, y, iw / 2, 44), Lang.T("Эмоция + поза сочетаются.\nЗаморожено параметров: ") + lk.Count);
        }

        void SlidersTab(Live2DController c, Dictionary<string, float> lk, Rect r)
        {
            var e = Event.current;
            float x = r.x, y = r.y, iw = r.width;
            int ng = Catalog.Groups.Length + 1;
            float gw = iw / 5;
            for (int i = 0; i < ng; i++)
            {
                string name = i < Catalog.Groups.Length ? Catalog.Groups[i] : Lang.T("Заморожено");
                if (Btn(new Rect(x + (i % 5) * gw, y + (i / 5) * 26, gw - 3, 23), name, _group == i)) { _group = i; _first = 0; }
            }
            y += 56;
            var shown = new List<CubismParameter>();
            foreach (var p in c.Model.Parameters)
            {
                var info = Catalog.Get(p.Id);
                if (_group == ng - 1 ? lk.ContainsKey(p.Id) : info.Group == _group) shown.Add(p);
            }
            int rows = Math.Min(MaxRows - 3, shown.Count);
            var listRect = new Rect(x, y, iw, rows * RowH);
            if (e.type == EventType.ScrollWheel && listRect.Contains(e.mousePosition)) { _first += e.delta.y > 0 ? 3 : -3; e.Use(); }
            _first = Mathf.Clamp(_first, 0, Math.Max(0, shown.Count - rows));
            for (int i = 0; i < rows; i++)
            {
                var p = shown[_first + i];
                var info = Catalog.Get(p.Id);
                float ry = y + i * RowH;
                bool locked = lk.ContainsKey(p.Id);
                var rowRect = new Rect(x, ry, iw, RowH);
                if (rowRect.Contains(e.mousePosition)) _hint = info.Hint + "   [" + p.Id + "]";
                if (e.type == EventType.Repaint && (i & 1) == 0) Fill(rowRect, new Color(1, 1, 1, 0.04f));
                if (Btn(new Rect(x, ry + 1, 26, RowH - 2), locked ? " *" : "", locked, Lang.T("* = заморожено. Клик — заморозить/отпустить этот параметр.")))
                { if (locked) lk.Remove(p.Id); else lk[p.Id] = p.Value; locked = !locked; }
                Lbl(new Rect(x + 32, ry + 3, 230, RowH), info.Name);
                float cur = locked ? lk[p.Id] : p.Value;
                float nv = Slider(c.name + p.Id, new Rect(x + 268, ry, iw - 328, RowH), cur, p.MinimumValue, p.MaximumValue, p.DefaultValue);
                if (Math.Abs(nv - cur) > 1e-6f) lk[p.Id] = nv;
                Lbl(new Rect(x + iw - 54, ry + 3, 54, RowH), nv.ToString("0.00"));
            }
            float by = y + Math.Max(1, rows) * RowH + 4;
            if (shown.Count == 0) Lbl(new Rect(x, y + 3, iw, 22), _group == ng - 1 ? Lang.T("Ничего не заморожено") : Lang.T("Нет параметров в этой группе"));
            else Lbl(new Rect(x, by, iw * 0.55f, 22), shown.Count > rows ? (_first + 1) + "–" + (_first + rows) + Lang.T(" из ") + shown.Count + Lang.T(", колёсико — листать") : Lang.T("Двойной клик по ползунку — по умолчанию"));
            if (shown.Count > 0 && Btn(new Rect(x + iw * 0.56f, by, iw * 0.22f - 4, 24), Lang.T("Группа: по умолч."), false, Lang.T("Вернуть все параметры этой группы к значениям по умолчанию")))
                foreach (var p in shown) lk[p.Id] = p.DefaultValue;
            if (shown.Count > 0 && Btn(new Rect(x + iw * 0.78f, by, iw * 0.22f, 24), Lang.T("Группа: отпустить"), false, Lang.T("Отдать параметры этой группы обратно игре")))
                foreach (var p in shown) lk.Remove(p.Id);
        }

        string _delAsk; float _delUntil;
        void PosesTab(Live2DController c, Rect r)
        {
            var e = Event.current;
            float x = r.x, y = r.y, iw = r.width;
            if (Btn(new Rect(x, y, iw / 2 - 4, 28), Lang.T("Сохранить текущую позу"), false, Lang.T("Сохраняет всё замороженное (или всю текущую позу, если ничего не заморожено)"))) SavePose(c);
            if (Btn(new Rect(x + iw / 2, y, iw / 2 - 4, 28), Lang.T("Открыть папку с позами"), false, Lang.T("Позы — обычные текстовые файлы, их можно переименовать или переслать"))) Application.OpenURL("file://" + _poseDir);
            y += 36;
            var files = PoseFiles(Key2(c));
            if (files.Count == 0) { Lbl(new Rect(x, y, iw, 44), Lang.T("Пока нет сохранённых поз для «") + Key2(c) + Lang.T("».\nНастрой позу и нажми «Сохранить текущую позу».")); return; }
            int rows = Math.Min(MaxRows - 8, files.Count);
            var listRect = new Rect(x, y, iw, rows * 28);
            if (e.type == EventType.ScrollWheel && listRect.Contains(e.mousePosition)) { _poseFirst += e.delta.y > 0 ? 2 : -2; e.Use(); }
            _poseFirst = Mathf.Clamp(_poseFirst, 0, Math.Max(0, files.Count - rows));
            for (int i = 0; i < rows; i++)
            {
                var f = files[_poseFirst + i];
                float ry = y + i * 28;
                int num = _poseFirst + i + 1;
                if (Btn(new Rect(x + iw - 194, ry, 86, 26), Lang.T("+ кадр"), _seq.Contains(f), Lang.T("Добавить эту позу в аниматор (внизу)"))) { _seq.Add(f); _seqPlay = false; }
                if (Btn(new Rect(x, ry, iw - 200, 26), (num <= 9 ? num + ".  " : "     ") + PoseTitle(f), false, num <= 9 ? Lang.T("Клик — загрузить. Или в игре: Shift+") + num : Lang.T("Клик — загрузить эту позу"))) LoadPose(c, f);
                bool ask = _delAsk == f && Time.unscaledTime < _delUntil;
                if (Btn(new Rect(x + iw - 104, ry, 104, 26), ask ? Lang.T("Точно?") : Lang.T("Удалить"), ask, ask ? Lang.T("Кликни ещё раз, чтобы удалить") : Lang.T("Удалить файл позы (спросит ещё раз)")))
                {
                    if (!ask) { _delAsk = f; _delUntil = Time.unscaledTime + 3f; }
                    else { _delAsk = null; try { File.Delete(f); Say(Lang.T("Удалено: ") + PoseTitle(f)); } catch (Exception ex) { Loader.Log("del: " + ex.Message); } }
                }
            }
            Lbl(new Rect(x, y + rows * 28 + 4, iw, 22), (files.Count > rows ? Lang.T("Колёсико — листать (") + files.Count + Lang.T(" поз). ") : "") + Lang.T("Shift+1…9 — быстро включить позу с этим номером."));
            AnimatorPanel(c, files, x, y + rows * 28 + 34, iw);
        }
    }
}
