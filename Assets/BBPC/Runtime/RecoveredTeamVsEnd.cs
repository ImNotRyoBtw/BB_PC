using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using TvRoom = BBPC.UnityRuntime.RecoveredTeamVsMatch.TvRoom;
using TvPlayer = BBPC.UnityRuntime.RecoveredTeamVsMatch.TvPlayer;

namespace BBPC.UnityRuntime
{
    // 1131 (TeamVS) de LOG_NET_udp_V4_2 #3834, sanitizado (Sim/teamvs_1131_in.json). Clases propias: no dependen de las de WorldBoss/BossFight (otro obrero las edita).
    public sealed class TvKeep { public string id; }
    public sealed class TvRewInner { public int type, quantity; public TvKeep keepsake; public TvRewInner convert_refer; }
    public sealed class TvEndScore { public int score, perfect, great, good, miss, rank; public string player_id; }
    public sealed class TvEndLike { public int delay; public string from, to; }
    public sealed class TvEndReward { public int type, diamond; public string[] args; public TvRewInner reward; }
    public sealed class TvEndDetail { public TvEndScore[] scores; public TvEndReward[] rewards; public int point, result; public int? relics; public TvEndLike[] likes; }
    public sealed class TvEndPayload { public TvEndDetail event_detail; }
    public sealed class TvEndMsg { public int type; public TvEndPayload payload; }

    // TeamVSRoomEndPresenter (prefab S28_TEAMVS_END_Remote del bundle android_S28_config_teamvs; pack 7e4a1b0c...93, UiPackWorker) + PlayerResultCell_Remote + TeamVSMissionDiamondCell.
    // Ghidra: Start -> Init(TeamBattleResultDisplay.Init(result, myFaction) sobre ResultSummary), RefreshScore (una PlayerResultCell por jugador en PlayerScrollView/Content), RefreshRewards (MergeModels por tipo+args ->
    // TeamVSMissionDiamondCell.GetText con app_config/dynamic team_vs_reward + RewardDisplay), RefreshSongInfo (VSSongCell), DealDummyLikes, ShowSceneTrans -> ShowResultEffect. OK -> GoToNextGame.
    // Resultado: key 0 = Lose / 2 = Win (TeamBattleResultDisplay.results typetree); texto = TeamVSUIHelper.GetLoseStr/GetWinStr = app_config/dynamic team_vs[season].lose/win con "_$$_" = nombre de la faccion.
    // Slider: RecoveredScrollerSlider (FixSizedScrollerSlider). NO portado: ShowSummonReward (reward tipo 12 como cartel), FixSizedScrollerSlider, TryShowPassiveAD,
    // emoticonos/amigos por WS, asamblado (useAssembled, faccion 0) del texto: se escribe la cadena completa en Parent/Text y se oculta "Text (1)" (sin verificar contra el original; la faccion 1 propia del log usa Text simple).
    public sealed class RecoveredTeamVsEnd : MonoBehaviour
    {
        public static string Pack { get { return RecoveredTeamVsSeason.EndPack; } } public static string Scene { get { return RecoveredTeamVsSeason.EndScene; } }
        public const string CellScene = "PlayerResultCell_Remote", MissionScene = "TeamVSMissionDiamondCell", RewardsPack = "b055f18a1d2e3a4b5c6d7e8f9a0b1c2d";
        private const float ReferencedSize = 108f; // PlayerResultCell.referencedSize (typetree)
        private const int Base = 1000;

        private RecoveredFrontend fe; private RecoveredUiData pack, rwPack; private UcData anim; private readonly List<Transform> cells = new List<Transform>(); private RecoveredCoverCache covers; private RecoveredVsLoading helper; private SongMetadata stage;
        private readonly List<RecoveredUiTree> trees = new List<RecoveredUiTree>(); private Transform top; private TvEndDetail end; private TvPlayer[] room; private string selfId; private int myFaction, season;
        private readonly List<Transform> queues = new List<Transform>(); private SpriteMask roleMask; private RectTransform maskRect; private readonly Vector3[] corners = new Vector3[4];
        private Material clipMat; private bool going, alive = true; private Action onOk; private ScrollRect scroll; private Transform content;

