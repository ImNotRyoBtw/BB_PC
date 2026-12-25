using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Iconos de jugadores y jefe sobre la barra de BossFight (BossFightLifeBar: BFHeadIcon1..3) y WorldBoss (WorldBossLifeBar: BFHeadIcon0..8, HeadIconComponent).
    // RefreshData (0x2B05D34 / 0x2A8B654) enciende el del puesto de cada jugador; SetRightHeadIcon (0x2B06074 / 0x2A8BA24) cambia la textura con el rol y sin icono deja la que hay;
    // UpdateLife (0x2B06E74 / 0x2A845DC) hace latir el icono con cada golpe valido: jugador "Play_Reverse", jefe "Play" (AC_VS_HeadIcon, el mismo controlador del 1v1);
    // SwitchIndex (0x2B06B50 / 0x2A8BCD0) lleva al jugador que va k-esimo al hueco k y dibuja al primero por encima (SetSiblingIndex 4 - k / 9 - k).
    public sealed class RecoveredRaidHeads
    {
        private readonly RectTransform[] heads; private readonly RecoveredUiClipPlayer[] pulse; private readonly RectTransform boss; private readonly RecoveredUiClipPlayer bossPulse; private readonly RecoveredCoverCache covers; private readonly int top;

        public RecoveredRaidHeads(RecoveredFrontend fe, Transform handle, int first, WbPlayer[] room, int self, SongMetadata stage, int count, int topSibling)
        {
            covers = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>(); covers.AllowRemote = Application.isPlaying; top = topSibling; heads = new RectTransform[count]; pulse = new RecoveredUiClipPlayer[count]; if (handle == null) return;
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredVsHud.Pack }); var anim = pack != null ? RecoveredUiAnim.Load(RecoveredUiPacks.FindDirectory(RecoveredVsHud.Pack)) : null; UcAnimator ctl = null, bossCtl = null;
            if (anim != null && anim.animators != null) foreach (var a in anim.animators) { if (ctl == null && a.name == "BFHeadIcon") ctl = a; if (bossCtl == null && a.name == "BossHeadIcon") bossCtl = a; }
            boss = handle.Find("BossHeadIcon") as RectTransform; if (boss != null) { bool ok = Bind(boss, stage != null && stage.progress_icon != null ? stage.progress_icon.light : null); boss.gameObject.SetActive(ok); if (ok && bossCtl != null) bossPulse = RecoveredUiClipPlayer.Attach(boss.gameObject, anim, bossCtl, pack); } // InstantiateGameEnv: SetLeftHeadIcon(ProgressIcon)
            for (int i = 0; i < count; i++)
            {
                var h = handle.Find("BFHeadIcon" + (first + i)) as RectTransform; if (h == null) continue; bool has = i < room.Length && room[i] != null && room[i].player != null && room[i].player.user != null; heads[i] = h;
                if (has) { var u = room[i].player.user; var role = u.battle_bfs != null && u.battle_bfs.Length > 0 && u.battle_bfs[0] != null ? u.battle_bfs[0] : u.bf; has = Bind(h, role != null ? role.head_icon : null); }
                h.gameObject.SetActive(has); var you = h.Find("isYou"); if (you != null) you.gameObject.SetActive(i == self); // HeadIconComponent.SetIsYouEnable
                if (has && ctl != null) pulse[i] = RecoveredUiClipPlayer.Attach(h.gameObject, anim, ctl, pack);
            }
        }

        private bool Bind(Transform t, SongImage img)
        {
            RawImage raw; if (img == null || !t.TryGetComponent<RawImage>(out raw)) return false;
            var b = t.GetComponent<RecoveredCoverBinding>() ?? t.gameObject.AddComponent<RecoveredCoverBinding>(); b.Bind(covers, img, raw, null, true); return true;
        }

        public void SetRole(int player, RecoveredServerRole role) { if (player >= 0 && player < heads.Length && heads[player] != null && role != null && role.head_icon != null) Bind(heads[player], role.head_icon); }
        public void Beat(int player) { if (player >= 0 && player < pulse.Length && pulse[player] != null) pulse[player].PlayState("Play_Reverse"); }
        public void BeatBoss() { if (bossPulse != null) bossPulse.PlayState("Play"); }

        // order[k] = jugador en el puesto k; x[k] = hueco de ese puesto.
        public void Place(IList<int> order, IList<float> x)
        {
            for (int k = 0; k < order.Count && k < x.Count; k++)
            {
                int p = order[k]; if (p >= heads.Length || heads[p] == null) continue; var r = heads[p]; r.anchoredPosition = new Vector2(x[k], 0f); int at = Math.Min(top - k, r.parent.childCount - 1); if (at >= 0 && r.GetSiblingIndex() != at) r.SetSiblingIndex(at);
            }
        }
    }
}
