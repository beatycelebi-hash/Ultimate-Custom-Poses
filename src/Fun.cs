// MacTools — "fun" features: smooth transitions, looping animations, follow-the-cursor,
// roulette/slideshow, photo mode (camera zoom/pan, timer, burst), GIF recording.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using Live2D.Cubism.Core;

namespace MacTools
{
    public class Anim
    {
        public string Name, Hint;
        public Action<float, Dictionary<string, float>, Dictionary<string, float>> F; // t, absolute, additive
        public Anim(string n, string h, Action<float, Dictionary<string, float>, Dictionary<string, float>> f) { Name = n; Hint = h; F = f; }
    }

    public partial class Tools
    {
        // ---------- state ----------
        bool _smooth = true, _follow, _recording, _photo, _slide;
        float _animSpeed = 1f, _animT, _slideNext, _slideEvery = 4f, _timerAt, _smoothK = 7f;
        int _bgMode, _gifSize = 480, _slideIdx;
        Rect _panelRect;
        readonly HashSet<string> _animOn = new HashSet<string>();
        readonly Dictionary<string, float> _abs = new Dictionary<string, float>(), _add = new Dictionary<string, float>();
        // per controller: smoothed shown value of locked params; what we wrote last frame (base, written)
        readonly Dictionary<string, Dictionary<string, float>> _shownV = new Dictionary<string, Dictionary<string, float>>();
        readonly Dictionary<string, Dictionary<string, Vector2>> _written = new Dictionary<string, Dictionary<string, Vector2>>();
        const float NoLook = 1e30f;
        Vector2 _look, _fakeLook = new Vector2(NoLook, NoLook);
        static readonly Color32[] BgColors = { new Color32(0, 0, 0, 0), new Color32(255, 255, 255, 255), new Color32(0, 0, 0, 255), new Color32(0, 177, 64, 255), new Color32(0x70, 0x06, 0x18, 255), new Color32(255, 190, 215, 255) };
        static readonly string[] BgNames = { Lang.T("прозрачный"), Lang.T("белый"), Lang.T("чёрный"), Lang.T("хромакей"), Lang.T("бордовый"), Lang.T("розовый") };

        // Body lean that keeps the feet planted: BodyZ rotates the whole figure around the hips,
        // so the legs are swung back under her. s in [-1, 1].
        public static void Lean(Dictionary<string, float> d, float s, float amount = 0.025f)
        {
            float bz = Mathf.Clamp(s, -1, 1) * amount;
            Add(d, "ParamBodyZ", bz);
            if (bz > 0) { Add(d, "ParamLegL", 17.5f * bz); Add(d, "ParamLegR", 36.6f * bz); }
            else { Add(d, "ParamLegL", 43.6f * bz); Add(d, "ParamLegR", 17.7f * bz); }
        }
        static void Add(Dictionary<string, float> d, string k, float v) { float o; d.TryGetValue(k, out o); d[k] = o + v; }
        static float Ease(float x) { return x * x * (3 - 2 * x); }
        static float SS(float t, float hz, float ph = 0) { float u = Mathf.Repeat(t * hz + ph, 1f); return u < 0.5f ? Ease(u * 2) * 2 - 1 : 1 - Ease(u * 2 - 1) * 2; } // smooth triangle -1..1

        static float S(float t, float hz, float ph = 0) { return Mathf.Sin((t * hz + ph) * 3.14159265f * 2f); }
        static float Twitch(float t, float period, float ph)
        {   // short spike once per period
            float u = Mathf.Repeat(t / period + ph, 1f);
            return u < 0.12f ? Mathf.Sin(u / 0.12f * 3.14159265f) : 0f;
        }