        public static RecoveredTeamVsEnd Show(RecoveredFrontend fe, TvPlayer[] room, string selfId, int myFaction, int season, SongMetadata stage, TvEndDetail end, Action onOk)
        {
            var r = new GameObject("BBPC.TeamVsEnd").AddComponent<RecoveredTeamVsEnd>(); r.transform.SetParent(fe.transform, false);
            try { r.Build(fe, room, selfId, myFaction, season, stage, end, onOk); } catch (Exception e) { Debug.LogWarning("[BBPC.TeamVsEnd] " + e); }
            return r;
        }

        private static Transform F(Transform t, string name) { if (t == null) return null; foreach (Transform c in t) { if (c.name == name) return c; var d = F(c, name); if (d != null) return d; } return null; }
        private static void Txt(Transform t, string v) { if (t != null && t.TryGetComponent<Text>(out var x)) x.text = v ?? ""; }
        private static void On(Transform t, bool on) { if (t != null) t.gameObject.SetActive(on); }
        private Transform P(string path) { return top != null ? top.Find(path) : null; }
        private Sprite Spr(string name) { if (pack == null || pack.assets == null) return null; foreach (var a in pack.assets) if (a.type == "Sprite" && a.name == name) return RecoveredUiBuilder.Asset<Sprite>(pack, a.id); return null; }

        private GameObject BuildPrefab(RecoveredUiData pk, string scene, Transform parent)
        {
            var sc = Array.Find(pk.scenes, s => s.name == scene); if (sc == null) throw new InvalidOperationException("escena " + scene + " ausente");
            var tree = RecoveredUiBuilder.Build(pk, sc, fe.transform, fe.PortraitCamera); tree.Root.transform.SetParent(transform, false); trees.Add(tree);
            if (pk == pack) RecoveredBossFight.AttachAnims(tree, anim, pack); var go = tree.Find(scene); go.transform.SetParent(parent, false); return go;
        }

