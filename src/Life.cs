// MacTools — "life": lip sync with the game's speech bubble, idle chatter,
// and the pose animator (key poses -> smooth looping animation).
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using Live2D.Cubism.Core;

namespace MacTools
{
    public partial class Tools
    {
        bool _lipSync = true, _chatter = true, _gifBoom;
        static readonly System.Random Rng = new System.Random();
        static T Pick<T>(T[] a) { return a[Rng.Next(a.Length)]; }
        static float Rnd(float a, float b) { return a + (float)Rng.NextDouble() * (b - a); }

        // ---------- timed reactions (additive, faded in/out) ----------
        class Fx { public float T0, Dur; public Action<float, Dictionary<string, float>> F; }
        readonly List<Fx> _fx = new List<Fx>();
        void PlayFx(float dur, Action<float, Dictionary<string, float>> f)
        {
            _fx.Clear();   // one reaction at a time
            _fx.Add(new Fx { T0 = Time.unscaledTime, Dur = dur, F = f });
        }

        // ---------- lip sync ----------
        bool _lipHooked; float _mouthTarget, _mouth, _mouthForm, _lastGlyph = -9;
        void HookLip()
        {
            if (_lipHooked) return;
            _lipHooked = true;
            try { Fungus.WriterSignals.OnWriterGlyph += OnGlyph; } catch (Exception e) { Loader.Log("lip hook: " + e.Message); }
        }
        void OnGlyph(Fungus.Writer w, char ch)
        {
            try
            {
                if (!_lipSync || w == null) return;
                var sd = _say ?? GameSay();
                if (sd == null || w != sd.GetWriter()) return;   // only her own bubble, not the narrator box
                _lipGot = true; _lipN++;
                MouthFor(ch);
            }
            catch { }
        }

        // Mouth shape for one typed character.
        void MouthFor(char ch)
        {
            char l = char.ToLowerInvariant(ch);
            _lastGlyph = Time.unscaledTime;
            if ("аеёиоуыэюяіїєaeiouy".IndexOf(l) >= 0) { _mouthTarget = Rnd(0.65f, 1f); _mouthForm = "оуюou".IndexOf(l) >= 0 ? -0.4f : 0.3f; }
            else if ("мбпmbp".IndexOf(l) >= 0) _mouthTarget = 0f;   // lips closed
            else if (".,!?…;:-~".IndexOf(l) >= 0) { _mouthTarget = 0f; _lastGlyph = Time.unscaledTime + 0.15f; }
            else if (char.IsWhiteSpace(l)) _mouthTarget = 0.1f;
            else _mouthTarget = Rnd(0.25f, 0.45f);
        }

        // Fallback: if the game shows our phrase at once (Enter/click skipped the typing), no glyphs arrive —
        // then "speak" the text ourselves at a normal typing pace.
        string _lipText; float _lipStart; bool _lipGot, _lipTail; int _lipIdx, _lipN;
        void LipExpect(string text) { _lipText = text; _lipStart = Time.unscaledTime; _lipGot = false; _lipTail = false; _lipIdx = 0; _lipN = 0; }
        void LipFallback(float now)
        {
            if (_lipText == null) return;
            if (!_lipSync) { _lipText = null; return; }
            if (_lipGot && !_lipTail)
            {
                // typing started; if it was cut short by a click, speak the rest ourselves
                bool writing = true;
                try { var sd = _say; writing = sd != null && sd.GetWriter() != null && sd.GetWriter().IsWriting; } catch { }
                if (writing) return;
                if (_lipN >= _lipText.Length - 2) { _lipText = null; return; }
                _lipTail = true; _lipIdx = _lipN; _lipStart = now - 0.15f - _lipIdx / 22f;
            }
            float u = now - _lipStart - 0.15f;
            if (u < 0) return;
            int want = Mathf.Min(_lipText.Length, (int)(u * 22f) + 1);
            while (_lipIdx < want) { _lastGlyph = now; MouthFor(_lipText[_lipIdx++]); }
            if (_lipIdx >= _lipText.Length) _lipText = null;
        }

