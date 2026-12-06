using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    public sealed class LbInfo { public int score, rank; public float percent; }
    public sealed class LbLeader { public RecoveredServerUser user; public RecoveredFriendRank rank_info; public LbInfo leader_info; public RecoveredFriendGuild guild; }
    public sealed class LbGuildRow { public string guild_id, guild_name; public int guild_level; public LbInfo leader_info; }
    public sealed class LbPData { public string id, description; public int timezone, min_required_score; public long update_time; public LbLeader me; public LbLeader[] items; }
    public sealed class LbGData { public string id, description; public int timezone, min_required_score; public long update_time; public LbGuildRow me; public LbGuildRow[] items; }
    public sealed class LbPEnv { public int status; public LbPData data; }
    public sealed class LbGEnv { public int status; public LbGData data; }

    // WorldBossLeaderboardDialog (pack a330a658, lightdialog29). Ghidra: Dialog.Refresh(id, periodID) -> SetIDs en ambos paneles; Start: infoButton = CreateDisplayDetailDialog(description del panel activo),
    // tabs visibles si GuildManager.HasInitialized (hay clan). Paneles (WorldBossLeaderboardPersonalPanel/GuildPanel): OnEnable -> Refresh: GET battle/worldboss/leaderboard[/guild]?season_id&id&period_id,
    // UpdateTime = time_lastreset(update_time + timezone h, "yyyy/MM/dd HH:mm", timezone), EnhancedScroller con items+1 celdas (la ultima, sin modelo = BottomState "world_boss_ranking_desc"), MyInfo.Refresh(me).
    // Celda: LeaderboardRanking.Refresh(rank) (<=3 medalla jb1..3, si no texto), BFCover (avatar), NameRankComponent, Score "{0}". MyInfo: Percentage "top_display" con {0:F2} si no hay rank.
    // Guild: Name, "lv.{0}", Score; MyInfo.Normal si el jugador tiene clan, si no GuildButton (SafeShowGuildDialog, no portado).
    public sealed class RecoveredWorldBossLeaderboard : MonoBehaviour
    {
        private RecoveredFrontend fe; private RecoveredUiTree dlg; private string entryId, periodId; private int seasonId, tab = -1; private bool alive = true;
        private LbPData pdata; private LbGData gdata; private RecoveredCoverCache covers; private readonly List<GameObject> built = new List<GameObject>();
        private Sprite[] medals = new Sprite[3];

        public static RecoveredWorldBossLeaderboard Show(RecoveredFrontend f, string id, string period, int season)
        {
            var go = new GameObject("BBPC.WBLeaderboard"); go.transform.SetParent(f.transform, false);
            var c = go.AddComponent<RecoveredWorldBossLeaderboard>(); c.fe = f; c.entryId = id; c.periodId = period; c.seasonId = season;
            try { c.Build(); Current = c; } catch (Exception e) { Debug.LogWarning("[BBPC.WBLeaderboard] " + e); Destroy(go); return null; }
            return c;
        }

        private static Transform F(Transform t, string name) { if (t == null) return null; foreach (Transform c in t) { if (c.name == name) return c; var d = F(c, name); if (d != null) return d; } return null; }
        private static void Txt(Transform t, string v) { if (t != null && t.TryGetComponent<Text>(out var x)) { x.supportRichText = true; x.text = v ?? ""; } }
        private static string L(string key, string fb) { return RecoveredLocalization.Text(key, fb); }

        private void Build()
        {
            dlg = RecoveredRenameDialog.Build(fe, RecoveredWorldBoss.DialogPack, "WorldBossLeaderboardDialog", 80); if (dlg == null) throw new InvalidOperationException("escena ausente");
            covers = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>(); covers.AllowRemote = Application.isPlaying;
            var root = dlg.Root.transform;
            Txt(F(root, "Top") != null ? F(F(root, "Top"), "Text") : null, L("world_boss_ranking_title", "Super Boss Ranking"));
            var tabs = F(root, "Tabs"); bool hasGuild = fe.Account != null && fe.Account.ServerProfile != null && fe.Account.ServerProfile.user != null && !string.IsNullOrEmpty(fe.Account.ServerProfile.user.guild_id);
            if (tabs != null) tabs.gameObject.SetActive(hasGuild);
            Txt(F(root, "PersonalTab") != null ? F(F(root, "PersonalTab"), "text") : null, L("worldboss_leaderboard_personal_title", "Player"));
            Txt(F(root, "GuildTab") != null ? F(F(root, "GuildTab"), "text") : null, L("worldboss_leaderboard_clan_title", "Clan"));
            RecoveredRenameDialog.Wire(dlg.Find("CloseButton"), Close);
            RecoveredRenameDialog.Wire(dlg.Find("DetailDialogButton"), () => { var d = tab == 1 ? (gdata != null ? gdata.description : null) : (pdata != null ? pdata.description : null); Debug.Log("[BBPC.WBLeaderboard] info (CreateDisplayDetailDialog)"); RecoveredDetailDialog.Show(fe, d, 100); });
            RecoveredRenameDialog.Wire(dlg.Find("PersonalTab"), () => SelectTab(0)); RecoveredRenameDialog.Wire(dlg.Find("GuildTab"), () => SelectTab(1));
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredWorldBoss.DialogPack });
            for (int i = 0; i < 3; i++) medals[i] = pack != null ? RecoveredUiBuilder.Asset<Sprite>(pack, "Sprite:jb" + (i + 1) + "_" + new[] { "-8796792606536705854", "-4625822498617754533", "-4790161913726880098" }[i]) : null;
            SelectTab(0);
        }

        private Sprite tabOn, tabOff; private Transform firstCell;
        private void SelectTab(int t)
        {
            if (t == tab) return; tab = t;
            var pt = dlg.Find("PersonalTab"); var gt = dlg.Find("GuildTab"); Image pi = pt != null ? pt.GetComponent<Image>() : null, gi = gt != null ? gt.GetComponent<Image>() : null;
            if (tabOn == null && pi != null && gi != null) { tabOn = pi.sprite; tabOff = gi.sprite; } // PersonalTab nace seleccionada (renwubiaoqian1), GuildTab sin seleccionar (renwubiaoqian2)
            if (pi != null && gi != null && tabOn != null) { pi.sprite = t == 0 ? tabOn : tabOff; gi.sprite = t == 1 ? tabOn : tabOff; }
            var pp = F(dlg.Root.transform, "Personal"); var gp = F(dlg.Root.transform, "Guild"); if (pp != null) pp.gameObject.SetActive(t == 0); if (gp != null) gp.gameObject.SetActive(t == 1);
            if (t == 0 && pdata == null) StartCoroutine(LoadPersonal()); else if (t == 1 && gdata == null) StartCoroutine(LoadGuild());
        }

        private IEnumerator Fetch(string route, Action<string> got)
        {
            string body = null; var q = new Dictionary<string, string> { { "season_id", seasonId.ToString() }, { "id", entryId }, { "period_id", periodId } };
            Debug.Log("[BBPC.WBLeaderboard] GET " + route + " season_id=" + seasonId + " id=" + entryId + " period_id=" + periodId);
            yield return fe.Services.FetchObserved(route, b => body = b, q); got(body);
        }

        private Transform Panel(string n) { return F(dlg.Root.transform, n); }
        private void Loading(Transform panel, bool on) { var li = panel != null ? F(panel, "LoadingIndicator") : null; if (li != null) li.gameObject.SetActive(on); var lp = panel != null ? F(panel, "LoadingParent") : null; if (lp != null) lp.gameObject.SetActive(!on); }

        private void SetUpdateTime(long ts, int tz)
        {
            var t = F(dlg.Root.transform, "UpdateTime"); if (t == null) return;
            string when = DateTimeOffset.FromUnixTimeMilliseconds(ts).AddHours(tz).ToString("yyyy/MM/dd HH:mm", CultureInfo.InvariantCulture);
            Txt(t, L("time_lastreset", "Last Updated: _$$0$$_ UTC+_$$1$$_").Replace("_$$0$$_", when).Replace("_$$1$$_", tz.ToString()));
        }

        private GameObject BuildCell(string scene, Transform content, int i, float h)
        {
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredWorldBoss.DialogPack }); var sc = Array.Find(pack.scenes, s => s.name == scene);
            var tree = RecoveredUiBuilder.Build(pack, sc, fe.transform, fe.PortraitCamera); tree.Root.transform.SetParent(transform, false); built.Add(tree.Root);
            var go = tree.Find(scene); go.transform.SetParent(content, false);
            if (i == 0 && scene == "LeaderboardItem") firstCell = go.transform;
            var rt = (RectTransform)go.transform; rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(1, 1); rt.pivot = new Vector2(0.5f, 1); rt.anchoredPosition = new Vector2(0, -i * h); rt.sizeDelta = new Vector2(0, h); rt.localScale = Vector3.one;
            return go;
        }

        private float Fit(Transform panel, int n, string scene, out Transform content)
        {
            content = F(F(panel, "Scroll View"), "Content"); var cr = (RectTransform)content; var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredWorldBoss.DialogPack });
            float h = 144f; // LeaderboardItem / GuildLeaderboardItem: alto 144 (typetree del prefab)
            cr.anchorMin = new Vector2(0, 1); cr.anchorMax = new Vector2(1, 1); cr.pivot = new Vector2(0.5f, 1); cr.anchoredPosition = Vector2.zero; cr.sizeDelta = new Vector2(0, h * n);
            var sr = F(panel, "Scroll View").GetComponent<ScrollRect>(); if (sr != null) { sr.content = cr; sr.horizontal = false; sr.vertical = true; sr.verticalNormalizedPosition = 1f; var vp = F(panel, "Viewport"); if (sr.viewport == null && vp != null) sr.viewport = (RectTransform)vp; }
            return h;
        }

        private void Rank(Transform ranking, int rank)
        {
            if (ranking == null) return; var img = F(ranking, "RankImage"); var txt = F(ranking, "Rank"); bool medal = rank >= 1 && rank <= 3;
            if (img != null) { img.gameObject.SetActive(medal); if (medal && img.TryGetComponent<Image>(out var im) && medals[rank - 1] != null) im.sprite = medals[rank - 1]; }
            if (txt != null) { txt.gameObject.SetActive(!medal); Txt(txt, rank.ToString()); }
        }

        private void Player(Transform cell, LbLeader m)
        {
            var u = m.user; if (u == null) return;
            var icon = F(cell, "BFIcon");
            if (icon != null && icon.TryGetComponent<RawImage>(out var raw)) { icon.gameObject.SetActive(true); var b = icon.GetComponent<RecoveredCoverBinding>() ?? icon.gameObject.AddComponent<RecoveredCoverBinding>(); b.useAuthoredBox = true; var bfc = F(cell, "BFCover") as RectTransform; if (bfc != null) b.fitBox = bfc.rect.size; /* BFCoverComponent.UpdateRole(referencedSize): el avatar cabe en el cuadro BFCover */ b.Bind(covers, u.avatar ?? (u.bf != null ? u.bf.icon : null), raw, null, true, true); }
            var nr = F(cell, "Name&Rank"); string gname = (m.guild != null ? m.guild.guild_name : null) ?? (u.guild != null ? u.guild.guild_name : null);
            if (nr != null)
            {
                RecoveredNameBox.Bind(F(nr, "NameBoxComponent"), covers, u.name_box, u.screen_name, gname, true); // guildDisplayType=1 (Inside) en el NameBoxComponent del prefab (typetree lightdialog29)
                foreach (var ic in nr.GetComponentsInChildren<Image>(true)) if (ic.name == "Icon" && ic.sprite == null) ic.enabled = false; // icono de clan del prefab sin sprite asignado (se veria como cuadro blanco; el original lo rellena en runtime, origen no encontrado)
                var rk = F(nr, "rankingText"); if (rk != null) rk.gameObject.SetActive(false); var fo = F(nr, "FriendOrEmoji"); if (fo != null) fo.gameObject.SetActive(false);
                var rg = F(nr, "RankImageComponent"); if (rg != null) RecoveredNameBox.ApplyRank(rg, m.rank_info != null ? m.rank_info.rank : 0, m.rank_info != null ? m.rank_info.level : 0, m.rank_info != null ? m.rank_info.rank_num : 0);
            }
        }

        private void Percentage(Transform my, LbInfo li)
        {
            var pct = F(my, "Percentage"); bool showPct = li != null && li.rank <= 0; var rp = F(my, "RankParent"); if (rp != null) rp.gameObject.SetActive(!showPct);
            if (li != null && li.rank > 0) Rank(rp, li.rank);
            if (pct != null) { pct.gameObject.SetActive(showPct); if (showPct) Txt(pct, L("top_display", "Top _$$_%").Replace("_$$_", li.percent.ToString("F2", CultureInfo.InvariantCulture))); }
        }

        private IEnumerator LoadPersonal()
        {
            var panel = Panel("Personal"); Loading(panel, true); string body = null;
            yield return Fetch(RecoveredReadContracts.WorldBossLeaderboard, b => body = b);
            if (!alive) yield break; LbPEnv env = null; try { if (body != null) env = SongCatalog.Read<LbPEnv>(body); } catch (Exception e) { Debug.LogWarning("[BBPC.WBLeaderboard] personal ilegible: " + e.Message); }
            if (env == null || env.status != 1 || env.data == null) { Debug.LogWarning("[BBPC.WBLeaderboard] personal sin datos"); Loading(panel, false); yield break; }
            pdata = env.data; Loading(panel, false); SetUpdateTime(pdata.update_time, pdata.timezone);
            var items = pdata.items ?? new LbLeader[0]; Transform content; float h = Fit(panel, items.Length + 1, "LeaderboardItem", out content);
            for (int i = 0; i <= items.Length; i++)
            {
                var go = BuildCell("LeaderboardItem", content, i, h); var m = i < items.Length ? items[i] : null; bool has = m != null && m.user != null;
                var bs = F(go.transform, "BottomState"); var hp = F(go.transform, "HasPlayerState"); if (bs != null) bs.gameObject.SetActive(!has); if (hp != null) hp.gameObject.SetActive(has);
                if (!has) { Txt(bs != null ? F(bs, "Text") : null, L("world_boss_ranking_desc", "Score at least _$$_ points to enter the Rankings").Replace("_$$_", pdata.min_required_score.ToString())); continue; }
                Rank(F(go.transform, "HasPlayerState"), m.leader_info != null && m.leader_info.rank > 0 ? m.leader_info.rank : 1);
                Txt(F(go.transform, "ScoreTitle"), L("score", "SCORE")); Txt(F(go.transform, "Score"), (m.leader_info != null ? m.leader_info.score : 0).ToString());
                Player(go.transform, m);
            }
            var my = F(panel, "My"); if (my != null && pdata.me != null)
            {
                Player(my, pdata.me); Txt(F(my, "ScoreTitle"), L("score", "SCORE")); Txt(F(my, "Score"), (pdata.me.leader_info != null ? pdata.me.leader_info.score : 0).ToString()); Percentage(my, pdata.me.leader_info);
            }
            Debug.Log("[BBPC.WBLeaderboard] personal items=" + items.Length + " me=" + (pdata.me != null));
        }

        private IEnumerator LoadGuild()
        {
            var panel = Panel("Guild"); Loading(panel, true); string body = null;
            yield return Fetch(RecoveredReadContracts.WorldBossLeaderboardGuild, b => body = b);
            if (!alive) yield break; LbGEnv env = null; try { if (body != null) env = SongCatalog.Read<LbGEnv>(body); } catch (Exception e) { Debug.LogWarning("[BBPC.WBLeaderboard] clan ilegible: " + e.Message); }
            if (env == null || env.status != 1 || env.data == null) { Debug.LogWarning("[BBPC.WBLeaderboard] clan sin datos"); Loading(panel, false); yield break; }
            gdata = env.data; Loading(panel, false); SetUpdateTime(gdata.update_time, gdata.timezone);
            var items = gdata.items ?? new LbGuildRow[0]; Transform content; float h = Fit(panel, items.Length + 1, "GuildLeaderboardItem", out content);
            for (int i = 0; i <= items.Length; i++)
            {
                var go = BuildCell("GuildLeaderboardItem", content, i, h); var m = i < items.Length ? items[i] : null; bool has = m != null;
                var bs = F(go.transform, "BottomState"); var hp = F(go.transform, "HasPlayerState"); if (bs != null) bs.gameObject.SetActive(!has); if (hp != null) hp.gameObject.SetActive(has);
                if (!has) { Txt(bs != null ? F(bs, "Text") : null, L("world_boss_ranking_desc", "Score at least _$$_ points to enter the Rankings").Replace("_$$_", gdata.min_required_score.ToString())); continue; }
                Rank(hp, m.leader_info != null && m.leader_info.rank > 0 ? m.leader_info.rank : 1);
                Txt(F(go.transform, "Name"), m.guild_name); Txt(F(go.transform, "Level"), "lv." + m.guild_level); Txt(F(go.transform, "ScoreTitle"), L("score", "SCORE")); Txt(F(go.transform, "Score"), (m.leader_info != null ? m.leader_info.score : 0).ToString());
            }
            var my = F(panel, "My"); if (my != null)
            {
                var gb = F(my, "GuildButton"); var nm = F(my, "Normal"); bool has = gdata.me != null && !string.IsNullOrEmpty(gdata.me.guild_id);
                if (gb != null) { gb.gameObject.SetActive(!has); Txt(F(gb, "Text"), L("worldboss_leaderboard_get_clan_button", "Join a Clan")); RecoveredRenameDialog.Wire(gb.gameObject, () => Debug.Log("[BBPC.WBLeaderboard] GuildButton: SafeShowGuildDialog (dialogo de clan no portado aqui)")); }
                if (nm != null) nm.gameObject.SetActive(has);
                if (has && nm != null)
                {
                    var li = gdata.me.leader_info; Txt(F(nm, "Name"), gdata.me.guild_name); Txt(F(nm, "Level"), "lv." + gdata.me.guild_level); Txt(F(nm, "ScoreTitle"), L("score", "SCORE")); Txt(F(nm, "Score"), (li != null ? li.score : 0).ToString()); Percentage(nm, li);
                }
            }
            Debug.Log("[BBPC.WBLeaderboard] clan items=" + items.Length + " me=" + (gdata.me != null));
        }

        public static RecoveredWorldBossLeaderboard Current;
        public void SelectTabPublic(int t) { SelectTab(t); }
        // Diagnostico (driver wblbdump): Images activas de la primera celda con su sprite y rect en pantalla.
        public void Dump()
        {
            var cell = firstCell; if (cell == null) return;
            foreach (var g in cell.GetComponentsInChildren<Graphic>(false)) { var rt = g.rectTransform; var c = new Vector3[4]; rt.GetWorldCorners(c); var a = fe.PortraitCamera.WorldToScreenPoint(c[0]); var b = fe.PortraitCamera.WorldToScreenPoint(c[2]); var im = g as Image; Debug.Log("[BBPC.WBLeaderboard] dump " + g.transform.parent.name + "/" + g.name + " sprite=" + (im != null && im.sprite != null ? im.sprite.name : "-") + " color=" + g.color + " rect=" + a + ".." + b); }
        }

        public void Close() { alive = false; StopAllCoroutines(); foreach (var b in built) if (b != null) Destroy(b); RecoveredRenameDialog.Close(dlg); Destroy(gameObject); }
        private void OnDestroy() { alive = false; }
    }
}