        private void Build(RecoveredFrontend frontend, TvPlayer[] pl, string self, int faction, int seasonId, SongMetadata st, TvEndDetail e, Action ok)
        {
            fe = frontend; room = pl; selfId = self; myFaction = faction; season = seasonId; stage = st; end = e; onOk = ok;
            pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = Pack }); if (pack == null) throw new InvalidOperationException(RecoveredUiPacks.LastError);
            rwPack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RewardsPack });
            covers = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>(); covers.AllowRemote = Application.isPlaying;
            var sc = Array.Find(pack.scenes, s => s.name == Scene); var tree = RecoveredUiBuilder.Build(pack, sc, fe.transform, fe.PortraitCamera); tree.Root.transform.SetParent(transform, false); trees.Add(tree);
            anim = RecoveredUiAnim.Load(RecoveredUiPacks.FindDirectory(Pack)); RecoveredBossFight.AttachAnims(tree, anim, pack); /* Animators Result/WinLose/Omega/ball del prefab */
            var root = tree.Root; root.SetActive(true); root.transform.localScale = Vector3.one; RecoveredShopDialogs.Layer(root, Base); top = tree.Find(Scene).transform;
            foreach (var it in sc.objects) { GameObject g; if (it.canvas && it.canvasSettings != null && tree.Objects.TryGetValue(it.id, out g) && g != null && g.TryGetComponent<Canvas>(out var cv)) cv.sortingOrder = Base + it.canvasSettings.sortingOrder; }
            foreach (var sg in root.GetComponentsInChildren<SortingGroup>(true)) if (sg.transform.parent == null || sg.transform.parent.GetComponentInParent<SortingGroup>(true) == null) sg.sortingOrder += Base;
            helper = RecoveredVsLoading.Helper(fe, transform, stage, Base);
            RecoveredSoundManager.PlayBGM(); // TeamVSRoomEndPresenter.Start 0x2B60670
            Debug.Log("[BBPC.TeamVsEnd] Tracker battle_mode/team_vs_end/enter");
            On(P("Canvas/Content/BlackMask"), true);
            RefreshResult(); RefreshSongInfo(); RefreshScore(); RefreshRewards(); RecoveredRelicUsage.UpdateRelics(frontend, end.relics);
            On(P("Canvas/Content/Parent/AnimationMask"), true); // PlayerResultScrollerAnimation: tapa los toques hasta acabar la lista
            On(P("Canvas/Content/FightResultPart/ResultSummary"), false); On(P("Canvas/Content/Reward/Scroll View/Viewport/Content"), false); // WinConditionAnimation.Awake 0x2A6ABF8 y Start 0x2B60670: aparecen tras la lista
            foreach (var c in cells) On(c.Find("Parent"), false);
            var okb = P("Canvas/Content/OKButton"); if (okb != null)
            {
                Txt(okb.Find("OKText"), RecoveredLocalization.Text("ok", "OK")); On(okb.Find("LoadingIndicator"), false);
                if (okb.TryGetComponent<Button>(out var b)) { b.interactable = true; b.onClick.AddListener(OnOk); }
            }
            var pt = P("Canvas/Content/Particals"); if (pt != null) foreach (Transform w in pt) w.gameObject.SetActive(false);
            foreach (var l in end.likes ?? new TvEndLike[0]) if (l != null) StartCoroutine(LikeAfter(l));
            Debug.Log("[BBPC.TeamVsEnd] escena montada result=" + end.result + " faccion=" + myFaction + " scores=" + (end.scores != null ? end.scores.Length : 0) + " rewards=" + (end.rewards != null ? end.rewards.Length : 0));
        }

        // dynamic config team_vs[season]: win/lose/faction{0,1}{name,color}
        private Dictionary<string, object> TeamVs()
        {
            try { object o; var cfg = fe.Services != null ? fe.Services.DynamicConfiguration : null; if (cfg != null && cfg.Values.TryGetValue("team_vs", out o)) { var d = o as Dictionary<string, object>; object s; if (d != null && d.TryGetValue(season.ToString(), out s)) return s as Dictionary<string, object>; } }
            catch (Exception e) { Debug.LogWarning("[BBPC.TeamVsEnd] team_vs: " + e.Message); }
            return null;
        }
        private string FactionName(Dictionary<string, object> tv, int f) { try { var fd = tv["faction"] as Dictionary<string, object>; var one = fd[f.ToString()] as Dictionary<string, object>; return one["name"] as string; } catch { return ""; } }

        // TeamBattleResultDisplay.Init(result, myFaction): FactionResults[faction == myFaction].results[result] -> parent activo + texto (GetWinStr / GetLoseStr con el nombre de la faccion)
        private void RefreshResult()
        {
            var sum = P("Canvas/Content/FightResultPart/ResultSummary"); if (sum == null) return;
            foreach (var n in new[] { "FirstWin", "FirstLose", "SecondWin", "SecondLose" }) On(sum.Find(n), false);
            var tv = TeamVs(); bool win = end.result == 2 || end.result == 1; // TeamBattleResultDisplay.Init 0x2B6B38C: el empate (1) muestra el cartel de victoria; "Draw" del prefab es un objeto vacio
            var t = sum.Find((myFaction == 0 ? "First" : "Second") + (win ? "Win" : "Lose")); On(t, true); if (t == null || tv == null) { Debug.LogWarning("[BBPC.TeamVsEnd] sin team_vs en la config dinamica"); return; }
            object s; string tpl = tv.TryGetValue(win ? "win" : "lose", out s) ? s as string : ""; string str = (tpl ?? "").Replace("_$$_", FactionName(tv, myFaction));
            if (myFaction == 0) { var bg = t.Find("BG/Parent"); Txt(bg != null ? bg.Find("Text") : null, str); On(bg != null ? bg.Find("Text (1)") : null, false); }
            else Txt(t.Find("BG/Text"), str);
        }

        // VSSongCell.RefreshData (stage propio del 1040: titulo/artista/dificultad/borde/portada)
        private void RefreshSongInfo()
        {
            var t = P("Canvas/Content/FightResultPart/VSSongCell"); if (t == null || stage == null) return;
            Txt(t.Find("SongText"), stage.title); Txt(t.Find("ArtistText"), stage.artist);
            var d = t.Find("DifficultyText"); if (d != null && d.TryGetComponent<Text>(out var dt)) { d.gameObject.SetActive(true); RecoveredDifficultyStyles.ApplyLabel(dt, stage.CurrentDifficulty); }
            var bd = t.Find("BorderImage"); RecoveredDifficultyStyle ds;
            if (bd != null) { var an = bd.GetComponent<Animator>(); if (an != null) an.enabled = false; if (bd.TryGetComponent<Image>(out var bi) && RecoveredDifficultyStyles.TryGet(stage.CurrentDifficulty, out ds)) { var spr = RecoveredUiBuilder.Asset<Sprite>(RecoveredDifficultyStyles.Data, ds.resourceId); if (spr != null) bi.sprite = spr; } }
            var cover = t.Find("CoverIcon");
            if (cover != null && stage.cover != null && cover.TryGetComponent<RawImage>(out var raw)) { cover.gameObject.SetActive(true); var b = cover.GetComponent<RecoveredCoverBinding>() ?? cover.gameObject.AddComponent<RecoveredCoverBinding>(); b.Bind(covers, stage.cover, raw, null); }
        }

        private void RefreshScore()
        {
            var sv = P("Canvas/Content/Parent/PlayerScrollView"); scroll = sv != null ? sv.GetComponent<ScrollRect>() : null; content = P("Canvas/Content/Parent/PlayerScrollView/Viewport/Content");
            if (content == null || end.scores == null) return;
            var list = new List<TvEndScore>(end.scores); list.Sort((a, b) => a.rank.CompareTo(b.rank));
            for (int i = 0; i < list.Count; i++)
            {
                var sc = list[i]; TvPlayer pl = null; foreach (var p in room) if (p != null && p.player != null && p.player.user != null && p.player.user.player_id == sc.player_id) pl = p;
                var go = BuildPrefab(pack, CellScene, content); cells.Add(go.transform); RefreshCell(go.transform, i, sc, pl, sc.player_id == selfId);
            }
            var cellH = cells.Count > 0 ? ((RectTransform)cells[0]).sizeDelta.y : 140f; var cr = (RectTransform)content; cr.sizeDelta = new Vector2(cr.sizeDelta.x, cellH * cells.Count);
            if (scroll != null) scroll.verticalNormalizedPosition = 1f;
            // FixSizedScrollerSlider (componente de 'Parent' en el prefab): el Slider solo se ve si el contenido supera al viewport.
            var par = P("Canvas/Content/Parent"); var sl = par != null ? par.Find("Slider") : null; Slider slc;
            if (scroll != null && sl != null && sl.TryGetComponent<Slider>(out slc) && par.GetComponent<RecoveredScrollerSlider>() == null) par.gameObject.AddComponent<RecoveredScrollerSlider>().Init(scroll, slc);
            CreateMask();
        }

        // PlayerResultCell.Refresh: fondo/icono por rank (bgSpritesForRank 1d,2d,3d,pd; iconSpritesForRank 1,2,3), texto de rank desde el 4.o, faccion (FactionFirst/Second), YOU o Praise, score, nombre/rango/roles.
        private void RefreshCell(Transform c, int index, TvEndScore sc, TvPlayer pl, bool isSelf)
        {
            int r = sc.rank; string[] bgN = { "1d", "2d", "3d", "pd" }, icN = { "1", "2", "3" }; bool icon = r >= 1 && r <= 3;
            var bg = c.Find("Parent"); if (bg != null && bg.TryGetComponent<Image>(out var bgi)) { var s = Spr(bgN[Mathf.Clamp(r - 1, 0, 3)]); if (s != null) bgi.sprite = s; }
            var ri = F(c, "RankImage"); var rt = F(c, "RankText");
            if (ri != null) { if (icon && ri.TryGetComponent<Image>(out var rii)) { var s = Spr(icN[r - 1]); if (s != null) rii.sprite = s; } ri.gameObject.SetActive(icon); }
            if (rt != null) { Txt(rt, r.ToString()); rt.gameObject.SetActive(!icon); }
            var pr = F(c, "Praise"); var you = F(c, "You"); On(pr, !isSelf); On(you, isSelf);
            if (pr != null && pr.TryGetComponent<Button>(out var pb)) { SetLiked(pb, false); pb.onClick.AddListener(() => { RecoveredSoundManager.PlayOneShot("SE_Like_Tap"); Debug.Log("[BBPC.TeamVsEnd] Tracker click_like -> " + (pl != null && pl.player != null && pl.player.user != null ? pl.player.user.screen_name : "?") + " (emoticono WS no enviado)"); SetLiked(pb, true); }); }
            Txt(F(c, "ScoreText"), sc.score.ToString()); On(F(c, "CoinBgImage"), false);
            if (pl == null || pl.player == null || pl.player.user == null) { Debug.LogWarning("[BBPC.TeamVsEnd] celda " + index + ": jugador " + sc.player_id + " no esta en la sala"); return; }
            On(F(c, "CoinBgImage"), false); // RewardDisplay de la celda: sin recompensa por jugador en el 1131 (en la captura salia "0")
            var fi = F(c, "Icon"); if (fi != null && pl.team_vs != null) { On(fi.Find("FactionFirst"), pl.team_vs.faction == 0); On(fi.Find("FactionSecond"), pl.team_vs.faction != 0); }
            var u = pl.player.user; var rk = pl.player.rank_info; string guild = u.guild != null ? u.guild.guild_name : null;
            RecoveredNameBox.Bind(F(c, "NameBoxComponent"), covers, u.name_box, u.screen_name, guild, false);
            var rank = F(c, "RankImageComponent"); var rEff = F(c, "RankEffectController");
            if (rk != null) { RecoveredNameBox.ApplyRank(rank, rk.rank, rk.level, rk.rank_num); if (rEff != null && rk.rank > 0) { try { RecoveredParticleBuilder.ApplyRankEffect(rEff, rk.rank, 80f); } catch (Exception e) { Debug.LogWarning("[BBPC.TeamVsEnd] RankEffect: " + e.Message); } } }
            On(F(c, "FriendOrEmoji"), false); // boton amigo/emoji por WS: no portado
            var queue = F(c, "RoleQueue"); if (queue != null) queues.Add(queue);
            helper.StartCoroutine(RolesFlow(queue, new RecoveredBattlePlayer { user = u, rank_info = rk }));
        }

        private void SetLiked(Button b, bool liked) { if (b.targetGraphic is Image im) { var s = Spr(liked ? "yidianzan" : "dianzantubiao"); if (s != null) im.sprite = s; } b.interactable = !liked; }

        private IEnumerator RolesFlow(Transform queue, RecoveredBattlePlayer bp)
        {
            if (queue == null) yield break;
            var rl = RecoveredVsLoading.RolesOf(bp); if (rl.Count > 1) rl = rl.GetRange(0, 1); // solo el primer rol (assets cargados por LoadFirstPrefabs en la carga; la foto del END muestra uno por celda)
            yield return helper.LoadRoles(queue, rl, null);
            if (!alive || queue == null) yield break;
            ApplyClip(queue);
            yield return null; yield return null; for (int w = 0; w < 36000 && alive && queue != null && !FitRole(queue); w++) yield return null;
            ApplyClip(queue);
        }

        // La SpriteMask original no recorta de forma fiable en el Player: se recorta con el shader BBPC/SpriteClip (mismo rectangulo que la mascara; igual que el fin de WorldBoss).
        private void ApplyClip(Transform queue)
        {
            if (clipMat == null) { var sh = Shader.Find("BBPC/SpriteClip"); if (sh == null) return; clipMat = new Material(sh); }
            foreach (var sr in queue.GetComponentsInChildren<SpriteRenderer>(true)) { if (sr.sharedMaterial == clipMat) continue; var sn = sr.sharedMaterial != null ? sr.sharedMaterial.shader.name : ""; if (sn == "Sprites/Default") sr.sharedMaterial = clipMat; }
        }

        // PlayerInfoCell.SetRoles / RoleQueue.NormalizeHeight (referencedSize 108): escala solo el primer rol de la cola (igual que Loading); mezcla del CanvasScaler.
        private bool FitRole(Transform queue)
        {
            Transform group = null; foreach (Transform t in queue) if ((t.name == "Single" || t.name == "Couple" || t.name == "Triple") && t.gameObject.activeSelf) group = t;
            if (group == null || group.childCount == 0) return false;
            var slot0 = group.Find(group.name == "Single" ? "SingleMiddle" : group.name == "Couple" ? "CoupleLeft" : "TripleMiddle"); if (slot0 == null || slot0.childCount == 0) return false;
            var actor = slot0.GetChild(0); if (actor.name.Contains("_ugoku") && actor.childCount > 0) actor = actor.GetChild(0);
            var srs = actor.GetComponentsInChildren<SpriteRenderer>(); if (srs.Length == 0) return false;
            var bounds = srs[0].bounds; foreach (var sr in srs) bounds.Encapsulate(sr.bounds);
            var cam = fe.PortraitCamera; var cv = queue.GetComponentInParent<Canvas>(); if (cam == null || cv == null) return false;
            var a = cam.WorldToScreenPoint(bounds.center - bounds.extents); var b = cam.WorldToScreenPoint(bounds.center + bounds.extents);
            float size = Mathf.Max(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y)); if (size < 10f) return false;
            float k = cv.rootCanvas.scaleFactor; var scl = queue.GetComponentInParent<CanvasScaler>(); if (scl != null) k = (1f - scl.matchWidthOrHeight) * (Screen.width / scl.referenceResolution.x) + scl.matchWidthOrHeight * (Screen.height / scl.referenceResolution.y);
            RecoveredWorldBossRoomEnd.ApplyFit(actor, k * ReferencedSize / size, bounds.extents.y);
            return true;
        }

        // SpriteMask "SpriteMask" (sprite Square 1 ud) + RectTransformSpriteScaler.Control (referencedParentSize 828x893,66 / referencedSelfPos (-18,0) / referencedSelfSize 1760x880; typetree del END S28).
        private static readonly Vector2 RefParent = new Vector2(828f, 893.659912109375f); private static readonly Vector3 RefSelfPos = new Vector3(-18f, 0f, 0f), RefSelfSize = new Vector3(1760.001953125f, 880.0020141601562f, 880.0020141601562f);
        private void CreateMask()
        {
            var par = P("Canvas/Content/Parent"); if (par == null) return; maskRect = (RectTransform)par;
            var old = par.Find("SpriteMask"); if (old != null) Destroy(old.gameObject); // el del pack: SpriteMask+SpriteRenderer sin sprite escalado; se rehace como en WorldBoss
            var go = new GameObject("SpriteMask", typeof(RectTransform)); go.layer = top.gameObject.layer; go.transform.SetParent(par, false); roleMask = go.AddComponent<SpriteMask>();
            var tex = Texture2D.whiteTexture; roleMask.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.width);
            var mr = (RectTransform)go.transform; mr.anchorMin = mr.anchorMax = new Vector2(0.5f, 0.5f); mr.sizeDelta = Vector2.one; mr.anchoredPosition = new Vector2(RefSelfPos.x, RefSelfPos.y);
        }
        private void LateUpdate()
        {
            foreach (var q in queues) if (q != null) ApplyClip(q);
            if (roleMask == null || maskRect == null) return; maskRect.GetLocalCorners(corners);
            float kx = Mathf.Abs(corners[2].x - corners[1].x) / RefParent.x, ky = Mathf.Abs(corners[1].y - corners[0].y) / RefParent.y;
            roleMask.transform.localScale = new Vector3(kx * RefSelfSize.x, ky * RefSelfSize.y, (kx + ky) * 0.5f * RefSelfSize.z);
            if (clipMat != null) { var bb = roleMask.bounds; clipMat.SetVector("_ClipRect", new Vector4(bb.min.x, bb.min.y, bb.max.x, bb.max.y)); }
        }

        // RefreshRewards: MergeModels (tipo+args) -> TeamVSMissionDiamondCell (MissionTitle = GetText con dynamic team_vs_reward) + RewardDisplay por premio (diamante / coleccion / reliquia)
        private sealed class Item { public int kind; public int qty; public string id; } // kind 0 diamante, 1 coleccion, 2 reliquia
        private sealed class Row { public int type; public string[] args; public List<Item> items = new List<Item>(); }
        private void RefreshRewards()
        {
            var rc = P("Canvas/Content/Reward/Scroll View/Viewport/Content"); if (rc == null || end.rewards == null) return; var rows = new List<Row>();
            foreach (var r in end.rewards)
            {
                if (r == null) continue; string key = string.Join(",", r.args ?? new string[0]); Row row = null; foreach (var x in rows) if (x.type == r.type && string.Join(",", x.args ?? new string[0]) == key) row = x;
                if (row == null) { row = new Row { type = r.type, args = r.args }; rows.Add(row); }
                if (r.diamond > 0) AddItem(row, 0, r.diamond, null);
                var inn = r.reward; if (inn == null) continue;
                if (inn.type == 11 && inn.keepsake != null) AddItem(row, 1, Math.Max(1, inn.quantity), inn.keepsake.id);
                else if (inn.type == 1) AddItem(row, 0, inn.quantity, null);
                else if (inn.type == 15) AddItem(row, 2, inn.quantity, null);
                else Debug.LogWarning("[BBPC.TeamVsEnd] premio tipo " + inn.type + " no mostrado");
            }
            foreach (var row in rows)
            {
                var cell = BuildPrefab(pack, MissionScene, rc); Txt(F(cell.transform, "MissionTitle"), RewardText(row)); var rp = F(cell.transform, "RewardParent"); if (rp == null || rwPack == null) continue;
                foreach (var it in row.items)
                {
                    var rd = BuildPrefab(rwPack, "MissionDiamondCellRewards", rp); foreach (var n in new[] { "DiamondParent", "KeepsakeParent", "RelicParent" }) On(F(rd.transform, n), false);
                    var pn = it.kind == 0 ? "DiamondParent" : it.kind == 1 ? "KeepsakeParent" : "RelicParent"; var p = F(rd.transform, pn); if (p == null) continue; p.gameObject.SetActive(true); Txt(F(p, "NumText"), it.qty.ToString());
                    if (it.kind == 1) { var tex = Resources.Load<Texture2D>("Recovered606/Keepsake/" + it.id); var im = F(p, "Image"); if (tex != null && im != null && im.TryGetComponent<Image>(out var img)) img.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(.5f, .5f), 100f); else Debug.LogWarning("[BBPC.TeamVsEnd] sin icono de coleccion " + it.id); }
                }
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)rc);
        }
        private static void AddItem(Row row, int kind, int qty, string id) { row.items.Add(new Item { kind = kind, qty = qty, id = id }); }

        private string RewardText(Row r)
        {
            try
            {
                var cfg = fe.Services != null ? fe.Services.DynamicConfiguration : null; object o;
                if (cfg != null && cfg.Values.TryGetValue("team_vs_reward", out o)) { var d = o as Dictionary<string, object>; object e; if (d != null && d.TryGetValue(r.type.ToString(), out e)) { var m = e as Dictionary<string, object>; object s;
                    if (m != null && r.args != null && r.args.Length > 0 && m.TryGetValue("desc_with_args", out s)) { string t = s as string ?? ""; for (int i = 0; i < r.args.Length; i++) { int k = t.IndexOf("_$$_", StringComparison.Ordinal); if (k >= 0) t = t.Substring(0, k) + r.args[i] + t.Substring(k + 4); } return t; }
                    if (m != null && m.TryGetValue("desc_without_args", out s)) return s as string ?? ""; } }
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.TeamVsEnd] team_vs_reward: " + e.Message); }
            Debug.LogWarning("[BBPC.TeamVsEnd] sin texto team_vs_reward para tipo " + r.type); return "";
        }

        // DealDummyLike: SE_Like_Tap si yo no soy el emisor + toast "liked" tras delay ms
        private IEnumerator LikeAfter(TvEndLike l)
        {
            yield return new WaitForSecondsRealtime(Mathf.Max(0, l.delay) / 1000f); if (!alive) yield break;
            TvPlayer a = null, b = null; foreach (var p in room) if (p != null && p.player != null && p.player.user != null) { if (p.player.user.player_id == l.from) a = p; if (p.player.user.player_id == l.to) b = p; }
            if (a == null || b == null) yield break;
            if (selfId != l.from) RecoveredSoundManager.PlayOneShot("SE_Like_Tap");
            RecoveredToast.ShowLiked(fe, a.player.user, a.player.rank_info, b.player.user, b.player.rank_info);
        }

        public void PlayEffect() { On(P("Canvas/Content/BlackMask"), false); StartCoroutine(ShowResultEffect()); }

        // TeamVSRoomEndPresenter._ShowResultEffect_d__26 (0x2B63078): lista -> premios + cartel (0,3 s) -> particulas si result es 1 o 2 (hasWon, Start 0x2B60670)
        private IEnumerator ShowResultEffect()
        {
            yield return RecoveredResultList.Animate(this, scroll, cells, () => alive); if (!alive) yield break;
            On(P("Canvas/Content/Parent/AnimationMask"), false);
            On(P("Canvas/Content/Reward/Scroll View/Viewport/Content"), true); On(P("Canvas/Content/FightResultPart/ResultSummary"), true);
            Debug.Log("[BBPC.TeamVsEnd] lista terminada -> cartel y premios"); yield return new WaitForSecondsRealtime(0.3f);
            if (alive && (end.result == 1 || end.result == 2)) yield return RecoveredResultList.WinParticles(P("Canvas/Content/Particals"), () => alive);
        }

        private void OnOk()
        {
            if (going) return; going = true; RecoveredSoundManager.PlayOneShot("SE_Tap"); /* _Awake_b__14_0 0x2B61B1C */ Debug.Log("[BBPC.TeamVsEnd] Tracker battle_mode/team_vs_end/click_OK -> GoToNextGame");
            RecoveredArenaTransition.Play(fe, fe.transform, () => { var f = onOk; onOk = null; if (f != null) f(); });
        }

        public void Dispose()
        {
            alive = false; StopAllCoroutines();
            foreach (var t in trees) if (t != null && t.Root != null) Destroy(t.Root);
            if (helper != null) helper.Dispose();
            Destroy(gameObject);
        }
    }
}