        // ---------- per frame (called from FunLateUpdate after the loop animations) ----------
        void LifeLateUpdate(float dt)
        {
            float now = Time.unscaledTime;
            if (_seqPlay) SeqApply(dt);
            // reactions
            for (int i = _fx.Count - 1; i >= 0; i--)
            {
                var f = _fx[i]; float u = now - f.T0;
                if (u > f.Dur) { _fx.RemoveAt(i); continue; }
                float env = Ease(Mathf.Clamp01(u / 0.18f)) * Ease(Mathf.Clamp01((f.Dur - u) / 0.45f));
                var tmp = new Dictionary<string, float>();
                f.F(u, tmp);
                foreach (var kv in tmp) Add(_add, kv.Key, kv.Value * env);
            }
            // mouth
            LipFallback(now);
            if (_lipSync)
            {
                bool talking = now - _lastGlyph < 0.16f;
                if (!talking) _mouthTarget = 0;
                _mouth = Mathf.Lerp(_mouth, _mouthTarget, 1f - Mathf.Exp(-dt * 28f));
                if (talking || _mouth > 0.02f)
                {
                    _abs["ParamMouthOpen"] = _mouth;
                    Add(_add, "ParamMouthForm", _mouthForm * _mouth * 0.5f);
                }
            }
        }

        // ---------- input: idle ----------
        float _lastInput, _idleNext = 45f, _autoHideAt;
        bool _wasAway;
        void LifeUpdate()
        {
            HookLip();
            float now = Time.unscaledTime;
            var mouse = Mouse.current; var kb = Keyboard.current;
            bool input = (mouse != null && (mouse.delta.ReadValue().sqrMagnitude > 0.5f || mouse.leftButton.isPressed || mouse.rightButton.isPressed))
                         || (kb != null && kb.anyKey.isPressed);
            if (input)
            {
                if (_wasAway && _chatter && !GameTalking()) { SayAuto(Pick(BackPhrases)); PlayFx(2f, (u, d) => { d["ParamEyesHappy"] = -1; d["ParamMouthForm"] = 1; d["ParamHeadZ"] = 0.25f; }); }
                _wasAway = false; _lastInput = now;
            }
            if (_autoHideAt > 0 && now > _autoHideAt) { _autoHideAt = 0; if (_sayShown) HideGameSay(); }

            if (_chatter && !_recording && !_busy && now - _lastInput > _idleNext && !GameTalking())
            {
                _lastInput = now; _idleNext = Rnd(40f, 90f);
                IdleAct();
                if (now > 300 && !_wasAway) _wasAway = true;
            }
        }

        bool GameTalking()
        {
            try
            {
                var m = Fungus.SayDialog.MainSayDialog;
                if (m != null && m != _say && m.isActiveAndEnabled)
                {
                    var cg = m.GetComponent<CanvasGroup>();
                    if (cg == null || cg.alpha > 0.1f) return true;
                }
                if (_say != null && _say.isActiveAndEnabled && !_sayShown) return true;   // the game itself is using her bubble
            }
            catch { }
            return false;
        }

        void SayAuto(string text)
        {
            SayInGame(text);
            _autoHideAt = Time.unscaledTime + 2.2f + text.Length * 0.07f;
        }

