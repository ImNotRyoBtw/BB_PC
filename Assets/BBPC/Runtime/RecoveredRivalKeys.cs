using System;
using System.Collections.Generic;
using BBPC.Gameplay;
using UnityEngine;

namespace BBPC.UnityRuntime
{
    // VSPlayRivalKeyClickEffect (OnlineVS 0x2D38ADC, VSPlayRoom 0x2D4C300, TeamVS 0x2B26FDC, Trial 0x2A9D688 / 0x2AA4004; BossFight 0x2C0E3B0 y WorldBoss 0x2A84764 lo llevan en linea):
    // KeysContainer.RivalEffect 0x2843668 = DarkHit de la skin (PlayExtraEffect light=0 hit=1) + VSRivalClickKeyEffect.Play sobre RivalCllickEffect/<Tecla>/KeyEffect (AC_VS_Click_Effect, un disparo de 0,33 s, sin bucle).
    // Se llama una vez por golpe valido de la CPU: la cabeza y cada checkpoint del hold. No toca tambores, tecla, juicio, combo ni sonido del jugador.
    public static class RecoveredRivalKeys
    {
        private static readonly string[] Names = { "Left", "Down", "Up", "Right" }; // mismo orden que GameDetailKeyType
        public static Action<int> Attach(RecoveredPlayRoom pr, Transform mainCanvas)
        {
            // El nodo KeyEffect (393x394) y su controlador son los mismos en los HUD de VS, Trial, 3v3, BossFight y WorldBoss: los datos salen del pack de VS.
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredVsHud.Pack }); var anim = pack != null ? RecoveredUiAnim.Load(RecoveredUiPacks.FindDirectory(RecoveredVsHud.Pack)) : null;
            UcAnimator ctl = null; if (anim != null && anim.animators != null) foreach (var a in anim.animators) if (a.name == "KeyEffect") { ctl = a; break; }
            var root = mainCanvas != null ? mainCanvas.Find("Keys/KeysContainer/RivalCllickEffect") : null; var fx = new RecoveredUiClipPlayer[4]; int n = 0;
            if (root != null && ctl != null)
            {
                root.gameObject.SetActive(true);
                for (int k = 0; k < 4; k++) { var t = root.Find(Names[k] + "/KeyEffect"); if (t == null) continue; fx[k] = RecoveredUiClipPlayer.Attach(t.gameObject, anim, ctl, pack); n++; }
            }
            Debug.Log("[BBPC.RivalKeys] efectos de tecla del rival=" + n);
            return key => { if (key < 0 || key > 3) return; if (pr != null && pr.Effects != null) pr.Effects.RivalHit(key); if (fx[key] != null) fx[key].PlayState("LeftKey"); };
        }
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
