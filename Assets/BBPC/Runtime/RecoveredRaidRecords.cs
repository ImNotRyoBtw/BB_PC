using System;
using System.Collections.Generic;
using BBPC.Gameplay;
using UnityEngine;

namespace BBPC.UnityRuntime
{
    // Un golpe de un jugador grabado (hit_type 1): tiempo, resultado y nota de la carta.
    public sealed class RecoveredRaidHit { public int t, ts, key; public HitQuality q; public bool check, hold, switchBf; }

    // BossFight / WorldBoss: GET battle/process/resource/v2 -> golpes. CombineRecordToBeatMap 0x29F5808 + DealRecord 0x2A47508: la cabeza a su ts_hit_offset y hit_check_count checkpoints del hold, que valen Perfect.
    // Contrastado con los 1131 reales: BossFight da 6122 y 5567 y los ocho jugadores de WorldBoss dan su P/G/g/M exactos (sin los checkpoints el marcador se quedaba un 25 % corto).
    // miss_events {ts, key} trae la nota fallada: el Miss llega a ts+150 (VSCellStateController).
    public static class RecoveredRaidRecords
    {
        public static List<RecoveredRaidHit> Build(RecoveredStageSession session, WbProc p)
        {
            var notes = new Dictionary<long, RecoveredStageNote>(); foreach (var n in session.Notes) if (n.Human) notes[Id(n.Action.ts, n.Action.key)] = n;
            var o = new List<RecoveredRaidHit>();
            if (p.actions != null) foreach (var a in p.actions)
            {
                RecoveredStageNote n; notes.TryGetValue(Id(a.ts, a.key), out n); bool hold = n != null && n.Hold, sw = n != null && n.Action.action_flag == 1;
                int q = RecoveredLegacyRules.RecordedHitResult(a.hit_result == 0 ? -1 : a.hit_result, a.ts, a.ts_hit_offset, a.ts_hit_end); if (q < 2 || q > 5) continue;
                o.Add(new RecoveredRaidHit { t = q == 2 ? a.ts + 150 : a.ts_hit_offset, ts = a.ts, key = a.key, q = (HitQuality)q, hold = hold, switchBf = sw }); if (q == 2) continue;
                for (int k = 0; k < a.hit_check_count; k++) o.Add(new RecoveredRaidHit { t = hold && k < n.CheckpointTimes.Length ? Math.Max(n.CheckpointTimes[k] - 60, a.ts_hit_offset) : a.ts_hit_offset, ts = a.ts, key = a.key, q = HitQuality.Perfect, hold = true, check = true });
            }
            if (p.miss_events != null) foreach (var m in p.miss_events) o.Add(new RecoveredRaidHit { t = m.ts + 150, ts = m.ts, key = m.key, q = HitQuality.Miss });
            o.Sort((x, y) => x.t.CompareTo(y.t)); return o;
        }
        private static long Id(int ts, int key) { return ((long)ts << 8) | (uint)(key & 255); }
    }

    // Canto de los roles que no lleva RecoveredRolePresentation (3v3, BossFight y WorldBoss). TeamVSAnimationPresenter.VSRefreshWith 0x2B113A0, BossFightRoleAnimationPresenter.VSRefreshWith 0x2C0B9E4,
    // WorldBossAnimationPresenter: cada golpe propio o grabado lanza <direccion>_success/_fail en el rol de ese jugador; en los holds, uno de cada dos avisos (count & 1). Un rol en espejo lleva izquierda/derecha cambiadas (SetHorizontalKeyRevers).
    public sealed class RecoveredRoleSing
    {
        private static readonly string[] Direction = { "left", "down", "up", "right" };
        private long note = -1; private int count;
        // Toque propio, haya nota o no: ReceivedTouchesStatusChangedHandler (BossFight 0x2C08E48, WorldBoss 0x2A84A90, 3v3) llama a PlayRoleAnim(propio, carril, true) en cada pulsacion.
        public void Tap(GameObject actor, bool mirror, int key) { long n = note; int c = count; Hit(actor, mirror, 0, key, false, false); note = n; count = c; }
        public void Hit(GameObject actor, bool mirror, int ts, int key, bool miss, bool hold)
        {
            if (hold) { long id = ((long)ts << 8) | (uint)(key & 255); if (id != note) { note = id; count = 0; } if ((count++ & 1) != 0) return; } else note = -1;
            if (actor == null || key < 0 || key > 3) return; if (mirror && (key == 0 || key == 3)) key = 3 - key;
            string state = Direction[key] + (miss ? "_fail" : "_success"); var player = actor.GetComponent<RecoveredRolePlayer>();
            if (player != null) { if (player.Play(state)) { var idle = actor.GetComponent<RecoveredIdleReplay>(); if (idle != null) idle.Restart(); } return; }
            var animator = actor.GetComponentInChildren<Animator>(); int hash = Animator.StringToHash("Base Layer." + state); if (animator != null && animator.HasState(0, hash)) animator.Play(hash, 0, 0f);
        }
    }
}