        static readonly string[] BackPhrases = { Lang.T("О, ты вернулся!"), Lang.T("С возвращением!"), Lang.T("Наконец-то!"), Lang.T("Я скучала~") };
        // ---------- idle chatter ----------
        void IdleAct()
        {
            int h = DateTime.Now.Hour;
            bool night = h >= 23 || h < 5, morning = h >= 5 && h < 10;
            string[] day = { Lang.T("Скууучно…"), Lang.T("Ты тут?"), Lang.T("Мяу."), Lang.T("Поиграем?"), Lang.T("Бип-буп. Жду команд."), Lang.T("Хм-хм-хм~"), Lang.T("О чём думаешь?"), Lang.T("Обрати на меня внимание!"), Lang.T("Ня~"), Lang.T("Можно меня погладить?") };
            string[] nightP = { Lang.T("Уже поздно…"), Lang.T("*зевает*"), Lang.T("Пойдём спать?"), Lang.T("Глазки слипаются…"), Lang.T("Мрр… сонно…") };
            string[] mornP = { Lang.T("Доброе утро!"), Lang.T("Кофе?"), Lang.T("*потягивается*"), Lang.T("Утро… ещё 5 минуточек…") };
            string text = night && Rng.Next(3) > 0 ? Pick(nightP) : morning && Rng.Next(3) == 0 ? Pick(mornP) : Pick(day);
            SayAuto(text);
            int act = night ? Rng.Next(2) : Rng.Next(4);
            if (act == 0)       // yawn
                PlayFx(3.2f, (u, d) => { float y = Mathf.Sin(Mathf.Clamp01(u / 2.6f) * 3.14159f); d["ParamMouthOpen"] = 0.9f * y; d["ParamEyeOpen"] = -0.9f * y; d["ParamHeadY"] = 0.4f * y; d["ParamHeadZ"] = 0.15f * y; d["ParamEarL"] = d["ParamEarR"] = -0.5f * y; });
            else if (act == 1)  // stretch
                PlayFx(3.5f, (u, d) => { float y = Mathf.Sin(Mathf.Clamp01(u / 3f) * 3.14159f); d["ParamArmLUp"] = d["ParamArmRUp"] = 0.9f * y; d["ParamEyesHappy"] = -1f * y; d["ParamHeadY"] = 0.5f * y; d["ParamBodyY"] = 1f * y; d["ParamMouthOpen"] = 0.3f * y; });
            else if (act == 2)  // look around
                PlayFx(3.5f, (u, d) => { float x = Mathf.Sin(u * 1.8f); d["ParamEyeballLX"] = d["ParamEyeballRX"] = x; d["ParamHeadX"] = 0.6f * x; d["ParamEarL"] = Twitch(u, 1.1f, 0); });
            else                // little sway + tail
                PlayFx(3.5f, (u, d) => { Lean(d, 0.6f * S(u, 0.6f)); d["ParamHeadZ"] = -0.3f * S(u, 0.6f, -0.1f); for (int i = 0; i < 9; i++) d[Catalog.TailSet[i]] = 14f * S(u, 1.2f, -i * 0.08f); d["ParamMouthForm"] = 0.6f; });
        }

        // ---------- pose animator ----------
        readonly List<string> _seq = new List<string>();
        readonly List<Dictionary<string, float>> _seqKeys = new List<Dictionary<string, float>>();
        bool _seqPlay; float _seqT, _seqHold = 0.6f, _seqMove = 1.2f;
        float SeqCycle { get { return _seq.Count * (_seqHold + _seqMove); } }

        static Dictionary<string, float> ReadPose(string path)
        {
            var d = new Dictionary<string, float>();
            foreach (var line in File.ReadAllText(path).Split('\n'))
            {
                var i = line.IndexOf('='); float v;
                if (i > 0 && float.TryParse(line.Substring(i + 1), System.Globalization.NumberStyles.Float, CI, out v)) d[line.Substring(0, i).Trim()] = v;
            }
            return d;
        }
        void SeqStart()
        {
            _seqKeys.Clear();
            foreach (var p in _seq) { try { _seqKeys.Add(ReadPose(p)); } catch (Exception e) { Loader.Log("seq: " + e.Message); _seqKeys.Add(new Dictionary<string, float>()); } }
            if (_seqKeys.Count < 2) { Say(Lang.T("Добавь в анимацию хотя бы 2 позы (кнопка «+ кадр»)")); _seqPlay = false; return; }
            _seqT = 0; _seqPlay = true;
            Say(Lang.T("Анимация из ") + _seqKeys.Count + Lang.T(" поз: цикл ") + SeqCycle.ToString("0.0") + Lang.T(" с"));
        }
        void SeqApply(float dt)
        {
            int n = _seqKeys.Count; if (n < 2) { _seqPlay = false; return; }
            _seqT += dt * _animSpeed;
            float step = _seqHold + _seqMove, u = Mathf.Repeat(_seqT, n * step);
            int i = Mathf.Min(n - 1, (int)(u / step)); float r = u - i * step;
            var a = _seqKeys[i]; var b = _seqKeys[(i + 1) % n];
            float k = r < _seqHold ? 0 : Ease(Mathf.Clamp01((r - _seqHold) / _seqMove));
            foreach (var kv in a)
            {
                float bv; if (!b.TryGetValue(kv.Key, out bv)) bv = kv.Value;
                // switches (hand gestures, clothes on/off) must flip, not slide through in-between shapes
                bool discrete = kv.Key.IndexOf("Gesture", StringComparison.Ordinal) >= 0 || kv.Key.IndexOf("Enable", StringComparison.Ordinal) >= 0;
                _abs[kv.Key] = discrete ? (k < 0.5f ? kv.Value : bv) : Mathf.Lerp(kv.Value, bv, k);
            }
            if (k > 0) foreach (var kv in b) if (!a.ContainsKey(kv.Key)) _abs[kv.Key] = kv.Value;
        }