        static readonly List<Anim> Anims = new List<Anim> {
            new Anim(Lang.T("Танец"), Lang.T("Плавно покачивает бёдрами в ритм ~100 BPM, голова и плечи идут следом"), (t, a, d) => {
                float b = 100f / 60f, w = SS(t, b / 2);
                Lean(d, w);
                d["ParamChestX"] = 0.9f * SS(t, b / 2, -0.06f);
                d["ParamHeadZ"] = -0.45f * SS(t, b / 2, -0.12f);
                d["ParamHeadX"] = 0.3f * SS(t, b / 2, -0.2f);
                d["ParamHeadY"] = 0.25f * (1 - Mathf.Abs(S(t, b / 2))) - 0.1f;
                d["ParamBodyX"] = 0.6f * w;
                d["ParamArmLUp"] = 0.08f + 0.06f * S(t, b / 2, 0.25f); d["ParamArmRUp"] = 0.08f - 0.06f * S(t, b / 2, 0.25f);
                for (int i = 0; i < 9; i++) d[Catalog.TailSet[i]] = (14f + 2f * i) * SS(t, b / 2, -0.1f - i * 0.04f);
                d["ParamEarL"] = 0.4f * SS(t, b / 2, -0.15f); d["ParamEarR"] = 0.4f * SS(t, b / 2, -0.2f);
            }),
            new Anim(Lang.T("Танец с руками"), Lang.T("Руки по очереди вверх, бёдра в такт"), (t, a, d) => {
                float b = 110f / 60f, w = SS(t, b / 2);
                Lean(d, w);
                d["ParamChestX"] = 0.8f * w; d["ParamHeadZ"] = -0.4f * SS(t, b / 2, -0.1f);
                a["ParamArmLUp"] = 0.35f + 0.65f * Ease(Mathf.Max(0, w)); a["ParamArmRUp"] = 0.35f + 0.65f * Ease(Mathf.Max(0, -w));
                a["ParamArmLGesture"] = 2; a["ParamArmRGesture"] = 2;
                d["ParamHeadY"] = 0.2f * Mathf.Abs(S(t, b));
                for (int i = 0; i < 9; i++) d[Catalog.TailSet[i]] = 18f * SS(t, b / 2, -0.1f - i * 0.04f);
            }),
            new Anim(Lang.T("Рок!"), Lang.T("Трясёт головой в такт и показывает «козу»"), (t, a, d) => {
                float b = 140f / 60f;
                float hb = Mathf.Pow(Mathf.Abs(S(t, b / 2)), 0.6f);
                d["ParamHeadY"] = 0.9f - 1.8f * hb; d["ParamHeadZ"] = 0.2f * S(t, b / 4);
                a["ParamArmRUp"] = 1; a["ParamArmRGesture"] = 3; a["ParamEyeOpen"] = -0.4f; a["ParamMouthOpen"] = 0.7f; a["ParamMouthForm"] = 0.6f;
                Lean(d, 0.5f * S(t, b / 4));
            }),
            new Anim(Lang.T("Покачивается"), Lang.T("Медленно переносит вес и покачивает бёдрами"), (t, a, d) => {
                float w = SS(t, 0.22f);
                Lean(d, w); d["ParamChestX"] = 0.6f * SS(t, 0.22f, -0.05f); d["ParamHeadZ"] = -0.3f * SS(t, 0.22f, -0.1f); d["ParamBodyX"] = 0.5f * w;
            }),
            new Anim(Lang.T("Кивает «да»"), Lang.T("Кивает головой"), (t, a, d) => { d["ParamHeadY"] = 0.9f * S(t, 1.5f); }),
            new Anim(Lang.T("Мотает «нет»"), Lang.T("Мотает головой"), (t, a, d) => { d["ParamHeadX"] = 1f * S(t, 1.3f); d["ParamHeadZ"] = 0.15f * S(t, 1.3f); }),
            new Anim(Lang.T("Машет рукой"), Lang.T("Поднимает правую руку и машет ладонью"), (t, a, d) => {
                a["ParamArmRUp"] = 0.9f + 0.1f * S(t, 1.8f); a["ParamArmRGesture"] = 2f; d["ParamArmRRot"] = 1f * S(t, 1.8f); d["ParamHeadZ"] = 0.25f + 0.1f * S(t, 1.8f);
            }),
            new Anim(Lang.T("Виляет хвостом"), Lang.T("Хвост виляет волной от основания к кончику"), (t, a, d) => {
                for (int i = 0; i < 9; i++) d[Catalog.TailSet[i]] = (12f + i * 3f) * S(t, 1.4f, -i * 0.09f);
            }),
            new Anim(Lang.T("Ушки дёргаются"), Lang.T("Уши иногда вздрагивают, как у кошки"), (t, a, d) => {
                d["ParamEarL"] = 1f * Twitch(t, 2.3f, 0f); d["ParamEarR"] = 1f * Twitch(t, 3.1f, 0.4f);
            }),
            new Anim(Lang.T("Засыпает"), Lang.T("Клюёт носом: глаза закрываются, голова падает — и встрепенулась"), (t, a, d) => {
                float u = Mathf.Repeat(t / 6f, 1f);
                float sleep = u < 0.85f ? Mathf.SmoothStep(0, 1, u / 0.85f) : 1f - (u - 0.85f) / 0.15f;
                a["ParamEyeOpen"] = -0.15f - 0.85f * sleep; d["ParamHeadY"] = -0.9f * sleep; d["ParamHeadZ"] = 0.4f * sleep * S(t, 0.2f) + 0.2f * sleep;
            }),
            new Anim(Lang.T("Дышит глубоко"), Lang.T("Глубокий вдох — грудь и плечи поднимаются, голова чуть назад; выдох медленнее"), (t, a, d) => {
                float u = Mathf.Repeat(t * 0.2f, 1f);
                float br = u < 0.4f ? Ease(u / 0.4f) : 1 - Ease((u - 0.4f) / 0.6f);   // inhale 2 s, exhale 3 s
                d["ParamPhysicsBoobYL"] = d["ParamPhysicsBoobYR"] = 0.7f * br - 0.2f;
                d["ParamBodyY"] = 1f * br; d["ParamHeadY"] = 0.3f * br; d["ParamHeadZ"] = 0.08f * br;
                d["ParamArmLUp"] = d["ParamArmRUp"] = 0.06f * br; d["ParamChestX"] = 0.15f * br;
                a["ParamEyeOpen"] = -0.25f * br; a["ParamMouthOpen"] = 0.15f * (1 - br) * (u > 0.4f ? 1 : 0);
            }),
            new Anim(Lang.T("Качает ножкой"), Lang.T("Отводит левую ножку в сторону и обратно (видно в короткой одежде)"), (t, a, d) => { a["ParamLegL"] = 0.5f + 0.5f * S(t, 0.9f); }),
            new Anim(Lang.T("Переминается"), Lang.T("Переносит вес с ноги на ногу, корпус и голова следуют"), (t, a, d) => {
                float w = SS(t, 0.3f); Lean(d, 0.7f * w); d["ParamBodyX"] = -0.5f * w; d["ParamHeadZ"] = -0.25f * SS(t, 0.3f, -0.08f); d["ParamChestX"] = 0.5f * w;
            }),
            new Anim(Lang.T("Пританцовывает"), Lang.T("Шаги в стороны по очереди — то одна нога, то другая"), (t, a, d) => {
                float u = S(t, 0.9f); a["ParamLegL"] = Mathf.Max(0, u); a["ParamLegR"] = -Mathf.Max(0, -u); d["ParamBodyX"] = -0.4f * u; d["ParamHeadZ"] = 0.3f * u; d["ParamBodyY"] = 0.3f * Mathf.Abs(u);
            }),
            new Anim(Lang.T("Моргает часто"), Lang.T("Хлопает ресницами"), (t, a, d) => { a["ParamEyeOpen"] = -1f * Twitch(t, 0.7f, 0f); }),
            new Anim(Lang.T("Хихикает"), Lang.T("Трясётся от смеха"), (t, a, d) => {
                a["ParamEyesHappy"] = -1f; a["ParamMouthForm"] = 1f; a["ParamMouthOpen"] = 0.4f + 0.3f * S(t, 5f); d["ParamHeadY"] = 0.15f * S(t, 5f); d["ParamBodyY"] = 0.3f * S(t, 5f); a["ParamBlush"] = 1f;
            }),
            new Anim(Lang.T("Осматривается"), Lang.T("Смотрит по сторонам"), (t, a, d) => {
                float x = Mathf.PerlinNoise(t * 0.35f, 1.7f) * 2 - 1, y = Mathf.PerlinNoise(2.3f, t * 0.3f) * 2 - 1;
                a["ParamEyeballLX"] = a["ParamEyeballRX"] = Mathf.Clamp(x * 1.6f, -1, 1); a["ParamEyeballLY"] = a["ParamEyeballRY"] = Mathf.Clamp(y * 1.2f, -1, 1);
                d["ParamHeadX"] = x * 0.8f; d["ParamHeadY"] = y * 0.5f;
            }),
        };

        // ---------- per-frame parameter pipeline ----------
        void FunLateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            _animT += dt * _animSpeed;
            _abs.Clear(); _add.Clear();
            foreach (var an in Anims) if (_animOn.Contains(an.Name)) an.F(_animT, _abs, _add);
            LifeLateUpdate(dt);
            if (_follow) FollowCursor(dt);
            if (_photo) PhotoApply();
        }

