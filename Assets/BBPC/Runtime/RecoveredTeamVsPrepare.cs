using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Pantalla de preparacion del 3v3 (TeamVSPreparePresenter, prefab S28_TEAMVS_PREPARE_Remote de android_S28_config_teamvs; pack 7e4a1b0c... con UiPackWorker,
    // raices: S28_TEAMVS_PREPARE_Remote, FactionRewardBF/Boss_Remote, WeeklyRewardBF/Boss_Remote, MileStoneBF/Boss_Remote, TeamVSMissionDiamondCell).
    // Datos: GET battle/teamvs/info (LOG_NET_uddp_2 #47/48; grabado en _mcp_data/server_replies/teamvs_info_LOG_NET_uddp_2.json).
    // Logica (Ghidra): FeaturedTaskShowcase.Refresh (faction: hito = primero con progreso < objetivo, recompensa[0] en RewardDisplay, Obtained si status==2, fill = progreso/objetivo, texto "{0}/{1} Wins"),
    // TaskProgressBar.Refresh (weekly: fill = progreso/total, un TeamVSTaskMilestone por tarea en x = ancho*objetivo/total, TaskMileStone: Amount = cantidad de la 1a recompensa, Obtained si status==2).
    // Faccion 0 = BF ("First", prefabs *BF_Remote), 1 = Boss ("Second", *Boss_Remote).
    // Matchmaking 3v3: RecoveredTeamVsMatch (dry-run). RelicUsageButton = RecoveredRelicUsage.BindTeamVs. NO portado: TeamVSUIConfig (fondo remoto, animacion de recompensas, JumpScareWarning).
    public sealed class RecoveredTeamVsPrepare : MonoBehaviour
    {
        public static string Pack { get { return RecoveredTeamVsSeason.PreparePack; } } public static string Scene { get { return RecoveredTeamVsSeason.PrepareScene; } }
        public class Task { public string tid; public int type, target, finish, status; public RecoveredTaskReward[] rewards; }
        public class Entry { public string period_id; public long close_ts, refresh_ts, round_task_reset_ts; public int next_start_season_id; public SummonEntryData summon_entry; }
        public class Data { public Entry team_vs_entry; public Task[][] faction_tasks; public Task[][] round_tasks; public string description, description_guild; }
        public class Env { public int status; public Data data; }

        public static string SimFile; // Development: respuesta grabada
        public static RecoveredTeamVsPrepare Current { get; private set; }
        private RecoveredFrontend fe; private RecoveredUiTree tree; private RecoveredUiData pack; private UcData anim; private Data data;
        private string FactionName(int k)
        { // app_config/dynamic team_vs[season].faction[k].name (S28 Metal Sonic/Sonic, S29 Mr.L/MX); TeamVSUIConfig.Factions del bundle trae lo mismo
            try { object o; var cfg = fe.Services != null ? fe.Services.DynamicConfiguration : null; if (cfg != null && cfg.Values.TryGetValue("team_vs", out o)) { var d = (Dictionary<string, object>)o; var tv = (Dictionary<string, object>)d[RecoveredTeamVsSeason.Id.ToString()]; var fd = (Dictionary<string, object>)tv["faction"]; var n = (string)((Dictionary<string, object>)fd[k.ToString()])["name"]; if (!string.IsNullOrEmpty(n)) return n; } } catch (Exception) { }
            return RecoveredTeamVsSeason.Id >= 29 ? (k == 0 ? "Mr.L" : "MX") : (k == 0 ? "Metal Sonic" : "Sonic");
        } // TeamVSUIConfig 28_TEAMVS.Factions: clave 0 = Metal Sonic (prefabs *Boss_Remote), 1 = Sonic (*BF_Remote)

        public static void Open(RecoveredFrontend f)
        {
            if (Current != null) return;
            var go = new GameObject("BBPC.TeamVsPrepare"); go.transform.SetParent(f.transform, false);
            var c = go.AddComponent<RecoveredTeamVsPrepare>(); c.fe = f; Current = c; c.StartCoroutine(c.Run());
        }

        private IEnumerator Run()
        {
            string body = null;
            if (!string.IsNullOrEmpty(SimFile)) body = System.IO.File.ReadAllText(SimFile);
            else yield return fe.Services.FetchObserved(RecoveredReadContracts.TeamVsInfo, v => body = v, new Dictionary<string, string> { { "season_id", (fe.Services.Season != null ? fe.Services.Season.season_id : 0).ToString() } }); // TeamVSHelper.Get3V3InfoRequest: GET teamvs/info?...&season_id=<season> (LOG_NET_uddp_2 #47, V4 #1627); sin season_id el servidor responde err_code 6 "item not exist"
            Env env = null; if (body != null) { try { env = SongCatalog.Read<Env>(body); } catch (Exception e) { Debug.LogWarning("[BBPC.TeamVs] info ilegible: " + e.Message); } }
            if (env == null || env.data == null)
            {
                // TeamVSPrepareState.RequestInfo lanza ServerException si status != 1; ExceptionHelper.Handle -> CreateAlertDialog(message del servidor) -> DialogTool.CreateAlertDialog
                var sv = fe.Services; string msg = sv.LastServerErrorRoute == RecoveredReadContracts.TeamVsInfo ? sv.LastServerErrorMessage : null;
                Debug.LogWarning("[BBPC.TeamVs] teamvs/info rechazado err_code=" + sv.LastServerErrorCode + " message=" + msg);
                Close(); Alert(null, string.IsNullOrEmpty(msg) ? "Server is busy. Load failed.Tap to retry" : msg); yield break;
            }
            data = env.data;
            // Solo simulacion: el periodo grabado ya cerro; se alarga un dia para que el driver pueda entrar en la partida
            long simNow = fe.Services.CurrentServerTimestamp ?? 0; if (!string.IsNullOrEmpty(SimFile) && data.team_vs_entry != null && simNow >= data.team_vs_entry.close_ts) data.team_vs_entry.close_ts = simNow + 86400000L;
            Debug.Log("[BBPC.TeamVs] teamvs/info period=" + (data.team_vs_entry != null ? data.team_vs_entry.period_id : "?") + " faction_tasks=" + Len(data.faction_tasks) + " round_tasks=" + Len(data.round_tasks));
            try { Build(); } catch (Exception e) { Debug.LogWarning("[BBPC.TeamVs] pantalla fallo: " + e); Close(); }
        }

        // el dialogo base exige un padre RectTransform; la pagina VS puede estar inactiva (no se vería): contenedor propio bajo el frontend, el canvas del dialogo se ordena por encima de todo
        private void Alert(string key, string fallback)
        {
            var holder = new GameObject("BBPC.TeamVsAlert", typeof(RectTransform)); holder.transform.SetParent(fe.transform, false);
            var d = RecoveredErrorDialog.Show(fe, holder.transform, key, fallback, () => UnityEngine.Object.Destroy(holder), "ok");
            if (d == null) { UnityEngine.Object.Destroy(holder); return; }
            var cv = d.GetComponentInChildren<Canvas>(true); if (cv != null) cv.sortingOrder = 1000;
        }

        private static string Len(Task[][] t) { if (t == null) return "0"; var s = ""; foreach (var a in t) s += (a != null ? a.Length : 0) + ","; return s; }

        private void Build()
        {
            pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = Pack }); var sc = pack != null ? Array.Find(pack.scenes, x => x.name == Scene) : null;
            if (sc == null) throw new InvalidOperationException("pack TeamVS ausente: " + RecoveredUiPacks.LastError);
            anim = RecoveredUiAnim.Load(RecoveredUiPacks.FindDirectory(Pack));
            tree = RecoveredUiBuilder.Build(pack, sc, fe.transform, fe.PortraitCamera); Anim(tree); var root = tree.Root; root.SetActive(true); root.transform.SetAsLastSibling(); root.transform.localScale = Vector3.one; RecoveredShopDialogs.Layer(root, 930);
            var top = tree.Find(Scene).transform; var bg = top.Find("Canvas/BG");
            var factionContent = bg.Find("Scroll View/Viewport/Content/Objects/Faction/Content"); var weeklyContent = bg.Find("Scroll View/Viewport/Content/Objects/Weekly/Content");
            // TeamVSUIConfig: Background = sprite "bg" (828x1792, sharedassets del bundle -> Sprites/config_bg.png), Header = prefab Character (Banner + Title animado) como primer hijo de Objects
            var bgImg = bg.GetComponent<Image>(); var dir = RecoveredUiPacks.FindDirectory(Pack); var bgf = dir != null ? System.IO.Path.Combine(dir, "Sprites/config_bg.png") : null;
            if (bgImg != null && bgf != null && System.IO.File.Exists(bgf)) { var bt = new Texture2D(2, 2, TextureFormat.RGBA32, false); bt.LoadImage(System.IO.File.ReadAllBytes(bgf)); bgImg.sprite = Sprite.Create(bt, new Rect(0, 0, bt.width, bt.height), new Vector2(0.5f, 0.5f), 100f); bgImg.type = Image.Type.Simple; bgImg.enabled = true; }
            var objects = bg.Find("Scroll View/Viewport/Content/Objects"); var hdr = Cell("Character", objects); if (hdr != null) hdr.transform.SetSiblingIndex(0); if (hdr != null) StartCoroutine(HolidayBanner(hdr));
            for (int f = 0; f < 2; f++)
            {
                string suffix = f == 0 ? "Boss" : "BF";
                var fc = Cell("FactionReward" + suffix + "_Remote", factionContent); if (fc != null) FillFaction(fc, f);
                var wc = Cell("WeeklyReward" + suffix + "_Remote", weeklyContent); if (wc != null) FillWeekly(wc, f, suffix);
            }
            // ResetText: reset_in + tiempo restante hasta round_task_reset_ts
            long now = fe.Services.CurrentServerTimestamp ?? 0; var rt = bg.Find("Scroll View/Viewport/Content/Objects/Weekly/ResetText");
            if (rt != null && rt.TryGetComponent<Text>(out var rtx) && data.team_vs_entry != null) rtx.text = RecoveredLocalization.Text("reset_in", "Reset in") + " <color=#FC7828>" + RecoveredTimeText.RemainingString(data.team_vs_entry.round_task_reset_ts - now) + "</color>"; // TeamVSPreparePresenter: restante en #FC7828
            // Botones de partida: sin WS grabado, solo log
            var bar = bg.Find("Overlay/Bottom/Bar");
            string[] btn = { "Fight for First", "Random", "Fight for Second" };
            for (int i = 0; i < 3; i++)
            {
                var b = bar != null ? bar.Find(btn[i]) : null; if (b == null) continue; int k = i == 0 ? 0 : i == 1 ? -1 : 1;
                if (k >= 0) { var t = b.Find("Text"); if (t != null && t.TryGetComponent<Text>(out var tx)) tx.text = RecoveredLocalization.Text("3v3_fight_for_someone", "Fight For _$$_").Replace("_$$_", FactionName(k)); }
                RecoveredShopDialogs.Wire(b, () =>
                {
                    RecoveredSoundManager.PlayOneShot("SE_Tap"); long nw = fe.Services.CurrentServerTimestamp ?? 0;
                    if (data.team_vs_entry != null && nw >= data.team_vs_entry.close_ts) { Alert("team_vs_closed", "3V3 Fight has not started yet"); return; } // <Start>b__3: ahora >= cierre -> CreateAlertDialog(team_vs_closed)
                    RecoveredTeamVsMatch.Begin(fe, data.team_vs_entry != null ? data.team_vs_entry.period_id : null, k); // k: 0 First, -1 Random, 1 Second (dry-run; ver RecoveredTeamVsMatch)
                });
            }
            { var rub = tree.Find("RelicUsageButton"); RecoveredRelicUsage.BindTeamVs(fe, rub != null ? rub.transform : null, data.team_vs_entry != null ? data.team_vs_entry.summon_entry : null); }
            var info = bg.Find("Overlay/Top/InfoButton"); RecoveredShopDialogs.Wire(info, () => { Debug.Log("[BBPC.TeamVs] Tracker battle_mode/team_vs/show_introduction"); RecoveredDetailDialog.Show(fe, data.description, 960); }); // <Start>b__13_2: DialogTool.CreateDisplayDetailDialog(model.Description)
            RecoveredShopDialogs.Wire(bg.Find("Overlay/Top/ExitButton"), () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); Close(); });
        }

        // Animators del prefab (Character/Title, botones AnimButtonFirst/Second, Random Head, Loading...) con RecoveredUiClipPlayer (anim.json del pack)
        private void Anim(RecoveredUiTree t)
        {
            if (anim == null || anim.animators == null || t == null) return;
            foreach (var a in anim.animators) { GameObject go; if (t.Objects.TryGetValue(a.owner, out go) && go != null) RecoveredUiClipPlayer.Attach(go, anim, a, pack); }
        }

        // HolidaySpriteReplacer del prefab Character (typetree S28_config_teamvs): key 5 TEAMVS_BANNER -> Image Banner <- teamvs_banner del background_pack del evento.
        private IEnumerator HolidayBanner(GameObject hdr)
        {
            Dictionary<string, Sprite> sp = null; yield return RecoveredHolidaySprites.Load(fe, r => sp = r);
            if (sp == null || this == null || hdr == null) yield break;
            var b = hdr.transform.Find("Banner"); if (b != null) RecoveredHolidaySprites.Replace(sp, "teamvs_banner", b.gameObject);
        }

        private GameObject Cell(string scene, Transform parent)
        {
            var sc = Array.Find(pack.scenes, x => x.name == scene); if (sc == null || parent == null) return null;
            var t = RecoveredUiBuilder.Build(pack, sc, fe.transform, fe.PortraitCamera); var go = t.Find(scene); go.transform.SetParent(parent, false); go.SetActive(true); Anim(t); UnityEngine.Object.Destroy(t.Root); return go;
        }

        // FeaturedTaskShowcase.Refresh
        private void FillFaction(GameObject cell, int f)
        {
            var tasks = data.faction_tasks != null && f < data.faction_tasks.Length ? data.faction_tasks[f] : null; if (tasks == null || tasks.Length == 0) { cell.SetActive(false); return; }
            int progress = tasks[0].finish; int idx = tasks.Length - 1; for (int i = 0; i < tasks.Length; i++) if (progress < tasks[i].target) { idx = i; break; } // GetMileStoneIndexAtProgress
            var m = tasks[idx]; var par = cell.transform.Find("Parent");
            bool has = m.rewards != null && m.rewards.Length > 0;
            if (par != null)
            {
                foreach (var vn in new[] { "Name", "NameBoxComponent", "BFCover", "Diamond", "StarShield", "DecorCover", "StarBooster" }) { var vt = par.Find(vn); if (vt != null) vt.gameObject.SetActive(false); } // vistas por tipo del prefab: se sustituyen por el RewardDisplay reutilizable (Bar/Text/Head/Obtained se conservan)
                // BFCoverPresenter (withQuality=1, useBG=1): rol con marco e icono de calidad, imagen dentro de referencedSize 200x200. El resto de tipos sigue con el RewardDisplay reutilizable.
                var bf = par.Find("BFCover"); var role = has && m.rewards[0].type == 2 ? m.rewards[0].role : null; var icon = bf != null ? bf.Find("BFIcon") : null;
                if (role != null && role.icon != null && icon != null && icon.TryGetComponent<RawImage>(out var raw))
                {
                    bf.gameObject.SetActive(true); icon.gameObject.SetActive(true); var up = bf.Find("UpgradeIcon"); if (up != null) up.gameObject.SetActive(false);
                    var ri = bf.Find("RarityIcon"); RecoveredRarity.Apply(pack, bf.GetComponent<Image>(), ri != null ? ri.GetComponent<Image>() : null, role);
                    var cb = icon.GetComponent<RecoveredCoverBinding>() ?? icon.gameObject.AddComponent<RecoveredCoverBinding>(); cb.fitBox = new Vector2(200f, 200f);
                    cb.Bind(fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>(), role.icon, raw, null, true, true);
                }
                else if (has) RecoveredRewardDisplay.Create(fe, par, m.rewards[0], 260f, true);
            }
            var obt = par != null ? par.Find("Obtained") : null; if (obt != null) obt.gameObject.SetActive(m.status == 2);
            var bar = par != null ? par.Find("Bar/Image") : null; if (bar != null && bar.TryGetComponent<Image>(out var img)) img.fillAmount = m.target > 0 ? (float)progress / m.target : 0f;
            var tx = par != null ? par.Find("Text") : null; if (tx != null && tx.TryGetComponent<Text>(out var t)) t.text = string.Format("{0}/{1} Wins", progress, m.target);
        }

        private static readonly string[] SpriteByIndex = { "Sprite:zs_2424544928032781294", "Sprite:zz_-7099668833663386260", "Sprite:zd_-2167691532648794727" };
        // TaskProgressBar.Refresh + TaskMileStone.Refresh
        private void FillWeekly(GameObject cell, int f, string suffix)
        {
            var tasks = data.round_tasks != null && f < data.round_tasks.Length ? data.round_tasks[f] : null; if (tasks == null || tasks.Length == 0) { cell.SetActive(false); return; }
            int progress = tasks[0].finish, total = 0; foreach (var t in tasks) total = Math.Max(total, t.target); if (total < 1) total = 1;
            var fill = cell.transform.Find("Bar/Fill"); if (fill != null && fill.TryGetComponent<Image>(out var fi)) fi.fillAmount = Mathf.Clamp01((float)progress / total);
            var parent = cell.transform.Find("Bar/Milestones") as RectTransform; if (parent == null) return;
            float w = ((RectTransform)cell.transform.Find("Bar")).rect.width; if (w <= 0f) w = 496f;
            for (int i = 0; i < tasks.Length; i++)
            {
                var ms = Cell("MileStone" + suffix + "_Remote", parent); if (ms == null) continue; var rt = (RectTransform)ms.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f); rt.anchoredPosition = new Vector2(w * tasks[i].target / total, 0f);
                var am = ms.transform.Find("Amount"); if (am != null && am.TryGetComponent<Text>(out var at)) at.text = tasks[i].rewards != null && tasks[i].rewards.Length > 0 ? tasks[i].rewards[0].quantity.ToString() : "";
                // TaskMileStone.Refresh: diamondSpriteByIndex[i] (zs, zz, zd; el ultimo por defecto) y obtainedObjects = {Obtained, Fill}.
                var dm = ms.transform.Find("diamond"); if (dm != null && dm.TryGetComponent<Image>(out var di)) { var sp = RecoveredUiBuilder.Asset<Sprite>(pack, SpriteByIndex[Mathf.Min(i, SpriteByIndex.Length - 1)]); if (sp != null) di.sprite = sp; }
                bool got = tasks[i].status == 2; foreach (var on in new[] { "Obtained", "Fill" }) { var ob = ms.transform.Find(on); if (ob != null) ob.gameObject.SetActive(got); }
            }
        }

        // TeamVSGameManager: Prepare -> Loading -> PlayRoom; la pantalla Prepare no debe verse (ni tapar la partida) mientras dura la partida simulada.
        public static void SetVisible(bool on) { var c = Current; if (c != null && c.tree != null && c.tree.Root != null) c.tree.Root.SetActive(on); }
        private void Close() { if (tree != null && tree.Root != null) { tree.Root.SetActive(false); Destroy(tree.Root); } Current = null; Destroy(gameObject); }
    }
}