        void AnimatorPanel(Live2DController c, List<string> files, float x, float y, float iw)
        {
            Lbl(new Rect(x, y, iw, 22), Lang.T("Аниматор: нажимай «+ кадр» у поз по порядку — она будет плавно переходить между ними."));
            y += 24;
            _seq.RemoveAll(p => !files.Contains(p));
            string line = _seq.Count == 0 ? Lang.T("(кадров пока нет)") : "";
            for (int i = 0; i < _seq.Count; i++) line += (i > 0 ? " → " : "") + "№" + (files.IndexOf(_seq[i]) + 1);
            if (_seq.Count > 0) line += "   (" + SeqCycle.ToString("0.0") + Lang.T(" с)");
            Lbl(new Rect(x, y, iw, 22), Lang.T("Кадры: ") + line);
            y += 26;
            float b5 = iw / 5;
            if (Btn(new Rect(x, y, b5 - 4, 28), _seqPlay ? Lang.T("■ Стоп") : Lang.T("▶ Играть"), _seqPlay, Lang.T("Запустить/остановить анимацию по кругу (скорость — на вкладке «Оживить»)"))) { if (_seqPlay) { _seqPlay = false; Say(Lang.T("Анимация остановлена")); } else SeqStart(); }
            if (Btn(new Rect(x + b5, y, b5 - 4, 28), Lang.T("Убрать кадр"), false, Lang.T("Убрать последний кадр"))) { if (_seq.Count > 0) _seq.RemoveAt(_seq.Count - 1); _seqPlay = false; }
            if (Btn(new Rect(x + 2 * b5, y, b5 - 4, 28), Lang.T("Замирает ") + _seqHold.ToString("0.#") + Lang.T(" с"), false, Lang.T("Сколько она стоит в каждой позе: 0 / 0.3 / 0.6 / 1 / 2 с")))
            { float[] o = { 0, 0.3f, 0.6f, 1, 2 }; _seqHold = o[(Array.IndexOf(o, _seqHold) + 1) % o.Length]; }
            if (Btn(new Rect(x + 3 * b5, y, b5 - 4, 28), Lang.T("Переход ") + _seqMove.ToString("0.#") + Lang.T(" с"), false, Lang.T("Сколько длится переход между позами: 0.4 / 0.8 / 1.2 / 2 / 3 с")))
            { float[] o = { 0.4f, 0.8f, 1.2f, 2, 3 }; _seqMove = o[(Array.IndexOf(o, _seqMove) + 1) % o.Length]; }
            if (Btn(new Rect(x + 4 * b5, y, b5 - 4, 28), Lang.T("GIF цикла"), false, Lang.T("Записать ровно один круг анимации в GIF — получится идеальная петля")))
            {
                if (!_seqPlay) SeqStart();
                if (_seqPlay) { _seqT = 0; StartCoroutine(GifCo(SeqCycle / _animSpeed, NewShotPath(Lang.T(" анимация")).Replace(".png", ".gif"), false)); }
            }
        }
    }
}