        void ApplyParams(Live2DController c, bool isCurrent)
        {
            var key = Key2(c);
            Dictionary<string, float> lk; _locks.TryGetValue(key, out lk);
            Dictionary<string, float> sh; if (!_shownV.TryGetValue(key, out sh)) { sh = new Dictionary<string, float>(); _shownV[key] = sh; }
            Dictionary<string, Vector2> wr; if (!_written.TryGetValue(key, out wr)) { wr = new Dictionary<string, Vector2>(); _written[key] = wr; }
            bool fx = isCurrent && (_abs.Count > 0 || _add.Count > 0);
            if ((lk == null || lk.Count == 0) && !fx && sh.Count == 0 && wr.Count == 0) return;
            float a = 1f - Mathf.Exp(-Time.unscaledDeltaTime * (_slide ? 2.5f : _smoothK));
            var ps = c.Model.Parameters;
            bool changed = false;
            for (int i = 0; i < ps.Length; i++)
            {
                var p = ps[i]; var id = p.Id;
                float target = 0; bool locked = lk != null && lk.TryGetValue(id, out target);
                if (!locked) target = 0;
                bool hasAbs = fx && _abs.ContainsKey(id), hasAdd = fx && _add.ContainsKey(id);
                Vector2 w; bool hadW = wr.TryGetValue(id, out w);
                if (!locked && !hasAbs && !hasAdd)
                {
                    sh.Remove(id);
                    if (hadW) { if (Mathf.Approximately(p.Value, w.y)) { p.Value = w.x; changed = true; } wr.Remove(id); }   // animation stopped: restore what was there
                    continue;
                }
                // base value: the game's value this frame, unless the game did not touch it since we wrote it
                float baseV = hadW && Mathf.Approximately(p.Value, w.y) ? w.x : p.Value;
                float v = baseV;
                if (locked)
                {
                    float s0;
                    if (!_smooth && !_slide) s0 = target;
                    else if (!sh.TryGetValue(id, out s0)) s0 = Mathf.Lerp(baseV, target, a);
                    else s0 = Mathf.Abs(s0 - target) < 1e-4f ? target : Mathf.Lerp(s0, target, a);
                    sh[id] = s0; v = s0;
                }
                else sh.Remove(id);
                float t2;
                if (hasAbs) { _abs.TryGetValue(id, out t2); v = t2; }
                if (hasAdd) { _add.TryGetValue(id, out t2); v += t2; }
                v = Mathf.Clamp(v, p.MinimumValue, p.MaximumValue);
                p.Value = v; changed = true;
                if (locked) wr.Remove(id); else wr[id] = new Vector2(baseV, v);
            }
            if (changed) c.Model.ForceUpdateNow();
        }

        // ---------- character on screen ----------
        readonly Dictionary<Live2DController, Renderer[]> _rend = new Dictionary<Live2DController, Renderer[]>();
        float _rendRefresh;
        Rect _rectCache; float _rectAt; Live2DController _rectOf;
        Rect CharScreenRect(Live2DController c)   // screen pixels, y up; width 0 if unknown
        {
            var cam = Camera.main;
            if (cam == null || c == null) return new Rect();
            if (_rectOf == c && Time.unscaledTime < _rectAt) return _rectCache;
            float x0 = 1e9f, y0 = 1e9f, x1 = -1e9f, y1 = -1e9f;
            foreach (var dr in c.Model.Drawables)
            {
                if (dr == null || !dr.gameObject.activeInHierarchy) continue;
                var mr = dr.GetComponent<MeshRenderer>();
                if (mr == null || !mr.enabled) continue;
                var cr = dr.GetComponent<Live2D.Cubism.Rendering.CubismRenderer>();
                if (cr != null && cr.Color.a < 0.05f) continue;
                var vs = dr.VertexPositions; var tr = dr.transform;
                if (vs == null) continue;
                for (int i = 0; i < vs.Length; i += 3)
                {
                    var sp = cam.WorldToScreenPoint(tr.TransformPoint(vs[i]));
                    if (sp.x < x0) x0 = sp.x; if (sp.x > x1) x1 = sp.x; if (sp.y < y0) y0 = sp.y; if (sp.y > y1) y1 = sp.y;
                }
            }
            _rectCache = x1 > x0 ? Rect.MinMaxRect(x0, y0, x1, y1) : new Rect();
            _rectOf = c; _rectAt = Time.unscaledTime + 0.3f;
            return _rectCache;
        }

        void FollowCursor(float dt)
        {
            var c = Current(); if (c == null) return;
            Vector2 target;
            if (_fakeLook.x < NoLook) target = _fakeLook;
            else
            {
                var ptr = Pointer.current; if (ptr == null) return;
                Vector2 m = ptr.position.ReadValue();
                var r = CharScreenRect(c);
                if (r.width <= 0) return;
                // head ≈ upper part of the model's bounds (clamped to the screen)
                float hy = Mathf.Min(r.yMax - r.height * 0.11f, Screen.height * 0.92f);
                var head = new Vector2(r.center.x, hy);
                float reach = Mathf.Max(Screen.height * 0.45f, 1f);
                target = new Vector2(Mathf.Clamp((m.x - head.x) / reach, -1, 1), Mathf.Clamp((m.y - head.y) / reach, -1, 1));
            }
            _look = Vector2.Lerp(_look, target, 1f - Mathf.Exp(-dt * 8f));
            _abs["ParamEyeballLX"] = _abs["ParamEyeballRX"] = _look.x;
            _abs["ParamEyeballLY"] = _abs["ParamEyeballRY"] = _look.y;
            _abs["ParamHeadX"] = _look.x * 0.9f;
            _abs["ParamHeadY"] = _look.y * 0.7f;
            _abs["ParamBodyX"] = _look.x * 0.4f;
        }

        // ---------- roulette / slideshow / hotkeys ----------
        void Roulette(Live2DController c)
        {
            var emo = new List<Preset>(); var pose = new List<Preset>();
            foreach (var p in Catalog.Presets)
            {
                if (p.Kind == 0 && p.Name != Lang.T("Спокойная")) emo.Add(p);
                if (p.Kind == 1 && p.Name != Lang.T("Прямо") && !p.Name.StartsWith(Lang.T("Падает"))) pose.Add(p);
            }
            var e = emo[UnityEngine.Random.Range(0, emo.Count)];
            var po = pose[UnityEngine.Random.Range(0, pose.Count)];
            ApplyPreset(c, e); ApplyPreset(c, po);
            Say(Lang.T("Рулетка: ") + e.Name + " + " + po.Name);
        }

