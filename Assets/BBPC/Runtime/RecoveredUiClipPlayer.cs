using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // anim.json written by UiPackWorker next to pack.json: AnimationClip curves (Streamed = Hermite keys, Dense = per-frame samples -> linear,
    // Constant = one key), layer-0 state machine of each Animator and the s28_vsbg-style SpriteRenderer prefabs (vsPanelBgOverride).
    [Serializable] public sealed class UcTrack { public string path, prop; public int type; public bool linear; public float[] t, v, i, o; public int[] step; }
    [Serializable] public sealed class UcSpriteTrack { public string path; public int type; public float[] t; public string[] s; }
    [Serializable] public sealed class UcClip { public string name, owner; public float rate, start, duration; public bool loop; public UcTrack[] tracks; public UcSpriteTrack[] sprites; public int events; }
    [Serializable] public sealed class UcTransition { public int dest, conditions; public float exitTime, duration; public bool hasExitTime; }
    [Serializable] public sealed class UcState { public string name, clip; public float speed; public UcTransition[] transitions; }
    [Serializable] public sealed class UcAnimator { public string owner, name, controller; public int defaultState; public UcState[] states; }
    [Serializable] public sealed class UcRenderer { public string sprite; public float[] color, size; public bool flipX, flipY, enabled; public int sortingOrder, drawMode; public UcMaterial material; }
    [Serializable] public sealed class UcMaterial { public string shader, name; public string[] floatNames; public float[] floatValues; } // material propio (no Sprites-Default) de un SpriteRenderer de fondo
    [Serializable] public sealed class UcNode { public string name, animator; public bool active; public float[] position, rotation, scale; public UcRenderer renderer; public UcNode[] children; }
    [Serializable] public sealed class UcBg { public string name; public UcNode root; }
    [Serializable] public sealed class UcData { public UcClip[] clips; public UcAnimator[] animators; public UcBg[] bgs; }

    public static class RecoveredUiAnim
    {
        public static UcData Load(string packDir)
        {
            string file = packDir == null ? null : Path.Combine(packDir, "anim.json");
            if (file == null || !File.Exists(file)) return null;
            try { return JsonUtility.FromJson<UcData>(File.ReadAllText(file)); }
            catch (Exception e) { Debug.LogWarning("[BBPC.Hotfix] anim.json ilegible: " + e.Message); return null; }
        }
    }

    // Minimal Animator replacement: plays the default state of the controller (clip, speed, loop wrap) and follows unconditional exit-time transitions.
    // Animator (UpdateMode Normal) restarts the default state each time the GameObject is enabled (KeepAnimatorStateOnDisable = false).
    public sealed class RecoveredUiClipPlayer : MonoBehaviour
    {
        private sealed class Bound { public UcTrack tr; public Transform t; public Graphic g; public SpriteRenderer sr; public RectTransform rt; public CanvasGroup cg; public string stem; public int comp; }
        private sealed class SBound { public UcSpriteTrack tr; public Image img; public SpriteRenderer sr; }
        private RecoveredUiData data; private UcAnimator ctl; private readonly Dictionary<string, UcClip> clips = new Dictionary<string, UcClip>();
        private readonly Dictionary<UcClip, List<Bound>> bounds = new Dictionary<UcClip, List<Bound>>();
        private readonly Dictionary<UcClip, List<SBound>> sbounds = new Dictionary<UcClip, List<SBound>>();
        private readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
        private int state; private float time; private bool ready;
        public bool restartWhenDone; // BoyAnimator.PlayIdleIfNeed: al terminar un estado no loop vuelve a disparar el trigger idle
        public bool HasState(string stateName) { if (ctl == null || ctl.states == null) return false; foreach (var st in ctl.states) if (st.name == stateName) return true; return false; }

        public static RecoveredUiClipPlayer Attach(GameObject host, UcData anim, UcAnimator controller, RecoveredUiData ui)
        {
            var p = host.AddComponent<RecoveredUiClipPlayer>(); p.data = ui; p.ctl = controller;
            foreach (var c in anim.clips) if (c.owner == controller.owner) p.clips[c.name] = c;
            p.ready = controller.states != null && controller.states.Length > 0; p.state = controller.defaultState;
            if (p.ready && host.activeInHierarchy) p.Apply();
            return p;
        }

        public string startState; // estado tras OnEnable (trigger idle de BoyAnimator) en vez del estado por defecto vacio
        private void OnEnable() { if (!ready) return; state = ctl.defaultState; if (!string.IsNullOrEmpty(startState)) for (int i = 0; i < ctl.states.Length; i++) if (ctl.states[i].name == startState) { state = i; break; } time = 0; Apply(); }
        // Equivale al trigger del Animator original (p.ej. RewardAnimationDialog.ControlAni -> "get"): salta al estado por nombre.
        public void PlayState(string stateName) { if (!ready) return; for (int i = 0; i < ctl.states.Length; i++) if (ctl.states[i].name == stateName) { state = i; time = 0; Apply(); return; } }
        private void Update() { if (ready) { Step(Time.deltaTime); Apply(); } }

        private UcClip Clip() { UcClip c; return state >= 0 && state < ctl.states.Length && clips.TryGetValue(ctl.states[state].clip ?? "", out c) ? c : null; }

        private void Step(float dt)
        {
            var c = Clip(); if (c == null) return;
            float len = c.duration - c.start; if (len <= 1e-4f) return;
            time += dt * ctl.states[state].speed;
            for (int guard = 0; guard < 8; guard++)
            {
                var st = ctl.states[state]; bool moved = false;
                foreach (var tr in st.transitions)
                    if (tr.conditions == 0 && tr.hasExitTime && tr.dest >= 0 && tr.dest < ctl.states.Length && time >= tr.exitTime * len) { time -= tr.exitTime * len; state = tr.dest; moved = true; break; }
                if (!moved) break;
                c = Clip(); if (c == null) return; len = c.duration - c.start; if (len <= 1e-4f) return;
            }
            if (time >= len) time = (c.loop || restartWhenDone) ? time % len : len;
        }

        private void Apply()
        {
            var c = Clip(); if (c == null) return; float x = c.start + time;
            List<Bound> list; if (!bounds.TryGetValue(c, out list)) { list = BindTracks(c); bounds[c] = list; }
            foreach (var b in list) Write(b, Eval(b.tr, x));
            List<SBound> sl; if (!sbounds.TryGetValue(c, out sl)) { sl = BindSprites(c); sbounds[c] = sl; }
            foreach (var s in sl)
            {
                int k = 0; for (int i = 0; i < s.tr.t.Length; i++) if (s.tr.t[i] <= x) k = i; else break;
                var sprite = SpriteOf(s.tr.s[k]);
                if (s.img != null) s.img.sprite = sprite; else if (s.sr != null) s.sr.sprite = sprite;
            }
        }

        private Sprite SpriteOf(string id)
        {
            if (string.IsNullOrEmpty(id)) return null; Sprite sp;
            if (!sprites.TryGetValue(id, out sp)) { try { sp = RecoveredUiBuilder.Asset<Sprite>(data, id); } catch (Exception e) { Debug.LogWarning("[BBPC.Hotfix] sprite de animacion: " + e.Message); } sprites[id] = sp; }
            return sp;
        }

        private Transform Target(string path) { return string.IsNullOrEmpty(path) ? transform : transform.Find(path); }

        private List<Bound> BindTracks(UcClip c)
        {
            var r = new List<Bound>();
            foreach (var tr in c.tracks)
            {
                var t = Target(tr.path); if (t == null || tr.t == null || tr.t.Length == 0) continue;
                int dot = tr.prop.LastIndexOf('.'); string stem = dot < 0 ? tr.prop : tr.prop.Substring(0, dot); string axis = dot < 0 ? "" : tr.prop.Substring(dot + 1);
                r.Add(new Bound { tr = tr, t = t, g = t.GetComponent<Graphic>(), sr = t.GetComponent<SpriteRenderer>(), rt = t as RectTransform, cg = t.GetComponent<CanvasGroup>(), stem = stem, comp = "xyzw".IndexOf(axis == "r" ? 'x' : axis == "g" ? 'y' : axis == "b" ? 'z' : axis == "a" ? 'w' : axis.Length == 1 ? axis[0] : 'x') });
            }
            return r;
        }

        private List<SBound> BindSprites(UcClip c)
        {
            var r = new List<SBound>();
            foreach (var tr in c.sprites)
            {
                var t = Target(tr.path); if (t == null || tr.t == null || tr.t.Length == 0) continue;
                r.Add(new SBound { tr = tr, img = t.GetComponent<Image>(), sr = t.GetComponent<SpriteRenderer>() });
            }
            return r;
        }

        // Unity cubic Hermite between keys; infinite tangents (stepped) hold the left value; dense clips are sampled linearly.
        private static float Eval(UcTrack tr, float x)
        {
            int n = tr.t.Length; if (x < tr.t[0]) return tr.v[0];
            int k = 0; for (int i = 0; i < n; i++) if (tr.t[i] <= x) k = i; else break;
            if (k >= n - 1) return tr.v[n - 1];
            float dt = tr.t[k + 1] - tr.t[k]; if (dt <= 1e-6f) return tr.v[k + 1];
            float u = (x - tr.t[k]) / dt;
            if (tr.linear) return Mathf.Lerp(tr.v[k], tr.v[k + 1], u);
            if (tr.step[k] != 0 || tr.step[k + 1] != 0) return tr.v[k];
            float u2 = u * u, u3 = u2 * u;
            return (2 * u3 - 3 * u2 + 1) * tr.v[k] + (u3 - 2 * u2 + u) * dt * tr.o[k] + (-2 * u3 + 3 * u2) * tr.v[k + 1] + (u3 - u2) * dt * tr.i[k + 1];
        }

        private static void Write(Bound b, float f)
        {
            int i = b.comp;
            switch (b.stem)
            {
                case "m_LocalPosition": { var v = b.t.localPosition; v[i] = f; b.t.localPosition = v; break; }
                case "m_LocalScale": { var v = b.t.localScale; v[i] = f; b.t.localScale = v; break; }
                case "localEulerAnglesRaw": { var v = b.t.localEulerAngles; v[i] = f; b.t.localEulerAngles = v; break; }
                case "m_LocalRotation": { var q = b.t.localRotation; q[i] = f; b.t.localRotation = q; break; }
                case "m_AnchoredPosition": if (b.rt != null) { var v = b.rt.anchoredPosition; v[i] = f; b.rt.anchoredPosition = v; } break;
                case "m_SizeDelta": if (b.rt != null) { var v = b.rt.sizeDelta; v[i] = f; b.rt.sizeDelta = v; } break;
                case "m_Pivot": if (b.rt != null) { var v = b.rt.pivot; v[i] = f; b.rt.pivot = v; } break;
                case "m_Color": if (b.g != null) { var c = b.g.color; c[i] = f; b.g.color = c; } else if (b.sr != null) { var c = b.sr.color; c[i] = f; b.sr.color = c; } break;
                case "m_EffectColor": { var sh = b.t.GetComponent<RecoveredUiShadow>(); if (sh != null && sh.effectColor[i] != f) { sh.effectColor[i] = f; if (b.g != null) b.g.SetVerticesDirty(); } break; } // Coffee.UIEffects.UIShadow
                case "m_Alpha": if (b.cg != null) b.cg.alpha = f; break;
                case "m_FillAmount": { var im = b.g as Image; if (im != null) im.fillAmount = f; break; }
                case "m_IsActive": b.t.gameObject.SetActive(f > .5f); break;
                case "m_Enabled": if (b.sr != null) b.sr.enabled = f > .5f; else if (b.g != null) b.g.enabled = f > .5f; break;
                case "m_FlipX": if (b.sr != null) b.sr.flipX = f > .5f; break;
                case "m_FlipY": if (b.sr != null) b.sr.flipY = f > .5f; break;
            }
        }
    }

    // vsPanelBgOverride (VSPanelBgPresident.BgInfo.prefab): SpriteRenderer prefab shown behind the Versus page while its BackGround object is enabled
    // (OnEnable/OnDisable toggle bgInstance). The authored prefab is built for an orthographic camera of size 5; the port UI camera is size 896.
    public sealed class RecoveredVsBackground : MonoBehaviour
    {
        public GameObject Instance;
        private void OnEnable() { if (Instance != null) Instance.SetActive(true); }
        private void OnDisable() { if (Instance != null) Instance.SetActive(false); }
        private void OnDestroy() { if (Instance != null) Destroy(Instance); }

        public static void Attach(GameObject backGround, UcData anim, RecoveredUiData ui, Camera camera)
        {
            if (anim == null || anim.bgs == null || anim.bgs.Length == 0 || camera == null) return;
            var node = anim.bgs[0].root; var canvas = backGround.GetComponentInParent<Canvas>();
            int layer = canvas != null ? canvas.rootCanvas.sortingLayerID : 0, order = (canvas != null ? (canvas.overrideSorting ? canvas.sortingOrder : canvas.rootCanvas.sortingOrder) : 0) - 20;
            var root = new GameObject("VsBackground " + anim.bgs[0].name); var ct = camera.transform;
            root.transform.position = ct.position + ct.forward * 100f; root.transform.localScale = Vector3.one * (camera.orthographicSize / 5f);
            Build(node, root.transform, anim, ui, layer, order, true);
            var image = backGround.GetComponent<Image>(); if (image != null) { image.sprite = null; image.color = new Color(0, 0, 0, 0); }
            var presenter = backGround.GetComponent<RecoveredVsBackground>() ?? backGround.AddComponent<RecoveredVsBackground>();
            if (presenter.Instance != null) Destroy(presenter.Instance); // el fondo de evento sustituye al de season
            presenter.Instance = root; root.SetActive(backGround.activeInHierarchy);
        }

        private static GameObject Build(UcNode n, Transform parent, UcData anim, RecoveredUiData ui, int layer, int order, bool isRoot)
        {
            var go = isRoot ? parent.gameObject : new GameObject(n.name);
            if (!isRoot) go.transform.SetParent(parent, false);
            // The prefab root keeps the placement chosen by Attach (world position in front of the UI camera, scale 896/5).
            if (!isRoot)
            {
                go.transform.localPosition = new Vector3(n.position[0], n.position[1], n.position[2]);
                go.transform.localRotation = new Quaternion(n.rotation[0], n.rotation[1], n.rotation[2], n.rotation[3]);
                go.transform.localScale = new Vector3(n.scale[0], n.scale[1], n.scale[2]);
            }
            var r = n.renderer;
            if (r != null && !string.IsNullOrEmpty(r.sprite) && r.color != null && r.color.Length == 4)
            {
                var sr = go.AddComponent<SpriteRenderer>(); sr.sprite = RecoveredUiBuilder.Asset<Sprite>(ui, r.sprite); sr.color = new Color(r.color[0], r.color[1], r.color[2], r.color[3]);
                sr.flipX = r.flipX; sr.flipY = r.flipY; sr.enabled = r.enabled; sr.sortingLayerID = layer; sr.sortingOrder = order + r.sortingOrder;
                if (r.material != null && !string.IsNullOrEmpty(r.material.shader) && r.material.floatNames != null)
                {   // p.ej. "Snow" (Custom/SnowOnTexture): con el material por defecto seria un cuadrado blanco opaco sobre todo el fondo.
                    var fl = new System.Collections.Generic.Dictionary<string, float>(); for (int i = 0; i < r.material.floatNames.Length && i < r.material.floatValues.Length; i++) fl[r.material.floatNames[i]] = r.material.floatValues[i];
                    RecoveredStageMaterial.Apply(sr, new RecoveredRoleMaterial { shader = r.material.shader, name = r.material.name, floats = fl });
                }
            }
            if (n.children != null) foreach (var c in n.children) Build(c, go.transform, anim, ui, layer, order, false);
            if (!string.IsNullOrEmpty(n.animator)) foreach (var a in anim.animators) if (a.owner == n.animator) RecoveredUiClipPlayer.Attach(go, anim, a, ui);
            go.SetActive(isRoot || n.active);
            return go;
        }
    }
}
