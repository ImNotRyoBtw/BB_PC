using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    public sealed class SummonTasksData { public long round_expiration; public RecoveredTaskPeriodItem[] season_tasks, round_tasks; public string description; }
    public sealed class SummonTasksEnv { public int status; public SummonTasksData data; }

    // SummonRewardDisplayDialog (pack summondialog d652b8af): el "..." (DetailDialogButton) del GodLeaderboardDialog. Ghidra GodLeaderboardDialog.<Start>b__12_1 -> Tracker click_detail ->
    // RequestRewardAndShowDialog: SummonHelper.GetSummonTasks (GET /beatmusic/battle/summon/tasks?season_id=; LOG_NET_udp_V4_2 #918) -> DialogTool.ShowSummonRewardDisplayDialog -> Refresh(model):
    //  season = FeaturedTaskShowcase (progreso = SeasonTasks[0].finish; muestra el hito GetMileStoneIndexAtProgress con rewards[0] (name_box), texto "{0}/{1}", fill progreso/objetivo, Obtained si status==2; oculto si no hay tareas);
    //  weekly = TaskProgressBar (RoundTasks: fill = progreso/total, un TaskMileStone por tarea en x = ancho*target/total: texto = quantity de rewards[0], sprite diamondSpriteByIndex[i] (zs/zz/zd), Obtained+Fill si status==2);
    //  ResetText = I18N reset_in + " <color=#FC7828>" + RemainingTime(round_expiration - hora de servidor) + "</color>"; Description = data.description.
    // El prefab TaskMileStone (MileStoneBossAssault) esta en el mismo bundle summondialog y no es raiz de pack: se extrajo con UiPackWorker a un pack local (ver ORIGEN.txt, clave hex arbitraria).
    // POST /beatmusic/battle/summon/reward {client_id,tid} (SummonHelper.PostSummonRewards) al pulsar un hito con status==1: NO se envia (dry-run, solo log) salvo BBPC_SUMMON_REAL=1 en Dev.
    // NO portado: animacion DoValue de las barras (ChainedTaskAnimationController) ni la animacion de obtencion de recompensa.
    public static class RecoveredSummonTasks
    {
        public const string Route = RecoveredReadContracts.SummonTasks;
        public const string MilestonePack = "5b7c3e9a1d4f4b2e8a6c0f3d9e1b7a42";
        private static readonly string[] SpriteByIndex = { "Sprite:zs_2424544928032781294", "Sprite:zz_-7099668833663386260", "Sprite:zd_-2167691532648794727" }; // TaskMileStone.diamondSpriteByIndex del prefab original
        private static bool opening;
        private static Transform F(Transform t, string n) { if (t == null) return null; foreach (Transform c in t) { if (c.name == n) return c; var d = F(c, n); if (d != null) return d; } return null; }

        public static void Open(RecoveredFrontend fe, string simFile = null) { if (fe != null && !opening) fe.StartCoroutine(Run(fe, simFile)); }

        private static IEnumerator Run(RecoveredFrontend fe, string simFile)
        {
            opening = true; string body = null;
            if (simFile != null) { try { body = System.IO.File.ReadAllText(simFile); } catch (Exception e) { Debug.LogWarning("[BBPC.Summon] tasks sim: " + e.Message); } }
            else { var q = new Dictionary<string, string> { { "season_id", (fe.Services.Season != null ? fe.Services.Season.season_id : 0).ToString() } }; yield return fe.Services.FetchObserved(Route, b => body = b, q); }
            SummonTasksEnv env = null; try { if (body != null) env = SongCatalog.Read<SummonTasksEnv>(body); } catch (Exception e) { Debug.LogWarning("[BBPC.Summon] tasks ilegible: " + e.Message); }
            opening = false;
            if (env == null || env.data == null) { Debug.LogWarning("[BBPC.Summon] tasks: sin datos"); RecoveredTipsDialog.ShowServerError(fe, fe.transform, null); yield break; }
            try { Show(fe, env.data); } catch (Exception e) { Debug.LogWarning("[BBPC.Summon] tasks: " + e); }
        }

        private static void Show(RecoveredFrontend fe, SummonTasksData d)
        {
            var tree = RecoveredRenameDialog.Build(fe, RecoveredSummon.Pack, "SummonRewardDisplayDialog", 120); if (tree == null) return; var root = tree.Root;
            RecoveredRenameDialog.Wire(tree.Find("ExitButton"), () => UnityEngine.Object.Destroy(root));
            var season = d.season_tasks ?? new RecoveredTaskPeriodItem[0]; var weekly = d.round_tasks ?? new RecoveredTaskPeriodItem[0];
            var sr = F(root.transform, "SeasonReward"); if (sr != null) { sr.gameObject.SetActive(season.Length > 0); if (season.Length > 0) Season(fe, sr, season); }
            var wr = F(root.transform, "WeeklyReward"); var wk = wr != null ? wr.parent : null; if (wk != null && wk.name == "Content") wk = wk.parent; if (wk != null) wk.gameObject.SetActive(weekly.Length > 0);
            if (wr != null && weekly.Length > 0) Weekly(fe, wr, weekly);
            var long0 = fe.Services.CurrentServerTimestamp; long now = long0.HasValue ? long0.Value : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            RecoveredRenameDialog.SetText(F(root.transform, "ResetText"), RecoveredLocalization.Text("reset_in", "Reset in") + " <color=#FC7828>" + RecoveredTimeText.RemainingString(d.round_expiration - now) + "</color>");
            RecoveredRenameDialog.SetText(F(F(root.transform, "Description"), "Text (Legacy)"), d.description);
            Debug.Log("[BBPC.Summon] SummonRewardDisplayDialog: season=" + season.Length + " weekly=" + weekly.Length + " expira=" + d.round_expiration);
        }

        // FeaturedTaskShowcase.Refresh
        private static void Season(RecoveredFrontend fe, Transform cell, RecoveredTaskPeriodItem[] tasks)
        {
            int progress = tasks[0].finish; int idx = tasks.Length - 1; for (int i = 0; i < tasks.Length; i++) if (progress < tasks[i].target) { idx = i; break; } // GetMileStoneIndexAtProgress
            var m = tasks[idx]; var par = cell.Find("Parent"); if (par == null) return;
            foreach (var vn in new[] { "Name", "NameBoxComponent", "BFCover", "Diamond", "StarShield", "DecorCover", "StarBooster" }) { var vt = par.Find(vn); if (vt != null) vt.gameObject.SetActive(false); } // vistas por tipo del RewardDisplay: se sustituye por el RewardDisplay reutilizable
            if (m.rewards != null && m.rewards.Length > 0)
            {
                var r0 = m.rewards[0];
                var nbx = par.Find("NameBoxComponent"); // FeaturedTaskShowcase: la vista NameBoxComponent del prefab (440x105 en SummonRewardDisplayDialog), no el RewardDisplay de 260
                if (r0.type == (int)RecoveredRewardType.Border && r0.name_box != null && nbx != null && nbx.TryGetComponent<Image>(out var nbi))
                {
                    nbx.gameObject.SetActive(true);
                    foreach (var pn in new[] { "NameParent/NameText", "NameText", "rankingText", "FriendOrEmoji", "GuildParent", "NameParent/GuildParent" }) { var a = nbx.Find(pn); if (a != null) a.gameObject.SetActive(false); }
                    var cache = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>();
                    nbx.gameObject.AddComponent<RecoveredCoverBinding>().BindLocalSprite(cache, r0.name_box.fore_box, nbi);
                }
                else RecoveredRewardDisplay.Create(fe, par, r0, 260f, true);
            }
            var obt = par.Find("Obtained"); if (obt != null) obt.gameObject.SetActive(m.status == 2);
            var bar = par.Find("Bar/Image"); if (bar != null && bar.TryGetComponent<Image>(out var img)) img.fillAmount = m.target > 0 ? Mathf.Clamp01((float)progress / m.target) : 0f;
            var tx = par.Find("Text"); if (tx != null && tx.TryGetComponent<Text>(out var t)) t.text = string.Format("{0}/{1}", progress, m.target); // hintFormat "{0}/{1}" (MonoBehaviour del prefab)
        }

        // TaskProgressBar.Refresh + TaskMileStone.Refresh
        private static void Weekly(RecoveredFrontend fe, Transform cell, RecoveredTaskPeriodItem[] tasks)
        {
            int progress = tasks[0].finish, total = 0; foreach (var t in tasks) total = Math.Max(total, t.target); if (total < 1) total = 1;
            var fill = cell.Find("Bar/Fill"); if (fill != null && fill.TryGetComponent<Image>(out var fi)) fi.fillAmount = Mathf.Clamp01((float)progress / total);
            var parent = cell.Find("Bar/Milestones") as RectTransform; if (parent == null) return;
            float w = parent.rect.width; if (w <= 0f) w = ((RectTransform)cell.Find("Bar")).rect.width;
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = MilestonePack }); var sc = pack != null ? Array.Find(pack.scenes, x => x.name == "MileStoneBossAssault") : null;
            if (sc == null) { Debug.LogWarning("[BBPC.Summon] pack de hitos ausente: " + RecoveredUiPacks.LastError); return; }
            for (int i = 0; i < tasks.Length; i++)
            {
                var task = tasks[i]; if (task.rewards == null || task.rewards.Length == 0) continue; // SetActive(rewards.Length > 0)
                var t = RecoveredUiBuilder.Build(pack, sc, fe.transform, fe.PortraitCamera); var ms = t.Find("MileStoneBossAssault"); ms.transform.SetParent(parent, false); ms.SetActive(true); UnityEngine.Object.Destroy(t.Root);
                var rt = (RectTransform)ms.transform; rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f); rt.anchoredPosition = new Vector2(w * task.target / total, 0f);
                var am = ms.transform.Find("Amount"); if (am != null && am.TryGetComponent<Text>(out var at)) at.text = task.rewards[0].quantity.ToString();
                var dm = ms.transform.Find("diamond"); if (dm != null && dm.TryGetComponent<Image>(out var di)) { var sp = RecoveredUiBuilder.Asset<Sprite>(pack, SpriteByIndex[Mathf.Min(i, SpriteByIndex.Length - 1)]); if (sp != null) di.sprite = sp; }
                bool got = task.status == 2; var ob = ms.transform.Find("Obtained"); if (ob != null) ob.gameObject.SetActive(got); var fl = ms.transform.Find("Fill"); if (fl != null) fl.gameObject.SetActive(got); // obtainedObjects = {Obtained, Fill}
                var tk = task; var pin = ms.transform.Find("Pin"); if (tk.status == 1 && pin != null)
                { var bt = ms.AddComponent<Button>(); bt.targetGraphic = pin.GetComponent<Image>(); bt.onClick.AddListener(() => Claim(fe, tk)); }
            }
        }

        private static void Claim(RecoveredFrontend fe, RecoveredTaskPeriodItem task)
        {
            Debug.Log("[BBPC.Summon] POST /beatmusic/battle/summon/reward body={\"client_id\":\"<nuevo>\",\"tid\":\"" + task.tid + "\"}");
            if (!RecoveredNetPolicy.SendUnverified("BBPC_SUMMON_REAL")) { Debug.Log("[BBPC.Summon] DRY-RUN: reclamo no enviado (BBPC_SUMMON_REAL=1 en Dev para enviarlo; el original anima SummonRewardDisplayDialog.TaskAnimationController.ObtainRewardImpl)"); return; }
            Debug.Log("[BBPC.Summon] BBPC_SUMMON_REAL: el POST real de reclamo no esta portado (solo logueado)");
        }
    }
}
