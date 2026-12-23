using System;
using System.Collections.Generic;
using BBPC.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // VSPlayRivalKeyClickEffect (OnlineVS 0x2D38ADC, VSPlayRoom 0x2D4C300, TeamVS 0x2B26FDC, Trial 0x2A9D688 / 0x2AA4004; BossFight 0x2C0E3B0 y WorldBoss 0x2A84764 lo llevan en linea):
    // KeysContainer.RivalEffect 0x2843668 = DarkHit de la skin (PlayExtraEffect light=0 hit=1) + VSRivalClickKeyEffect.Play sobre RivalCllickEffect/<Tecla>/KeyEffect (AC_VS_Click_Effect, un disparo de 0,33 s, sin bucle).
    // Se llama una vez por golpe valido de la CPU: la cabeza y cada checkpoint del hold. No toca tambores, tecla, juicio, combo ni sonido del jugador.
    public static class RecoveredRivalKeys
    {
        private static readonly string[] Names = { "Left", "Down", "Up", "Right" }; // mismo orden que GameDetailKeyType
        // flippable: los presenters que llaman a VSTouchEffectController.SetPlayerPlayType (1v1, 3v3); BossFight y WorldBoss no lo hacen.
        public static Action<int, bool> Attach(RecoveredPlayRoom pr, Transform mainCanvas, bool flippable = true)
        {
            // El nodo KeyEffect (393x394) y su controlador son los mismos en los HUD de VS, Trial, 3v3, BossFight y WorldBoss: los datos salen del pack de VS.
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredVsHud.Pack }); var anim = pack != null ? RecoveredUiAnim.Load(RecoveredUiPacks.FindDirectory(RecoveredVsHud.Pack)) : null;
            UcAnimator ctl = null; if (anim != null && anim.animators != null) foreach (var a in anim.animators) if (a.name == "KeyEffect") { ctl = a; break; }
            var root = mainCanvas != null ? mainCanvas.Find("Keys/KeysContainer/RivalCllickEffect") : null; var fx = new RecoveredUiClipPlayer[4]; int n = 0;
            if (root != null && ctl != null)
            {
                // KeysContainer lleva un AspectRatioFitter (WidthControlsHeight, 0,646875 en level11/19/22/35/36) que el pack no trae: sin el mide 0 de alto y el efecto cae por debajo de la pantalla.
                var kc = root.parent.gameObject; var fit = kc.GetComponent<AspectRatioFitter>(); if (fit == null) fit = kc.AddComponent<AspectRatioFitter>(); fit.aspectMode = AspectRatioFitter.AspectMode.WidthControlsHeight; fit.aspectRatio = .646875f;
                root.gameObject.SetActive(true);
                for (int k = 0; k < 4; k++) { var t = root.Find(Names[k] + "/KeyEffect"); if (t == null) continue; fx[k] = RecoveredUiClipPlayer.Attach(t.gameObject, anim, ctl, pack); n++; }
            }
            Debug.Log("[BBPC.RivalKeys] efectos de tecla del rival=" + n);
            var touch = RecoveredTouchEffect.Create(pr, mainCanvas, flippable);
            return (key, empty) => { if (key < 0 || key > 3) return; if (touch != null && !empty) touch.Rival(); /* toque vacio (0x2D38ADC, isEmptyTouch): aro si, borde rojo no */ if (pr != null && pr.Effects != null) pr.Effects.RivalHit(key); if (fx[key] != null) fx[key].PlayState("LeftKey"); };
        }
    }

    // VSTouchEffectController (nodo MainCanvas/VSTouchEffect): destello en los bordes de la pantalla, verde por cada golpe valido propio (PlayPlayerTouchEffect 0x276236C) y rojo por cada uno del rival (PlayRivalTouchEffect 0x27623DC).
    // HorizontalLayoutGroup con 200 de separacion: RivalEffect a la izquierda y PlayerEffect a la derecha; SetPlayerPlayType(2) 0x276231C lo refleja. Va detras de las notas y del HUD (primer hijo de MainCanvas), encima de los roles.
    public sealed class RecoveredTouchEffect : MonoBehaviour
    {
        // Image sin sprite + Coffee.UIEffects.UIGradient horizontal (rotacion -90): cada vertice = LerpUnclamped(color2, color1, y + offset1), con y = 1 a la izquierda y 0 a la derecha.
        // Anim_VS_Touch_Effect[_Reverse] anima m_Offset1 (crc 2426684028): 0,7 + 10 t^2 - 22,2222 t^3 hasta 1 en 0,3 s; la inversa, con signo contrario.
        private sealed class Half : MaskableGraphic
        {
            public Color c1, c2; public float sign; private float t = 1f;
            public void Play() { t = 0; SetVerticesDirty(); }
            private void Update() { if (t >= .3f) return; t += Time.deltaTime; SetVerticesDirty(); }
            protected override void OnPopulateMesh(VertexHelper vh)
            {
                vh.Clear(); if (t >= .3f) return; float o = sign * (.7f + 10f * t * t - 22.222221f * t * t * t); var r = rectTransform.rect;
                Color32 l = Color.LerpUnclamped(c2, c1, 1f + o), d = Color.LerpUnclamped(c2, c1, o);
                vh.AddVert(new Vector3(r.xMin, r.yMin), l, Vector2.zero); vh.AddVert(new Vector3(r.xMin, r.yMax), l, Vector2.up); vh.AddVert(new Vector3(r.xMax, r.yMax), d, Vector2.one); vh.AddVert(new Vector3(r.xMax, r.yMin), d, Vector2.right);
                vh.AddTriangle(0, 1, 2); vh.AddTriangle(2, 3, 0);
            }
        }
        private Half player, rival; private GameObject root;
        public void Rival() { if (rival != null) rival.Play(); }
        public static RecoveredTouchEffect Create(RecoveredPlayRoom pr, Transform mainCanvas, bool flippable)
        {
            var canvas = pr != null && pr.View != null && pr.View.Find("Canvas") != null ? pr.View.Find("Canvas").transform : null; var s = pr != null ? pr.Session : null; if (canvas == null || mainCanvas == null || s == null) return null;
            var e = mainCanvas.gameObject.AddComponent<RecoveredTouchEffect>(); e.root = new GameObject("VSTouchEffect", typeof(RectTransform)); e.root.layer = canvas.gameObject.layer;
            var r = (RectTransform)e.root.transform; r.SetParent(canvas, false); r.SetSiblingIndex(1); r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; // 0 = escena compuesta con los roles
            e.rival = e.Make("RivalEffect", 0f, new Color(.9843138f, 0, 0, .9019608f), new Color(1, 0, 0, 0), -1f); e.player = e.Make("PlayerEffect", .5f, new Color(.1764706f, 1, .2666667f, 0), new Color(.1764706f, 1, .2666667f, 1), 1f);
            bool boss = false; foreach (var n in s.Notes) if (n.Human) { if (n.Action.hit_type == 1) { boss = true; break; } if (n.Action.hit_type == 2) break; }
            if (flippable && boss) r.localScale = new Vector3(-1, 1, 1);
            var prev = s.Judged; s.Judged = (n, q) => { if (prev != null) prev(n, q); if (n.Human && q >= HitQuality.Good && q <= HitQuality.Perfect && e != null && e.player != null) e.player.Play(); };
            return e;
        }
        private Half Make(string name, float x, Color c1, Color c2, float sign)
        {
            var go = new GameObject(name, typeof(RectTransform)); go.layer = root.layer; var r = (RectTransform)go.transform; r.SetParent(root.transform, false);
            r.anchorMin = new Vector2(x, 0); r.anchorMax = new Vector2(x + .5f, 1); r.offsetMin = new Vector2(x > 0 ? 100 : 0, 0); r.offsetMax = new Vector2(x > 0 ? 0 : -100, 0);
            var h = go.AddComponent<Half>(); h.raycastTarget = false; h.c1 = c1; h.c2 = c2; h.sign = sign; return h;
        }
        private void OnDestroy() { if (root != null) Destroy(root); }
    }

    // Celdas CPU con registro (process/resource/v2): VSCellStateController.DealSingleCellModelHit 0x2A20FE0 / DealHoldCellModelHit 0x2A213C4 con vsTsHitOffset / vsTsHitEnd / vsHitResult / vsCheckHitCount.
    public sealed class RecoveredRivalRecord
    {
        private sealed class Hit { public int offset, end, result, checks; }
        private readonly Dictionary<long, Hit> map = new Dictionary<long, Hit>();
        private static long Id(int ts, int key) { return ((long)ts << 3) | (uint)(key & 7); }
        public int Count { get { return map.Count; } }
        public const int All = -1, ByEnd = -2; // ByEnd = vsCheckHitCount -1: pasa los checkpoints anteriores a vsTsHitEnd + 60
        // checks: checkpoints que pasa el rival; end: instante en que suelta si no llega al final.
        public void Add(int ts, int key, int offset, int end, int result, int checks) { map[Id(ts, key)] = new Hit { offset = offset, end = end, result = result, checks = checks }; }
        public int Checks(RecoveredStageNote n) 
        {
            Hit h; if (!map.TryGetValue(Id(n.Action.ts, n.Action.key), out h)) return 0; int len = n.CheckpointTimes.Length; if (h.checks == All) return len; if (h.checks >= 0) return Math.Min(h.checks, len);
            int c = 0; while (c < len && n.CheckpointTimes[c] - 60 < h.end + 60) c++; return c;
        }
        public HitQuality Judge(RecoveredStageNote n, float t)
        {
            Hit h; if (!map.TryGetValue(Id(n.Action.ts, n.Action.key), out h) || h.result < 3 || h.result > 5) return t > n.Action.ts + 150 ? HitQuality.Miss : HitQuality.None;
            if (t < h.offset) return HitQuality.None;
            if (!n.Hold) return (HitQuality)h.result;
            int c = Checks(n); return n.Head != HitQuality.None && c < n.CheckpointTimes.Length && n.CpuChecks >= c && t >= h.end + (h.checks == ByEnd ? 60 : 0) ? HitQuality.Miss : HitQuality.Perfect;
        }
        public void Attach(RecoveredStageSession s) { s.CpuJudge = Judge; s.CpuChecks = Checks; }
    }
}
