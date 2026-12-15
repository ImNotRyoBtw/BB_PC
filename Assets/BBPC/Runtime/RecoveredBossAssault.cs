using System;
using System.Collections;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // BossAssaultDialog (Ghidra Prefabs/MainRoom/BossAssault/BossAssaultDialog.c; bundle bossassaultdialog_assets_all_632a485d..., pack b5b1c3b9 = md5 del bundle Android local).
    // Refresh: BossDisplayCell.RefreshData(bosses) + ResetText = I18N("reset_in") + " <color=#FC7828>" + restante(RoundTaskResetTs) + "</color>" + NameBox.RefreshNameTextOnly + barras (winTasks/roundTasks, solo si hay tareas).
    // Start: Tracker battle_mode/boss_assault_page/enter; InfoButton = SeasonDisplayDetailDialog(description) solo si description no vacia; StartButton = StartGame (Tracker click_invade -> SendStartMatchAssault, DRY-RUN aqui).
    // JSON (dump.cs BossAssaultTaskModel): boss_fight.boss_assault {round_task_reset_ts, win_tasks[], round_tasks[], description}. NO hay respuesta real grabada con boss_assault; solo boss_fight_entry.assault {cycle_id, round_task_reset_ts}.
    public sealed class RecoveredBossAssault : MonoBehaviour
    {
        public const string Md5 = "b5b1c3b97dcf93c0366edf9e98099735";
        public static RecoveredBossAssault Current { get; private set; }
        private RecoveredUiTree tree; private bool closed;
        [Serializable] public sealed class TaskStub { public string tid; }
        [Serializable] public sealed class AssaultModel { public long round_task_reset_ts; public string description; public TaskStub[] win_tasks; public TaskStub[] round_tasks; }
        [Serializable] public sealed class BfD { public AssaultModel boss_assault; }
        [Serializable] public sealed class DataD { public BfD boss_fight; }
        [Serializable] public sealed class Env { public DataD data; }

        // createResp: respuesta bossfight/create (bosses + boss_assault); seasonRaw: season (boss_fight_entry.assault) como respaldo del reset ts solo en dev/sim.
        public static void Open(RecoveredFrontend fe, string createResp, string seasonRaw, string selfName, int roomUsers, Action onClose)
        {
            if (Current != null) return;
            var tr = RecoveredRenameDialog.Build(fe, Md5, "BossAssaultDialog", 2100); if (tr == null) return;
            var go = new GameObject("BossAssaultDialog"); go.transform.SetParent(tr.Root.transform, false);
            var c = go.AddComponent<RecoveredBossAssault>(); c.tree = tr; Current = c; c.StartCoroutine(c.Run(fe, createResp, seasonRaw, selfName, roomUsers, onClose));
        }

        private static long ParseLong(string s, string pattern) { var m = Regex.Match(s ?? "", pattern); long v; return m.Success && long.TryParse(m.Groups[1].Value, out v) ? v : 0; }

        private IEnumerator Run(RecoveredFrontend fe, string createResp, string seasonRaw, string selfName, int roomUsers, Action onClose)
        {
            Debug.Log("[BBPC.BossAssault] Tracker battle_mode/boss_assault_page/enter");
            // Modelo: boss_assault real si viene; si no (solo dev) el reset ts de boss_fight_entry.assault.
            AssaultModel am = null; try { var env = SongCatalog.Read<Env>(createResp); am = env != null && env.data != null && env.data.boss_fight != null ? env.data.boss_fight.boss_assault : null; } catch (Exception) { }
            bool real = am != null;
            long reset = real ? am.round_task_reset_ts : ParseLong(seasonRaw, @"""assault""\s*:\s*\{[^}]*""round_task_reset_ts""\s*:\s*(\d+)");
            string desc = real ? am.description : "";
            int nWin = real && am.win_tasks != null ? am.win_tasks.Length : 0, nRound = real && am.round_tasks != null ? am.round_tasks.Length : 0;
            Debug.Log("[BBPC.BossAssault] modelo " + (real ? "boss_assault del servidor" : "DEV (sin boss_assault grabado; reset_ts de boss_fight_entry.assault)") + " reset=" + reset + " winTasks=" + nWin + " roundTasks=" + nRound);
            Action close = () => { if (closed) return; closed = true; RecoveredRenameDialog.Close(tree); Current = null; if (onClose != null) onClose(); };
            RecoveredRenameDialog.Wire(tree.Find("ExitButton"), () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); close(); });
            RecoveredRenameDialog.Wire(tree.Find("InfoButton"), () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); if (string.IsNullOrEmpty(desc)) { Debug.Log("[BBPC.BossAssault] Info: description vacia, sin accion"); return; } Debug.Log("[BBPC.BossAssault] Info -> SeasonDisplayDetailDialog(description)"); });
            RecoveredRenameDialog.Wire(tree.Find("StartButton"), () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); if (roomUsers >= 2) { Debug.Log("[BBPC.BossAssault] Start con " + roomUsers + " jugadores en sala (>=2): OnlineVSAlertDialog cannot_assault_with_other_players"); RecoveredOnlineAlert.ShowMessage(fe, "cannot_assault_with_other_players", "Cannot invade with other players in the room"); return; } Debug.Log("[BBPC.BossAssault] Tracker battle_mode/boss_assault_page/click_invade -> BossFightWSMessageSender.SendStartMatchAssault (dry-run, NO enviado)"); });
            // Refresh: factionTaskShowcases (FeaturedTaskShowcase = SeasonReward) y roundProgressBars (TaskProgressBar = WeeklyReward) se activan solo con 0 < numero de tareas.
            var sr = tree.Find("SeasonReward"); if (sr != null) sr.SetActive(nWin > 0);
            var wr = tree.Find("WeeklyReward"); if (wr != null) wr.SetActive(nRound > 0);
            var rs = tree.Find("ResetText");
            long now = fe.Services.CurrentServerTimestamp ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            string rem = RecoveredBattlePassHelpers.RemainingTime(reset - now);
            if (rs != null) { rs.SetActive(true); RecoveredRenameDialog.SetText(rs.transform, RecoveredLocalization.Text("reset_in", "Reset in") + " <color=#FC7828>" + (rem ?? "") + "</color>"); }
            var nt = tree.Find("NameText"); if (nt != null && !string.IsNullOrEmpty(selfName)) RecoveredRenameDialog.SetText(nt.transform, selfName);
            // BossDisplayCell: rotacion de jefes cada 5 s (igual que la sala).
            RecoveredBossReward.BossInfoEnv e = null; try { e = SongCatalog.Read<RecoveredBossReward.BossInfoEnv>(createResp); } catch (Exception) { }
            var bosses = e != null && e.data != null && e.data.boss_fight != null ? e.data.boss_fight.bosses : null;
            Transform cont = null; foreach (var t in tree.Root.GetComponentsInChildren<Transform>(true)) if (t.name == "RoleDecorContainer" && t.parent != null && t.parent.name == "BossTransform") { cont = t; break; }
            if (bosses == null || bosses.Length == 0 || cont == null) yield break;
            var bdc = tree.Find("BossDisplayCell"); var sg = bdc != null ? bdc.GetComponent<SortingGroup>() : null; if (sg != null) sg.sortingOrder = 2101; 
            // MaskSprite (Animator) del prefab = mascara del Bg/light de la celda (el pack los exporta como SpriteRenderer): se convierte en SpriteMask y Bg/light solo se ven dentro.
            var ms = tree.Find("MaskSprite"); var msr = ms != null ? ms.GetComponent<SpriteRenderer>() : null;
            if (msr != null && msr.sprite != null)
            {
                var mask = ms.AddComponent<SpriteMask>(); mask.sprite = msr.sprite; mask.isCustomRangeActive = false; msr.enabled = false;
                foreach (var nm in new[] { "Bg", "light" }) { var g = tree.Find(nm); var r = g != null ? g.GetComponent<SpriteRenderer>() : null; if (r != null && g.transform.IsChildOf(ms.transform.parent)) r.maskInteraction = SpriteMaskInteraction.VisibleInsideMask; }
            }
            int i = 0; GameObject actor = null; var tried = new System.Collections.Generic.HashSet<string>();
            while (!closed && tried.Count < bosses.Length)
            {
                var role = bosses[i % bosses.Length]; i++;
                if (actor != null) { Destroy(actor); actor = null; }
                if (role.animation == null || string.IsNullOrEmpty(role.animation.md5)) { tried.Add(role.rid); continue; }
                string err = null; yield return RecoveredDynamicRoles.PrepareRole(role.rid, role.animation.url, role.animation.md5, null, x => err = x, () => closed, "BF");
                if (closed) yield break;
                if (err != null) { tried.Add(role.rid); Debug.LogWarning("[BBPC.BossAssault] jefe " + role.rid + " no cargado: " + err); continue; }
                actor = RecoveredDynamicRoles.InstantiateRole(role.animation.md5, "bf_play", cont);
                if (actor != null) { SetLayer(actor, cont.gameObject.layer); var rp = RecoveredRolePlayer.Attach(actor); RecoveredIdleReplay.Attach(actor, rp); Debug.Log("[BBPC.BossAssault] BossDisplayCell " + role.rid + " " + (role.title ?? "")); }
                float until = Time.unscaledTime + 5f; while (Time.unscaledTime < until && !closed) yield return null;
            }
        }
        private static void SetLayer(GameObject go, int layer) { go.layer = layer; foreach (Transform t in go.transform) SetLayer(t.gameObject, layer); }
        private void OnDestroy() { if (Current == this) Current = null; }
    }
}