        void SlideStep()
        {
            var c = Current(); if (c == null) return;
            var files = PoseFiles(Key2(c));
            if (files.Count == 0) Roulette(c);
            else { _slideIdx %= files.Count; LoadPose(c, files[_slideIdx]); _slideIdx++; }
            _slideNext = Time.unscaledTime + _slideEvery;
        }

        void FunUpdate()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.shiftKey.isPressed && !_editing)
            {
                Key[] digits = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9 };
                for (int i = 0; i < 9; i++)
                    if (kb[digits[i]].wasPressedThisFrame)
                    {
                        var c = Current(); if (c == null) break;
                        var files = PoseFiles(Key2(c));
                        if (i < files.Count) LoadPose(c, files[i]); else Say(Lang.T("Нет позы №") + (i + 1) + Lang.T(" — сохрани её на вкладке «Мои позы»"));
                    }
            }
            if (_slide && Time.unscaledTime >= _slideNext) SlideStep();
            if (_timerAt > 0 && Time.unscaledTime >= _timerAt) { _timerAt = 0; Shot(false); }
            if (_photo) PhotoInput();
        }

        // ---------- photo mode ----------
        Camera _pcam; Vector3 _pBasePos; float _pBaseSize, _pBaseFov, _zoom = 1f; Vector2 _pan;
        void PhotoOn(bool on)
        {
            if (on == _photo) return;
            if (on)
            {
                _pcam = Camera.main;
                if (_pcam == null) { Say(Lang.T("Камера не найдена")); return; }
                _pBasePos = _pcam.transform.position; _pBaseSize = _pcam.orthographicSize; _pBaseFov = _pcam.fieldOfView;
                _zoom = 1f; _pan = Vector2.zero; _photo = true;
                Say(Lang.T("Фото-режим: колёсико — приблизить, правая кнопка мыши — двигать"));
            }
            else
            {
                if (_pcam != null) { _pcam.transform.position = _pBasePos; _pcam.orthographicSize = _pBaseSize; _pcam.fieldOfView = _pBaseFov; }
                _photo = false; Say(Lang.T("Камера вернулась на место"));
            }
        }
        void PhotoApply()
        {
            if (_pcam == null) { _photo = false; return; }
            if (_pcam.orthographic) _pcam.orthographicSize = _pBaseSize / _zoom;
            else _pcam.fieldOfView = Mathf.Clamp(_pBaseFov / _zoom, 5f, 120f);
            _pcam.transform.position = _pBasePos + _pcam.transform.right * _pan.x + _pcam.transform.up * _pan.y;
        }
        float WorldPerPixel()
        {
            if (_pcam == null) return 0.01f;
            if (_pcam.orthographic) return 2f * _pcam.orthographicSize / Mathf.Max(1f, _pcam.pixelRect.height);
            float dist = 10f;
            return 2f * dist * Mathf.Tan(_pcam.fieldOfView * 0.5f * 0.0174532925f) / Mathf.Max(1f, _pcam.pixelRect.height);
        }
        bool PointerOverPanel()
        {
            if (!_show) return false;
            var ptr = Pointer.current; if (ptr == null) return false;
            var m = ptr.position.ReadValue();
            var g = new Vector2(m.x / _scale, (Screen.height - m.y) / _scale);
            return _panelRect.Contains(g);
        }
        void PhotoInput()
        {
            var mouse = Mouse.current; if (mouse == null || PointerOverPanel()) return;
            float sc = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(sc) > 0.01f) SetZoom(_zoom * (sc > 0 ? 1.12f : 1f / 1.12f));
            if (mouse.rightButton.isPressed)
            {
                var d = mouse.delta.ReadValue();
                _pan -= d * WorldPerPixel();
            }
            var kb = Keyboard.current;
            if (kb != null)
            {
                float step = 400f * Time.unscaledDeltaTime * WorldPerPixel();
                if (kb[Key.LeftArrow].isPressed) _pan.x -= step;
                if (kb[Key.RightArrow].isPressed) _pan.x += step;
                if (kb[Key.UpArrow].isPressed) _pan.y += step;
                if (kb[Key.DownArrow].isPressed) _pan.y -= step;
            }
        }
        void SetZoom(float z) { _zoom = Mathf.Clamp(z, 0.5f, 6f); }

        System.Collections.IEnumerator BurstCo(int n)
        {
            for (int i = 0; i < n; i++)
            {
                yield return StartCoroutine(ShotCo(NewShotPath(Lang.T(" серия ") + (i + 1)), false));
                yield return new WaitForSecondsRealtime(0.35f);
            }
            Say(Lang.T("Серия из ") + n + Lang.T(" кадров готова"));
        }

        // ---------- GIF recording ----------
        System.Collections.IEnumerator GifCo(float seconds, string path, bool allowBoom = true)
        {
            var c = Current();
            bool wasShow = _show; _show = false; _statusUntil = 0; _recording = true;
            yield return null;
            var frames = new List<Color32[]>();
            int ow = 0, oh = 0; RectInt crop = new RectInt();
            float start = Time.unscaledTime, next = start; const float fps = 25f;
            Texture2D tex = null;
            while (Time.unscaledTime - start < seconds)
            {
                yield return new WaitForEndOfFrame();
                if (Time.unscaledTime < next) continue;
                next += 1f / fps;
                if (frames.Count == 0)
                {
                    var r = CharScreenRect(c);
                    Rect sr = r.width > 0 ? Rect.MinMaxRect(r.xMin - r.width * 0.06f, r.yMin - r.height * 0.03f, r.xMax + r.width * 0.06f, r.yMax + r.height * 0.03f) : new Rect(0, 0, Screen.width, Screen.height);
                    if (_follow || _anyBigMotion()) sr = Rect.MinMaxRect(sr.xMin - sr.width * 0.15f, sr.yMin, sr.xMax + sr.width * 0.15f, sr.yMax);
                    var vp = GameViewport();   // the game is letter-boxed: never record the black bars
                    int x0 = Mathf.Clamp((int)sr.xMin, (int)vp.xMin, (int)vp.xMax - 2), y0 = Mathf.Clamp((int)sr.yMin, (int)vp.yMin, (int)vp.yMax - 2);
                    int x1 = Mathf.Clamp((int)sr.xMax, x0 + 2, (int)vp.xMax), y1 = Mathf.Clamp((int)sr.yMax, y0 + 2, (int)vp.yMax);
                    crop = new RectInt(x0, y0, x1 - x0, y1 - y0);
                    float k = Mathf.Min(1f, (float)_gifSize / Mathf.Max(crop.width, crop.height));
                    ow = Mathf.Max(2, (int)(crop.width * k)); oh = Mathf.Max(2, (int)(crop.height * k));
                    tex = new Texture2D(crop.width, crop.height, TextureFormat.RGBA32, false);
                }
                tex.ReadPixels(new Rect(crop.x, crop.y, crop.width, crop.height), 0, 0, false);
                frames.Add(Downscale(tex.GetPixels32(), crop.width, crop.height, ow, oh));
            }
            if (tex != null) Destroy(tex);
            _recording = false; _show = wasShow;
            if (frames.Count == 0) { Say(Lang.T("GIF: нет кадров")); yield break; }
            if (_gifBoom && allowBoom) for (int i = frames.Count - 2; i > 0; i--) frames.Add(frames[i]);   // boomerang: forward, then back
            Say(Lang.T("Сохраняю GIF (") + frames.Count + Lang.T(" кадров)…"));
            bool done = false; string err = null;
            int delay = Mathf.RoundToInt(100f / fps);
            var th = new System.Threading.Thread(() =>
            {
                try { Gif.Save(path, frames, ow, oh, delay); } catch (Exception e) { err = e.ToString(); }
                done = true;
            });
            th.IsBackground = true; th.Start();
            while (!done) yield return null;
            if (err != null) { Loader.Log("gif: " + err); Say(Lang.T("Не получилось сохранить GIF")); }
            else Say(Lang.T("GIF сохранён: ") + Path.GetFileName(path) + " (" + ow + "x" + oh + ", " + frames.Count + Lang.T(" кадров)"));
        }
        System.Collections.IEnumerator UiShotCo(string path)
        {
            yield return new WaitForEndOfFrame();
            var t = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0, false);
            t.Apply();
            File.WriteAllBytes(path, ImageConversion.EncodeToPNG(t));
            Destroy(t);
        }
        static Rect GameViewport()
        {
            var cam = Camera.main;
            var r = cam != null ? cam.pixelRect : new Rect(0, 0, Screen.width, Screen.height);
            return Rect.MinMaxRect(Mathf.Max(0, Mathf.Ceil(r.xMin)), Mathf.Max(0, Mathf.Ceil(r.yMin)), Mathf.Min(Screen.width, Mathf.Floor(r.xMax)), Mathf.Min(Screen.height, Mathf.Floor(r.yMax)));
        }

        // Cut the letter-box bars off a full-screen capture made at k x screen size.
        static Texture2D CropToViewport(Texture2D t)
        {
            var vp = GameViewport();
            float k = (float)t.width / Screen.width;
            int x0 = (int)(vp.xMin * k), y0 = (int)(vp.yMin * k), w = Math.Min(t.width - x0, (int)(vp.width * k)), h = Math.Min(t.height - y0, (int)(vp.height * k));
            if (w >= t.width - 1 && h >= t.height - 1) return t;
            var src = t.GetPixels32(); var dst = new Color32[w * h];
            for (int y = 0; y < h; y++) Array.Copy(src, (y + y0) * t.width + x0, dst, y * w, w);
            var o = new Texture2D(w, h, TextureFormat.RGBA32, false);
            o.SetPixels32(dst); o.Apply();
            UnityEngine.Object.Destroy(t);
            return o;
        }
        bool _anyBigMotion() { return _seqPlay || _animOn.Contains(Lang.T("Танец")) || _animOn.Contains(Lang.T("Мотает «нет»")) || _animOn.Contains(Lang.T("Осматривается")); }

        static Color32[] Downscale(Color32[] src, int sw, int sh, int dw, int dh)
        {
            var dst = new Color32[dw * dh];
            for (int y = 0; y < dh; y++)
            {
                int sy0 = y * sh / dh, sy1 = Math.Max(sy0 + 1, (y + 1) * sh / dh);
                for (int x = 0; x < dw; x++)
                {
                    int sx0 = x * sw / dw, sx1 = Math.Max(sx0 + 1, (x + 1) * sw / dw);
                    int r = 0, g = 0, b = 0, n = 0;
                    for (int yy = sy0; yy < sy1; yy++)
                    {
                        int row = yy * sw;
                        for (int xx = sx0; xx < sx1; xx++) { var p = src[row + xx]; r += p.r; g += p.g; b += p.b; n++; }
                    }
                    dst[y * dw + x] = new Color32((byte)(r / n), (byte)(g / n), (byte)(b / n), 255);
                }
            }
            return dst;
        }

        // ---------- overlay (timer countdown, REC) ----------
        void FunOverlay()
        {
            if (_timerAt > 0)
            {
                int n = Mathf.CeilToInt(_timerAt - Time.unscaledTime);
                var old = GUI.matrix;
                float k = _scale * 6f;
                GUI.matrix = Matrix4x4.Scale(new Vector3(k, k, 1));
                float cx = Screen.width / k / 2, cy = Screen.height / k / 2;
                Fill(new Rect(cx - 14, cy - 14, 28, 28), new Color(0, 0, 0, 0.45f));
                GUI.Label(new Rect(cx - 6, cy - 11, 30, 24), n.ToString());
                GUI.matrix = old;
            }
        }

        // ---------- tabs ----------
        void AliveTab(Live2DController c, Rect r)
        {
            float x = r.x, y = r.y, iw = r.width, b3 = iw / 3;
            if (Btn(new Rect(x, y, b3 - 4, 28), _follow ? Lang.T("Следит за курсором: ДА") : Lang.T("Следить за курсором"), _follow, Lang.T("Глаза и голова поворачиваются за указателем мыши")))
            { _follow = !_follow; if (!_follow) _fakeLook = new Vector2(NoLook, NoLook); Say(_follow ? Lang.T("Смотрит на курсор") : Lang.T("Больше не следит")); }
            if (Btn(new Rect(x + b3, y, b3 - 4, 28), _smooth ? Lang.T("Плавные переходы: ДА") : Lang.T("Плавные переходы: нет"), _smooth, Lang.T("Эмоции и позы перетекают друг в друга, а не прыгают")))
            { _smooth = !_smooth; SaveSettings(); }
            if (Btn(new Rect(x + 2 * b3, y, 32, 28), " -", false, Lang.T("Медленнее"))) { _animSpeed = Mathf.Max(0.25f, _animSpeed - 0.25f); SaveSettings(); }
            Lbl(new Rect(x + 2 * b3 + 38, y + 4, b3 - 80, 24), Lang.T("скорость x") + _animSpeed.ToString("0.##"));
            if (Btn(new Rect(x + iw - 36, y, 32, 28), " +", false, Lang.T("Быстрее"))) { _animSpeed = Mathf.Min(3f, _animSpeed + 0.25f); SaveSettings(); }
            y += 36;
            H(new Rect(x, y, iw, 22), Lang.T("Анимации по кругу (можно включить несколько):"));
            y += 24;
            int col = 0; const int cols = 4; float bw = iw / cols;
            foreach (var an in Anims)
            {
                bool on = _animOn.Contains(an.Name);
                if (Btn(new Rect(x + col * bw, y, bw - 4, 28), an.Name, on, an.Hint + (on ? Lang.T(" (клик — выключить)") : "")))
                { if (on) _animOn.Remove(an.Name); else _animOn.Add(an.Name); }
                if (++col == cols) { col = 0; y += 32; }
            }
            if (col != 0) y += 32;
            if (Btn(new Rect(x, y, iw / 2 - 4, 26), Lang.T("Остановить все анимации"), false, Lang.T("Выключить все анимации и слежение"))) { _animOn.Clear(); _follow = false; _slide = false; Say(Lang.T("Анимации остановлены")); }
            if (Btn(new Rect(x + iw / 2, y, iw / 2 - 4, 26), _slide ? Lang.T("Слайд-шоу: стоп") : Lang.T("Слайд-шоу поз"), _slide,
                Lang.T("Перебирает твои сохранённые позы (или случайные, если поз нет) с плавными переходами")))
            { _slide = !_slide; if (_slide) { _slideNext = 0; Say(Lang.T("Слайд-шоу: каждые ") + _slideEvery + Lang.T(" с")); } }
            y += 30;
            if (_slide)
            {
                H(new Rect(x, y + 2, 200, 22), Lang.T("Смена позы каждые:"));
                float[] opts = { 2, 4, 8 };
                for (int i = 0; i < 3; i++) if (Btn(new Rect(x + 200 + i * 70, y, 64, 24), opts[i] + Lang.T(" с"), Mathf.Approximately(_slideEvery, opts[i]))) _slideEvery = opts[i];
                y += 28;
            }
            y += 6;
            y = PresetRow(c, r, y, 2, Lang.T("Хвост (если надет):"), Lang.T("Хвост — снова живой"));
            y = PresetRow(c, r, y, 4, Lang.T("Ноги (видно в короткой одежде):"), null);
            y = PresetRow(c, r, y, 3, Lang.T("Фигура (только пока игра запущена с модом):"), null);
        }

        float PresetRow(Live2DController c, Rect r, float y, int kind, string title, string releaseText)
        {
            float x = r.x, iw = r.width;
            H(new Rect(x, y, iw, 22), title);
            y += 22;
            int col = 0; const int cols = 5; float bw = iw / cols;
            foreach (var pr in Catalog.Presets)
            {
                if (pr.Kind != kind) continue;
                if (Btn(new Rect(x + col * bw, y, bw - 4, 26), pr.Name, IsLast(pr), Catalog.KindNames[kind] + ": " + pr.Name)) ApplyPreset(c, pr);
                if (++col == cols) { col = 0; y += 29; }
            }
            if (releaseText != null)
            {
                if (Btn(new Rect(x + col * bw, y, bw - 4, 26), releaseText, false, Lang.T("Отдать обратно игре (физика)"))) ReleaseSet(c, Catalog.SetFor(kind));
                col++;
            }
            else if (kind != 3 && Btn(new Rect(x + col * bw, y, bw - 4, 26), Lang.T("Как в игре"), false, Lang.T("Отдать обратно игре"))) { ReleaseSet(c, Catalog.SetFor(kind)); col++; }
            if (col != 0) y += 29;
            return y + 4;
        }

        void PhotoTab(Live2DController c, Rect r)
        {
            float x = r.x, y = r.y, iw = r.width, b4 = iw / 4;
            H(new Rect(x, y, iw, 22), Lang.T("Камера:"));
            y += 24;
            if (Btn(new Rect(x, y, b4 - 4, 28), _photo ? Lang.T("Фото-режим: ВКЛ") : Lang.T("Фото-режим"), _photo, Lang.T("Колёсико мыши — приблизить, правая кнопка (или стрелки) — двигать кадр"))) PhotoOn(!_photo);
            if (Btn(new Rect(x + b4, y, b4 - 4, 28), Lang.T("Приблизить +"), false, Lang.T("Зум ближе"))) { PhotoOn(true); SetZoom(_zoom * 1.25f); }
            if (Btn(new Rect(x + 2 * b4, y, b4 - 4, 28), Lang.T("Отдалить -"), false, Lang.T("Зум дальше"))) { PhotoOn(true); SetZoom(_zoom / 1.25f); }
            if (Btn(new Rect(x + 3 * b4, y, b4 - 4, 28), Lang.T("Сбросить камеру"), false, Lang.T("Вернуть камеру как было"))) PhotoOn(false);
            y += 32;
            if (_photo) Lbl(new Rect(x, y, iw, 22), Lang.T("Зум x") + _zoom.ToString("0.00") + Lang.T(". Колёсико — зум, правая кнопка / стрелки — двигать."));
            y += 30;
            H(new Rect(x, y, iw, 22), Lang.T("Снимок:"));
            y += 24;
            if (Btn(new Rect(x, y, b4 - 4, 28), Lang.T("Таймер 3 с"), false, Lang.T("Снимок через 3 секунды (успеешь закрыть панель и навести красоту)"))) { _timerAt = Time.unscaledTime + 3; _show = false; }
            if (Btn(new Rect(x + b4, y, b4 - 4, 28), Lang.T("Таймер 10 с"), false, Lang.T("Снимок через 10 секунд"))) { _timerAt = Time.unscaledTime + 10; _show = false; }
            if (Btn(new Rect(x + 2 * b4, y, b4 - 4, 28), Lang.T("Серия x5"), false, Lang.T("5 снимков подряд — удобно с анимацией, потом выберешь лучший"))) StartCoroutine(BurstCo(5));
            if (Btn(new Rect(x + 3 * b4, y, b4 - 4, 28), Lang.T("Качество x") + _superSize, _superSize > 1, Lang.T("x1 = как экран, x2/x3 = в 2–3 раза больше пикселей"))) { _superSize = _superSize % 3 + 1; SaveSettings(); }
            y += 32;
            if (Btn(new Rect(x, y, 2 * b4 - 4, 28), Lang.T("Фон для «PNG без фона»: ") + BgNames[_bgMode % BgNames.Length], _bgMode != 0, Lang.T("Клик — сменить: прозрачный, белый, чёрный, хромакей, бордовый, розовый"))) { _bgMode = (_bgMode + 1) % BgNames.Length; SaveSettings(); }
            if (Btn(new Rect(x + 2 * b4, y, 2 * b4 - 4, 28), Lang.T("Открыть папку со снимками"), false, Lang.T("Рабочий стол → «MDRG Скриншоты»"))) { Directory.CreateDirectory(_shotDir); Application.OpenURL("file://" + _shotDir); }
            y += 40;
            H(new Rect(x, y, iw, 22), Lang.T("Анимированная GIF (включи анимацию на вкладке «Оживить»):"));
            y += 24;
            float[] secs = { 3, 5, 8 };
            for (int i = 0; i < 3; i++)
                if (Btn(new Rect(x + i * b4, y, b4 - 4, 28), "GIF " + secs[i] + Lang.T(" с"), false, Lang.T("Записать ") + secs[i] + Lang.T(" секунд. Панель спрячется на время записи.")))
                    StartCoroutine(GifCo(secs[i], NewShotPath("").Replace(".png", ".gif")));
            if (Btn(new Rect(x + 3 * b4, y, b4 - 4, 28), Lang.T("Размер ") + _gifSize, false, Lang.T("Размер GIF по большей стороне: 360 / 480 / 720 точек")))
            { _gifSize = _gifSize == 360 ? 480 : _gifSize == 480 ? 720 : 360; SaveSettings(); }
            y += 34;
            if (Btn(new Rect(x, y, 2 * b4 - 4, 28), _gifBoom ? Lang.T("Бумеранг: ДА (вперёд-назад)") : Lang.T("Бумеранг: нет"), _gifBoom, Lang.T("GIF проигрывается вперёд, потом назад — петля без рывка в конце")))
            { _gifBoom = !_gifBoom; SaveSettings(); }
            y += 36;
            Lbl(new Rect(x, y, iw, 66), Lang.T("Совет: F10 прячет кнопки игры — тогда в GIF и на снимках\nбудет только она и комната. GIF снимает область вокруг неё."));
        }

        // ---------- extra automation commands ----------
        bool FunCommand(string cmd, string arg, string[] parts)
        {
            if (cmd == "caption") { _capText = arg; SayInGame(arg); return true; }
            if (cmd == "sayhide") { HideGameSay(); return true; }
            if (cmd == "says") { File.WriteAllText(arg, DumpSays()); return true; }
            if (cmd == "capmode") { _capMode = int.Parse(arg); return true; }
            if (cmd == "stickers") { StartCoroutine(StickersCo()); return true; }
            if (cmd == "tab") { _tab = int.Parse(arg); _show = true; return true; }
            if (cmd == "boom") { _gifBoom = arg == "on"; return true; }
            if (cmd == "mini") { _mini = arg == "on"; return true; }
            if (cmd == "uishot") { StartCoroutine(UiShotCo(arg)); return true; }   // screen WITH the mod panel (for testing)
            if (cmd == "idle") { IdleAct(); return true; }
            if (cmd == "seq")
            {
                var c = Current(); if (c == null) return true;
                var files = PoseFiles(Key2(c)); _seq.Clear();
                for (int i = 1; i < parts.Length; i++) { int k = int.Parse(parts[i]) - 1; if (k >= 0 && k < files.Count) _seq.Add(files[k]); }
                if (_seq.Count >= 2) SeqStart(); else _seqPlay = false;
                return true;
            }
            if (cmd == "anim") { if (_animOn.Contains(arg)) _animOn.Remove(arg); else _animOn.Add(arg); return true; }
            if (cmd == "animoff") { _animOn.Clear(); return true; }
            if (cmd == "follow") { _follow = arg != "off"; return true; }
            if (cmd == "look") { _follow = true; _fakeLook = arg == "off" ? new Vector2(NoLook, NoLook) : new Vector2(float.Parse(parts[1], CI), float.Parse(parts[2], CI)); return true; }
            if (cmd == "smooth") { _smooth = arg == "on"; return true; }
            if (cmd == "photo") { if (arg == "off") PhotoOn(false); else { PhotoOn(true); SetZoom(float.Parse(parts[1], CI)); if (parts.Length > 3) _pan = new Vector2(float.Parse(parts[2], CI), float.Parse(parts[3], CI)); } return true; }
            if (cmd == "bg") { _bgMode = int.Parse(arg); return true; }
            if (cmd == "gif") { StartCoroutine(GifCo(float.Parse(parts[1], CI), parts[2])); return true; }
            if (cmd == "roulette") { var c = Current(); if (c != null) Roulette(c); return true; }
            if (cmd == "rends")
            {
                var sb = new System.Text.StringBuilder();
                var c = Current();
                var mine = c != null ? new HashSet<Renderer>(c.GetComponentsInChildren<Renderer>()) : new HashSet<Renderer>();
                foreach (var r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                {
                    if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                    var path = r.name; var t = r.transform.parent; int depth = 0;
                    while (t != null && depth++ < 6) { path = t.name + "/" + path; t = t.parent; }
                    sb.Append(mine.Contains(r) ? "M " : "- ").Append(r.GetType().Name).Append(' ').Append(path).Append(" layer=").Append(r.gameObject.layer)
                      .Append(" sl=").Append(r.sortingLayerID).Append(" so=").Append(r.sortingOrder).Append(" b=").Append(r.bounds.center).Append(r.bounds.size).Append('\n');
                }
                File.WriteAllText(arg, sb.ToString());
                return true;
            }
            if (cmd == "rect")
            {
                var r = CharScreenRect(Current());
                File.WriteAllText(arg, r.xMin + " " + r.yMin + " " + r.xMax + " " + r.yMax + " screen " + Screen.width + " " + Screen.height + "\n");
                return true;
            }
            return false;
        }
    }

    // Minimal animated-GIF writer: median-cut global palette over all frames + LZW.
    public static class Gif
    {
        public static void Save(string path, List<Color32[]> frames, int w, int h, int delayCs)
        {
            var hist = new int[32768];
            foreach (var f in frames) for (int i = 0; i < f.Length; i++) hist[Key(f[i])]++;
            var pal = MedianCut(hist, 256);
            var map = new byte[32768];
            for (int k = 0; k < 32768; k++)
            {
                if (hist[k] == 0) continue;
                int r = (k >> 10) << 3 | 4, g = ((k >> 5) & 31) << 3 | 4, b = (k & 31) << 3 | 4, best = 0, bd = 0x7fffffff;
                for (int j = 0; j < pal.Count; j++)
                {
                    var p = pal[j]; int dr = p.r - r, dg = p.g - g, db = p.b - b, d = dr * dr * 2 + dg * dg * 4 + db * db * 3;
                    if (d < bd) { bd = d; best = j; }
                }
                map[k] = (byte)best;
            }
            var fs = new MemoryStream();
            {
                W(fs, new byte[] { (byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'9', (byte)'a' });
                U16(fs, w); U16(fs, h); fs.WriteByte(0xF7); fs.WriteByte(0); fs.WriteByte(0);
                for (int j = 0; j < 256; j++) { var p = j < pal.Count ? pal[j] : new Color32(0, 0, 0, 255); fs.WriteByte(p.r); fs.WriteByte(p.g); fs.WriteByte(p.b); }
                W(fs, new byte[] { 0x21, 0xFF, 0x0B, (byte)'N', (byte)'E', (byte)'T', (byte)'S', (byte)'C', (byte)'A', (byte)'P', (byte)'E', (byte)'2', (byte)'.', (byte)'0', 0x03, 0x01, 0, 0, 0 });
                var idx = new byte[w * h];
                foreach (var f in frames)
                {
                    W(fs, new byte[] { 0x21, 0xF9, 0x04, 0x00 }); U16(fs, delayCs); fs.WriteByte(0); fs.WriteByte(0);
                    fs.WriteByte(0x2C); U16(fs, 0); U16(fs, 0); U16(fs, w); U16(fs, h); fs.WriteByte(0);
                    for (int y = 0; y < h; y++)   // Unity rows are bottom-up
                    {
                        int src = (h - 1 - y) * w, dst = y * w;
                        for (int x = 0; x < w; x++) idx[dst + x] = map[Key(f[src + x])];
                    }
                    Lzw(fs, idx);
                }
                fs.WriteByte(0x3B);
            }
            File.WriteAllBytes(path, fs.ToArray());
        }

        static int Key(Color32 c) { return (c.r >> 3) << 10 | (c.g >> 3) << 5 | (c.b >> 3); }
        static void W(Stream s, byte[] b) { s.Write(b, 0, b.Length); }
        static void U16(Stream s, int v) { s.WriteByte((byte)(v & 255)); s.WriteByte((byte)(v >> 8)); }

        static List<Color32> MedianCut(int[] hist, int n)
        {
            var all = new List<int>();
            for (int k = 0; k < 32768; k++) if (hist[k] > 0) all.Add(k);
            var boxes = new List<List<int>> { all };
            while (boxes.Count < n)
            {
                int bi = -1; long bestScore = 0; int bestCh = 0;
                for (int i = 0; i < boxes.Count; i++)
                {
                    var bx = boxes[i]; if (bx.Count < 2) continue;
                    int[] mn = { 31, 31, 31 }, mx = { 0, 0, 0 }; long cnt = 0;
                    foreach (var k in bx)
                    {
                        int[] ch = { k >> 10, (k >> 5) & 31, k & 31 };
                        for (int q = 0; q < 3; q++) { if (ch[q] < mn[q]) mn[q] = ch[q]; if (ch[q] > mx[q]) mx[q] = ch[q]; }
                        cnt += hist[k];
                    }
                    int c = 0; for (int q = 1; q < 3; q++) if (mx[q] - mn[q] > mx[c] - mn[c]) c = q;
                    long score = (long)(mx[c] - mn[c]) * (long)Math.Sqrt(cnt);
                    if (score > bestScore) { bestScore = score; bi = i; bestCh = c; }
                }
                if (bi < 0) break;
                var b = boxes[bi];
                int sh = bestCh == 0 ? 10 : bestCh == 1 ? 5 : 0;
                b.Sort((p, q) => ((p >> sh) & 31).CompareTo((q >> sh) & 31));
                long total = 0; foreach (var k in b) total += hist[k];
                long acc = 0; int cut = 1;
                for (int i = 0; i < b.Count - 1; i++) { acc += hist[b[i]]; if (acc * 2 >= total) { cut = i + 1; break; } cut = i + 1; }
                boxes[bi] = b.GetRange(0, cut);
                boxes.Add(b.GetRange(cut, b.Count - cut));
            }
            var pal = new List<Color32>();
            foreach (var bx in boxes)
            {
                long r = 0, g = 0, bb = 0, c = 0;
                foreach (var k in bx) { long hcount = hist[k]; r += ((k >> 10) << 3 | 4) * hcount; g += ((((k >> 5) & 31) << 3) | 4) * hcount; bb += ((k & 31) << 3 | 4) * hcount; c += hcount; }
                if (c == 0) continue;
                pal.Add(new Color32((byte)(r / c), (byte)(g / c), (byte)(bb / c), 255));
            }
            if (pal.Count == 0) pal.Add(new Color32(0, 0, 0, 255));
            return pal;
        }

        class Bits
        {
            readonly Stream _s; readonly byte[] _blk = new byte[255]; int _n, _acc, _nb;
            public Bits(Stream s) { _s = s; }
            public void Put(int code, int size)
            {
                _acc |= code << _nb; _nb += size;
                while (_nb >= 8) { Byte((byte)(_acc & 255)); _acc >>= 8; _nb -= 8; }
            }
            void Byte(byte b) { _blk[_n++] = b; if (_n == 255) FlushBlock(); }
            void FlushBlock() { if (_n == 0) return; _s.WriteByte((byte)_n); _s.Write(_blk, 0, _n); _n = 0; }
            public void Finish() { if (_nb > 0) { Byte((byte)(_acc & 255)); _acc = 0; _nb = 0; } FlushBlock(); _s.WriteByte(0); }
        }

        static void Lzw(Stream s, byte[] idx)
        {
            const int clear = 256, eoi = 257;
            s.WriteByte(8);
            var bits = new Bits(s);
            var dict = new Dictionary<int, int>(8192);
            int size = 9, next = 258;
            bits.Put(clear, size);
            int prefix = idx[0];
            for (int i = 1; i < idx.Length; i++)
            {
                int k = idx[i], key = (prefix << 8) | k, code;
                if (dict.TryGetValue(key, out code)) { prefix = code; continue; }
                bits.Put(prefix, size);
                if (next < 4096)
                {
                    dict[key] = next++;
                    if (next - 1 >= (1 << size) && size < 12) size++;
                }
                else { bits.Put(clear, size); dict.Clear(); size = 9; next = 258; }
                prefix = k;
            }
            bits.Put(prefix, size);
            bits.Put(eoi, size);
            bits.Finish();
        }
    }
}
