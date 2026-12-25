using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // IN 1131 GameResult de WorldBoss (LOG_NET_v4:23909): event_detail{scores[],rewards[],point,result,likes[],condition_meet[],fever_hits[],fever_start_ts}.
    public sealed class WbScore { public int score, perfect, great, good, miss, rank; public string player_id; }
    public sealed class WbReward { public int type, diamond; public string[] args; public TvRewInner reward; } // reward = RewardModel anidado (type 12 -> {type:15 reliquia, quantity}; LOG_NET_udp_V4_2 #2435)
    public sealed class WbLike { public int delay; public string from, to; }
    public sealed class WbEnd { public WbScore[] scores; public WbReward[] rewards; public int point, result; public int? relics; public WbLike[] likes; public int[] condition_meet; public long fever_start_ts; }
    public sealed class WbEndPayload { public WbEnd event_detail; }
    public sealed class WbEndMsg { public int type; public string player_id; public WbEndPayload payload; }
    [Serializable] public sealed class WbExtra { public string[] bgSpritesForRank, iconSpritesForRank, friendButtonSprites; public string liked0, liked1; }

    // Escena WorldBossPlayRoomEnd = level18 de data.unity3d (WorldBossRoomEndPresenter) + prefabs de sharedassets18 (PlayerResultCell, WinConditionResult, WorldBossMissionDiamondCell) y
    // MissionDiamondCellRewards (sharedassets16). Pack b055f18a... (level_to_pack.py level18 Canvas + sharedassets18.assets + sharedassets16.assets; extra.json = sprites de los campos del script).
    // Ghidra (WorldBossRoomEndPresenter): Awake (Tracker, OK listener), Start = WinConditionSummary.Init(hasWon = Any(condition_meet == 1)), missionTransform apagado, RefreshScore (scores ordenados por rank -> una
    // PlayerResultCell por jugador en el Content del scroller), RefreshRewards (MergeModels + WorldBossMissionDiamondCell por recompensa), RefreshWinConditions (WinConditionResult por condicion), RefreshSongInfo
    // (VSSongCell), DealDummyLikes, ShowSceneTrans (ArenaTransition.Close) -> ShowResultEffect: missionTransform on, WinConditionAnimation (activa ResultSummary + marcas, 0,3 s), WinParticles si hasWon,
    // PlayerResultScrollerAnimation (de la ultima celda a la primera; las 3 primeras lentas). OK -> GoToNextGame (ArenaTransition).
    // NO portado: WinParticleEffect (ParticleSystems), likes de otros jugadores (LikeNotificationManager -> ToastMessageManager.ShowLiked, LikedToastMessage), OnPraising (emoticono por WS), FixSizedScrollerSlider, TryShowPassiveAD.
    public sealed class RecoveredWorldBossRoomEnd : MonoBehaviour
    {
        public const string Pack = "b055f18a1d2e3a4b5c6d7e8f9a0b1c2d";
        private static readonly bool UseMask = Environment.GetEnvironmentVariable("BBPC_WB_MASK") != "0"; // original: siempre VisibleInsideMask; BBPC_WB_MASK=0 la desactiva (diagnostico)
        private const int CanvasOrder = 150; private const float ReferencedSize = 108f; // PlayerResultCell.referencedSize
        private const float QuickInterval = 0.2f, QuickMove = 0.5f, SlowInterval = 0.5f, SlowMove = 0.5f; // PlayerResultScrollerAnimation (typetree level18)

        private RecoveredFrontend fe; private RecoveredUiData pack; private UcData anim; private RecoveredCoverCache covers; private RecoveredVsLoading helper; private WbExtra extra;
        private readonly List<RecoveredUiTree> trees = new List<RecoveredUiTree>(); private Transform root;
        private WbPlayer[] room; private WbPlayer self; private SongMetadata stage; private WbWinCondition[] conds; private WbEnd end; private bool hasWon, going, alive = true;
        private readonly List<Transform> markParents = new List<Transform>(); private readonly List<Transform> cells = new List<Transform>(); private Transform summary, missionContent, scrollContent; private ScrollRect scroll; private Transform animMask;
        private readonly List<Transform> queues = new List<Transform>(); private SpriteMask roleMask; private RectTransform maskRect; private Action onOk; private readonly List<Button> praise = new List<Button>();

        public static RecoveredWorldBossRoomEnd Show(RecoveredFrontend fe, WbPlayer[] room, WbPlayer self, SongMetadata stage, WbWinCondition[] conds, WbEnd end, Action onOk, bool deal = false)
        {
            var r = new GameObject("WorldBossRoomEnd").AddComponent<RecoveredWorldBossRoomEnd>(); r.transform.SetParent(fe.transform, false);
            try { r.Build(fe, room, self, stage, conds, end, onOk); if (deal) r.DealRewards(); } catch (Exception e) { Debug.LogWarning("[BBPC.WBEnd] " + e); }
            return r;
        }

        private GameObject BuildPrefab(string scene, Transform parent)
        {
            var sc = Array.Find(pack.scenes, s => s.name == scene); if (sc == null) throw new InvalidOperationException("escena " + scene + " ausente");
            var tree = RecoveredUiBuilder.Build(pack, sc, fe.transform, fe.PortraitCamera); tree.Root.transform.SetParent(transform, false); trees.Add(tree);
            var go = tree.Find(scene); go.transform.SetParent(parent, false);
            if (anim != null && anim.animators != null) foreach (var a in anim.animators) { GameObject g; if (tree.Objects.TryGetValue(a.owner, out g)) RecoveredUiClipPlayer.Attach(g, anim, a, pack); }
            return go;
        }

        private static Transform F(Transform t, string name) { if (t == null) return null; foreach (Transform c in t) { if (c.name == name) return c; var d = F(c, name); if (d != null) return d; } return null; }
        private Transform P(string path) { return root != null ? root.Find(path) : null; }
        private static void Txt(Transform t, string v) { if (t != null && t.TryGetComponent<Text>(out var x)) x.text = v ?? ""; }
        private Sprite Spr(string id) { return string.IsNullOrEmpty(id) ? null : RecoveredUiBuilder.Asset<Sprite>(pack, id); }

        private void Build(RecoveredFrontend frontend, WbPlayer[] pl, WbPlayer me, SongMetadata st, WbWinCondition[] cd, WbEnd e, Action ok)
        {
            fe = frontend; room = pl; self = me; stage = st; conds = cd; end = e; onOk = ok;
            pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = Pack }); if (pack == null) throw new InvalidOperationException(RecoveredUiPacks.LastError);
            string dir = RecoveredUiPacks.FindDirectory(Pack); anim = RecoveredUiAnim.Load(dir); extra = JsonUtility.FromJson<WbExtra>(System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "extra.json")));
            covers = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>(); covers.AllowRemote = Application.isPlaying;
            // escena (Canvas): los prefabs se instancian dentro
            var sc = Array.Find(pack.scenes, s => s.name == "Canvas"); var tree = RecoveredUiBuilder.Build(pack, sc, fe.transform, fe.PortraitCamera); tree.Root.transform.SetParent(transform, false); trees.Add(tree);
            if (anim != null && anim.animators != null) foreach (var a in anim.animators) { GameObject g; if (tree.Objects.TryGetValue(a.owner, out g)) RecoveredUiClipPlayer.Attach(g, anim, a, pack); }
            var cgo = tree.Find("Canvas"); cgo.transform.SetParent(tree.Root.transform, false); root = cgo.transform;
            var cv = cgo.GetComponent<Canvas>(); cv.overrideSorting = true; cv.sortingOrder = CanvasOrder;
            var r = (RectTransform)root; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one; r.localPosition = new Vector3(r.localPosition.x, r.localPosition.y, 0f);
            helper = RecoveredVsLoading.Helper(fe, transform, stage, CanvasOrder);
            // Awake: Tracker.V2_Send(battle_mode, world_boss_end, enter); Init: mask (BlackMask) activo hasta ShowSceneTrans
            Debug.Log("[BBPC.WBEnd] Tracker battle_mode/world_boss_end/enter");
            var mask = P("Content/BlackMask"); if (mask != null) mask.gameObject.SetActive(true);
            // Start: hasWon = condition_meet.Any(x == Meet)
            hasWon = false; if (end.condition_meet != null) foreach (var c in end.condition_meet) if (c == 1) hasWon = true;
            var sum = P("Content/FightResultPart/ResultSummary"); summary = sum; var clr = sum != null ? sum.Find("Clear") : null; var fail = sum != null ? sum.Find("FailI") : null;
            if (clr != null) clr.gameObject.SetActive(hasWon); if (fail != null) fail.gameObject.SetActive(!hasWon); // WinConditionSummary.Init(hasCleared)
            missionContent = P("Content/Reward/Scroll View/Viewport/Content"); if (missionContent != null) missionContent.gameObject.SetActive(false);
            animMask = P("Content/Parent/AnimationMask");
            RefreshScore(); RefreshRewards(); RefreshWinConditions(); RefreshSongInfo();
            // Awake de WinConditionAnimation: toPerform (ResultSummary) apagado; Add(MarkParent) apaga cada marca
            if (summary != null) summary.gameObject.SetActive(false);
            var okb = P("Content/OKButton"); if (okb != null)
            {
                Txt(okb.Find("OKText"), RecoveredLocalization.Text("ok", "OK")); var li = okb.Find("LoadingIndicator"); if (li != null) li.gameObject.SetActive(false);
                if (okb.TryGetComponent<Button>(out var b)) { b.interactable = true; b.onClick.AddListener(OnOk); }
            }
            foreach (var n in new[] { "Content/Particals" }) { var t = P(n); if (t != null) foreach (Transform w in t) w.gameObject.SetActive(false); }
            DealDummyLikes(); RecoveredSoundManager.PlayBGM(); // Start 0x2A5F9F4
            Debug.Log("[BBPC.WBEnd] escena montada hasWon=" + hasWon + " celdas=" + cells.Count + " rewards=" + (end.rewards != null ? end.rewards.Length : 0));
        }

        // RefreshScore: scores ordenados por rank -> Instantiate(PlayerResultCell, Content) + Refresh(index, jugador, score, matchInfo, extraInfo, isSelf)
        private void RefreshScore()
        {
            var sv = P("Content/Parent/PlayerScrollView"); scroll = sv != null ? sv.GetComponent<ScrollRect>() : null; scrollContent = P("Content/Parent/PlayerScrollView/Viewport/Content");
            if (scrollContent == null || end.scores == null) return;
            var list = new List<WbScore>(end.scores); list.Sort((a, b) => a.rank.CompareTo(b.rank));
            string selfId = self != null && self.player != null && self.player.user != null ? self.player.user.player_id : null;
            for (int i = 0; i < list.Count; i++)
            {
                var sc = list[i]; WbPlayer pl = null; foreach (var p in room) if (p != null && p.player != null && p.player.user != null && p.player.user.player_id == sc.player_id) pl = p;
                var go = BuildPrefab("PlayerResultCell", scrollContent); cells.Add(go.transform); RefreshCell(go.transform, i, sc, pl, sc.player_id == selfId);
            }
            var cellH = cells.Count > 0 ? ((RectTransform)cells[0]).sizeDelta.y : 140f; var cr = (RectTransform)scrollContent; cr.sizeDelta = new Vector2(cr.sizeDelta.x, cellH * cells.Count); // PlayerResultScroller.Init: alto del Content = celdas * GetCellViewSize
            if (scroll != null) scroll.verticalNormalizedPosition = 0f; // DoAnimation: empieza abajo
            CreateMask();
        }

        // PlayerResultCell.Refresh
        private void RefreshCell(Transform c, int index, WbScore sc, WbPlayer pl, bool isSelf)
        {
            int r = sc.rank; int nIcon = extra.iconSpritesForRank != null ? extra.iconSpritesForRank.Length : 0; int nBg = extra.bgSpritesForRank != null ? extra.bgSpritesForRank.Length : 0;
            var bg = c.Find("Parent"); if (bg != null && bg.TryGetComponent<Image>(out var bgi) && nBg > 0) bgi.sprite = Spr(extra.bgSpritesForRank[Mathf.Clamp(r - 1, 0, nBg - 1)]);
            var ri = F(c, "RankImage"); var rt = F(c, "RankText"); bool icon = r - 1 < nIcon;
            if (ri != null) { if (icon && ri.TryGetComponent<Image>(out var rii)) rii.sprite = Spr(extra.iconSpritesForRank[Mathf.Clamp(r - 1, 0, nIcon - 1)]); ri.gameObject.SetActive(icon); }
            if (rt != null) { Txt(rt, r.ToString()); rt.gameObject.SetActive(!icon); }
            var pr = F(c, "Praise"); var you = F(c, "You"); if (pr != null) pr.gameObject.SetActive(!isSelf); if (you != null) you.gameObject.SetActive(isSelf);
            if (pr != null && pr.TryGetComponent<Button>(out var pb)) { SetLiked(pb, false); int idx = index; pb.onClick.AddListener(() => PraiseClicked(pb, idx, pl)); praise.Add(pb); }
            Txt(F(c, "ScoreText"), sc.score.ToString());
            if (pl == null || pl.player == null || pl.player.user == null) { Debug.LogWarning("[BBPC.WBEnd] celda " + index + ": jugador " + sc.player_id + " no esta en la sala"); return; }
            var u = pl.player.user; var rk = pl.player.rank_info; var nb = F(c, "NameBoxComponent"); string guild = u.guild != null ? u.guild.guild_name : null;
            RecoveredNameBox.Bind(nb, covers, u.name_box, u.screen_name, guild, false);
            var rank = F(c, "RankImageComponent"); var rEff = F(c, "RankEffectController");
            if (rk != null) { RecoveredNameBox.ApplyRank(rank, rk.rank, rk.level, rk.rank_num); if (rEff != null && rk.rank > 0) { try { RecoveredParticleBuilder.ApplyRankEffect(rEff, rk.rank, 80f); } catch (Exception e) { Debug.LogWarning("[BBPC.WBEnd] RankEffect: " + e.Message); } } }
            // FriendOrEmojiComponent.RefreshMode(isSelf, hasClicked=false, user, relation): propio = EmoticonComponent (no portado), otro = FriendButton con sprite segun relacion
            var foe = F(c, "FriendOrEmoji"); var emo = F(c, "EmoticonComponent"); var fb = F(c, "FriendButton"); if (emo != null) emo.gameObject.SetActive(false); if (fb != null) fb.gameObject.SetActive(false);
            if (!isSelf && fb != null)
            {
                fb.gameObject.SetActive(true); int rel = pl.player.relation; var img = fb.GetComponent<Image>(); var bt = fb.GetComponent<Button>();
                if (rel == 1) { if (bt != null) bt.enabled = false; if (img != null && extra.friendButtonSprites.Length > 0) img.sprite = Spr(extra.friendButtonSprites[0]); }
                else if (rel == 0) { if (bt != null) bt.enabled = true; if (img != null && extra.friendButtonSprites.Length > 1) img.sprite = Spr(extra.friendButtonSprites[1]); if (bt != null) bt.onClick.AddListener(() => { Debug.Log("[BBPC.WBEnd] AddFriend " + u.screen_name + " (solicitud no enviada en pruebas)"); if (img != null && extra.friendButtonSprites.Length > 2) img.sprite = Spr(extra.friendButtonSprites[2]); bt.enabled = false; }); }
            }
            var queue = F(c, "RoleQueue"); if (queue != null) queues.Add(queue);
            var bp = new RecoveredBattlePlayer { user = u, rank_info = rk }; helper.StartCoroutine(RolesFlow(queue, bp));
        }

        // SetLikedStatus: sprite likedButtonSprites[liked], interactable = !liked
        private void SetLiked(Button b, bool liked) { if (b.targetGraphic is Image im) im.sprite = Spr(liked ? extra.liked1 : extra.liked0); b.interactable = !liked; }
        // PraisingClicked: SE_Like_Tap + OnPraising (WorldBossRoomEndPresenter.OnPraising: Tracker click_like + emoticono al jugador por WS, no portado) + estado liked
        private void PraiseClicked(Button b, int idx, WbPlayer pl) { RecoveredSoundManager.PlayOneShot("SE_Like_Tap"); Debug.Log("[BBPC.WBEnd] Tracker click_like -> " + (pl != null && pl.player != null && pl.player.user != null ? pl.player.user.screen_name : "?") + " (emoticono WS no enviado)"); SetLiked(b, true); }

        private IEnumerator RolesFlow(Transform queue, RecoveredBattlePlayer bp)
        {
            if (queue == null) yield break;
            yield return helper.LoadRoles(queue, RecoveredVsLoading.RolesOf(bp), null);
            if (!alive || queue == null) yield break;
            ApplyMaskInteraction(queue); // PlayerResultCell.Refresh: maskInteraction = 1 (VisibleInsideMask) nada mas instanciar, antes de escalar (si no, el rol sin ajustar se pinta gigante y sin mascara)
            yield return null; yield return null; for (int w = 0; w < 36000 && alive && queue != null && !FitRole(queue, false); w++) yield return null; // las celdas bajas del scroll aparecen escaladas ~0 (tamano ~0,4 px): NO se fuerza (s=125 las dejaba gigantes al crecer la celda); se espera a una medida real
            ApplyMaskInteraction(queue);
            if (MaskDiag) Debug.Log("[BBPC.WBEnd] DIAG " + queue.parent.parent.name + " rolePos=" + FirstActorPos(queue) + " queueWorld=" + queue.position + " maskBounds=" + (roleMask != null ? roleMask.bounds.ToString() : "null"));
        }
        private static readonly bool MaskDiag = Environment.GetEnvironmentVariable("BBPC_WB_DIAG") == "1";
        private static Vector3 FirstActorPos(Transform q) { var sr = q.GetComponentInChildren<SpriteRenderer>(); return sr != null ? sr.bounds.center : Vector3.zero; }
        // La SpriteMask original no recortaba en el Player (SpriteRenderer VisibleInsideMask invisibles incluso dentro): se recorta con el shader BBPC/SpriteClip (mismo rectangulo que la mascara, coordenadas de mundo).
        private Material clipMat; private bool clipWarned;
        private void ApplyMaskInteraction(Transform queue)
        {
            if (!UseMask) return; if (clipMat == null) { var sh = Shader.Find("BBPC/SpriteClip"); if (sh == null) { if (!clipWarned) Debug.LogWarning("[BBPC.WBEnd] shader BBPC/SpriteClip no encontrado"); clipWarned = true; return; } clipMat = new Material(sh); }
            foreach (var sr in queue.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (sr.sharedMaterial == clipMat) continue; var sn = sr.sharedMaterial != null ? sr.sharedMaterial.shader.name : "";
                if (sn == "Sprites/Default") sr.sharedMaterial = clipMat; else if (!clipWarned) { clipWarned = true; Debug.LogWarning("[BBPC.WBEnd] rol con shader " + sn + ": sin recorte"); }
            }
        }

        // RoleQueue.NormalizeHeight(referencedSize = 108): igual que la pantalla de carga (escala = factor del canvas * 108 / tamano en px; signo de la compensacion sin verificar)
        private bool FitRole(Transform queue, bool force)
        {
            Transform group = null; foreach (Transform t in queue) if ((t.name == "Single" || t.name == "Couple" || t.name == "Triple") && t.gameObject.activeSelf) group = t;
            if (group == null || group.childCount == 0 || group.GetChild(0).childCount == 0) return false;
            var slot0 = group.Find(group.name == "Single" ? "SingleMiddle" : group.name == "Couple" ? "CoupleLeft" : "TripleMiddle"); /* RoleQueue.roleList[0] = rol del primer slot (LoadRoles lo instancia primero) */ if (slot0 == null || slot0.childCount == 0) return false; var actor = slot0.GetChild(0); if (actor.name.Contains("_ugoku") && actor.childCount > 0) actor = actor.GetChild(0);
            var srs = actor.GetComponentsInChildren<SpriteRenderer>(); if (srs.Length == 0) return false;
            var bounds = srs[0].bounds; foreach (var sr in srs) bounds.Encapsulate(sr.bounds);
            var cam = fe.PortraitCamera; var cv = queue.GetComponentInParent<Canvas>(); if (cam == null || cv == null) return false;
            var a = cam.WorldToScreenPoint(bounds.center - bounds.extents); var b = cam.WorldToScreenPoint(bounds.center + bounds.extents);
            float size = Mathf.Max(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y)); if (size < 10f && !force) return false; if (size <= 0.01f) return true; // un rol real mide decenas de px: menos = canvas aun sin escala
            float k = cv.rootCanvas.scaleFactor; var scl = queue.GetComponentInParent<CanvasScaler>(); if (scl != null) k = (1f - scl.matchWidthOrHeight) * (Screen.width / scl.referenceResolution.x) + scl.matchWidthOrHeight * (Screen.height / scl.referenceResolution.y); /* RoleQueue.NormalizeHeight: mezcla lineal con los campos del CanvasScaler */
            float s = k * ReferencedSize / size;
            Debug.Log("[BBPC.WBEnd] FitRole " + queue.parent.parent.name + " size=" + size + " canvasScale=" + cv.rootCanvas.scaleFactor + " s=" + s + " actor=" + actor.name + " scale=" + actor.localScale + " extents=" + bounds.extents + " cam=" + cam.name + " rect=" + cam.pixelRect + " screen=" + Screen.width + "x" + Screen.height + " nSR=" + srs.Length);
            var cvr = queue.parent as RectTransform; Vector3 cc = Vector3.zero; if (cvr != null) { var cr = new Vector3[4]; cvr.GetWorldCorners(cr); cc = (cr[0] + cr[2]) * 0.5f; }
            Debug.Log("[BBPC.WBEnd] FitPos " + queue.parent.parent.name + " slot=" + slot0.position + " actorPivot=" + actor.position + " boundsCenter=" + bounds.center + " coverCenter=" + cc + " queueScale=" + queue.lossyScale);
            ApplyFit(actor, s, bounds.extents.y);
            return true;
        }

        // RoleQueue.NormalizeHeight: localScale *= s y compensacion localPosition += parent.InverseTransformVector(down * extents.y * (1 - s)). El port anima la raiz del rol (RolePlayer/IdleReplay reescriben su escala),
        // asi que se aplica a un nodo intermedio (BBPC_Fit) entre el slot y el rol para que la animacion no lo deshaga.
        internal static void ApplyFit(Transform actor, float s, float extY)
        {
            var slot = actor.parent; var w = new GameObject("BBPC_Fit").transform; w.gameObject.layer = actor.gameObject.layer; w.SetParent(slot, false); actor.SetParent(w, true);
            w.localScale = Vector3.one * s; w.localPosition = slot.InverseTransformVector(Vector3.down * (extY * (1f - s)));
        }

        // SpriteMask "SpriteMask" (hijo de Content/Parent, sprite "Square" 256 px/256 ppu = 1 unidad) + RectTransformSpriteScaler.Control (LateUpdate, updateType 2):
        // escala local = (ancho/refParent.x * refSelf.x, alto/refParent.y * refSelf.y, media * refSelf.z) con las esquinas LOCALES del padre. Valores del typetree (level18 go23/mb234).
        private static readonly Vector2 RefParent = new Vector2(828f, 893.659912109375f); private static readonly Vector3 RefSelfPos = new Vector3(-18f, 0f, 0f), RefSelfSize = new Vector3(1760.001953125f, 880.0020141601562f, 880.0020141601562f);
        private void CreateMask()
        {
            var par = P("Content/Parent"); if (par == null) return; maskRect = (RectTransform)par;
            var go = new GameObject("SpriteMask", typeof(RectTransform)); go.layer = root.gameObject.layer; go.transform.SetParent(par, false); roleMask = go.AddComponent<SpriteMask>();
            var tex = Texture2D.whiteTexture; roleMask.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.width);
            var mr = (RectTransform)go.transform; mr.anchorMin = mr.anchorMax = new Vector2(0.5f, 0.5f); mr.sizeDelta = Vector2.one; mr.anchoredPosition = new Vector2(RefSelfPos.x, RefSelfPos.y);
        }
        private readonly Vector3[] maskCorners = new Vector3[4];
        private void LateUpdate()
        {
            if (UseMask) foreach (var q in queues) if (q != null) ApplyMaskInteraction(q); // los SpriteRenderer del rol se crean/activan con el tiempo (RolePlayer): cada frame, como si vinieran del prefab con maskInteraction ya puesto
            if (roleMask == null || maskRect == null) return; maskRect.GetLocalCorners(maskCorners);
            float kx = Mathf.Abs(maskCorners[2].x - maskCorners[1].x) / RefParent.x, ky = Mathf.Abs(maskCorners[1].y - maskCorners[0].y) / RefParent.y;
            roleMask.transform.localScale = new Vector3(kx * RefSelfSize.x, ky * RefSelfSize.y, (kx + ky) * 0.5f * RefSelfSize.z);
            if (clipMat != null) { var bb = roleMask.bounds; clipMat.SetVector("_ClipRect", new Vector4(bb.min.x, bb.min.y, bb.max.x, bb.max.y)); }
        }

        // RefreshRewards -> BossFightRewardModel.DealReward por cada recompensa (0x296F110 -> RewardHelper.DealReward): suma local de los diamantes (el servidor ya los dio; sin POST). Solo con partida real.
        private void DealRewards()
        {
            if (end.rewards == null || fe == null || fe.Services == null) return; var list = new List<RecoveredTaskReward>();
            foreach (var r in end.rewards) if (r != null && r.diamond > 0) list.Add(new RecoveredTaskReward { type = (int)RecoveredRewardType.Diamond, quantity = r.diamond });
            if (list.Count == 0) return; RecoveredDealReward.Apply(fe.Services, list); StartCoroutine(RecoveredDealReward.Reconcile(fe.Services)); Debug.Log("[BBPC.WBEnd] DealReward " + list.Count + " recompensas");
        }

        // RefreshRewards: MergeModels (agrupa por tipo+args) + WorldBossMissionDiamondCell.RefreshUI (titulo = GetText con app_config/dynamic world_boss_reward, RewardDisplay por RewardModel)
        private void RefreshRewards()
        {
            if (end.rewards == null || end.rewards.Length == 0 || missionContent == null) return;
            var merged = new List<WbReward>();
            foreach (var r in end.rewards) { WbReward m = null; foreach (var x in merged) if (x.type == r.type && string.Join(",", x.args ?? new string[0]) == string.Join(",", r.args ?? new string[0])) m = x; if (m != null) m.diamond += r.diamond; else merged.Add(new WbReward { type = r.type, diamond = r.diamond, args = r.args }); }
            foreach (var r in merged)
            {
                var cell = BuildPrefab("WorldBossMissionDiamondCell", missionContent); Txt(F(cell.transform, "MissionTitle"), RewardText(r));
                var rp = F(cell.transform, "RewardParent"); if (rp == null) continue;
                var rd = BuildPrefab("MissionDiamondCellRewards", rp);
                foreach (var n in new[] { "DiamondParent", "KeepsakeParent", "RelicParent" }) { var v = F(rd.transform, n); if (v != null) v.gameObject.SetActive(false); }
                var dp = F(rd.transform, "DiamondParent"); if (dp != null) { dp.gameObject.SetActive(true); Txt(F(dp, "NumText"), r.diamond.ToString()); } // RewardDisplay.views[Diamond]: QuantityPresenter muestra la cantidad
            }
            var rc = (RectTransform)missionContent; LayoutRebuilder.ForceRebuildLayoutImmediate(rc);
        }

        private string RewardText(WbReward r)
        {
            try
            {
                var cfg = fe.Services != null ? fe.Services.DynamicConfiguration : null; object o;
                if (cfg != null && cfg.Values.TryGetValue("world_boss_reward", out o)) { var d = o as Dictionary<string, object>; object e; if (d != null && d.TryGetValue(r.type.ToString(), out e)) { var m = e as Dictionary<string, object>; object s;
                    if (m != null && r.args != null && r.args.Length > 0 && m.TryGetValue("desc_with_args", out s)) { string t = s as string ?? ""; for (int i = 0; i < r.args.Length; i++) { int k = t.IndexOf("_$$_", StringComparison.Ordinal); if (k >= 0) t = t.Substring(0, k) + r.args[i] + t.Substring(k + 4); } return t; }
                    if (m != null && m.TryGetValue("desc_without_args", out s)) return s as string ?? ""; } }
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.WBEnd] world_boss_reward: " + e.Message); }
            Debug.LogWarning("[BBPC.WBEnd] sin texto world_boss_reward para tipo " + r.type); return "";
        }

        // RefreshWinConditions: WinConditionResult por condicion de WorldBossManager (+ GetConditionText); condition_meet[i] (1 = cumplida)
        private void RefreshWinConditions()
        {
            var parent = P("Content/FightResultPart/Conditions"); if (parent == null || conds == null) return;
            for (int i = 0; i < conds.Length; i++)
            {
                if (conds[i] == null) continue; var go = BuildPrefab("WinConditionResult", parent);
                int meet = end.condition_meet != null && i < end.condition_meet.Length ? end.condition_meet[i] : 0; var has = F(go.transform, "ClearMark"); var not = F(go.transform, "FailMark");
                if (has != null) has.gameObject.SetActive(meet == 1); if (not != null) not.gameObject.SetActive(meet == 0);
                Txt(F(go.transform, "ConditionText"), RecoveredLocalization.Text("win_condition_type_" + conds[i].type, "").Replace("_$$_", conds[i].value.ToString()));
                var mp = F(go.transform, "MarkParent"); if (mp != null) { mp.gameObject.SetActive(false); markParents.Add(mp); }
            }
        }

        // RefreshSongInfo: VSSongCell.RefreshData(stage propio)
        private void RefreshSongInfo()
        {
            var t = P("Content/FightResultPart/VSSongCell"); if (t == null || stage == null) return;
            Txt(t.Find("SongText"), stage.title); Txt(t.Find("ArtistText"), stage.artist);
            var d = t.Find("DifficultyText"); if (d != null && d.TryGetComponent<Text>(out var dt)) { d.gameObject.SetActive(true); RecoveredDifficultyStyles.ApplyLabel(dt, stage.CurrentDifficulty); }
            var bd = t.Find("BorderImage"); RecoveredDifficultyStyle ds;
            if (bd != null && bd.TryGetComponent<Image>(out var bi) && RecoveredDifficultyStyles.TryGet(stage.CurrentDifficulty, out ds)) { var spr = RecoveredUiBuilder.Asset<Sprite>(RecoveredDifficultyStyles.Data, ds.resourceId); if (spr != null) bi.sprite = spr; }
            var cover = t.Find("CoverIcon");
            if (cover != null && stage.cover != null && cover.TryGetComponent<RawImage>(out var raw)) { cover.gameObject.SetActive(true); var b = cover.GetComponent<RecoveredCoverBinding>() ?? cover.gameObject.AddComponent<RecoveredCoverBinding>(); b.Bind(covers, stage.cover, raw, null); }
        }

        // DealDummyLikes (Ghidra _DealDummyLike_d__20): por cada like {from,to,delay ms}: UniTask.Delay(delay) y LikeNotificationManager.ShowLikeDialogIfReady(from, to) -> ShowLikeDialog:
        // SE_Like_Tap si yo no soy el emisor y ToastMessageManager.ShowLiked(infoFrom, infoTo). Solo se muestra si ambos jugadores estan en la sala.
        private void DealDummyLikes()
        {
            if (end.likes == null) return; foreach (var l in end.likes) if (l != null) StartCoroutine(LikeAfter(l));
        }
        private IEnumerator LikeAfter(WbLike l)
        {
            yield return new WaitForSecondsRealtime(Mathf.Max(0, l.delay) / 1000f); if (!alive) yield break;
            WbPlayer a = null, b = null; foreach (var p in room) if (p != null && p.player != null && p.player.user != null) { if (p.player.user.player_id == l.from) a = p; if (p.player.user.player_id == l.to) b = p; }
            if (a == null || b == null) yield break;
            string selfId = self != null && self.player != null && self.player.user != null ? self.player.user.player_id : null;
            if (selfId != l.from) RecoveredSoundManager.PlayOneShot("SE_Like_Tap");
            RecoveredToast.ShowLiked(fe, a.player.user, a.player.rank_info, b.player.user, b.player.rank_info);
        }

        // ShowSceneTrans -> (cierra ArenaTransition) -> ShowResultEffect
        public void PlayEffect() { var mask = P("Content/BlackMask"); if (mask != null) mask.gameObject.SetActive(false); StartCoroutine(ShowResultEffect()); }

        private IEnumerator ShowResultEffect()
        {
            if (missionContent != null) missionContent.gameObject.SetActive(true);
            // WinConditionAnimation.DoAnimation: activa ResultSummary + MarkParents, espera 0,3 s
            if (summary != null) summary.gameObject.SetActive(true); foreach (var m in markParents) if (m != null) m.gameObject.SetActive(true);
            yield return new WaitForSecondsRealtime(0.3f);
            if (hasWon) { StartCoroutine(WinParticles()); }
            // PlayerResultScrollerAnimation.DoAnimation
            if (animMask != null) animMask.gameObject.SetActive(true);
            int n = cells.Count; var crt = new List<RectTransform>(); foreach (var c in cells) crt.Add((RectTransform)c.Find("Parent"));
            var origX = new float[n]; for (int i = 0; i < n; i++) { origX[i] = crt[i].anchoredPosition.x; crt[i].gameObject.SetActive(false); } // PlayerResultCellAnimation.Start: Parent apagado
            for (int i = n - 1; i >= 0 && alive; i--)
            {
                bool slow = i < 3; float interval = slow ? SlowInterval : QuickInterval, move = slow ? SlowMove : QuickMove;
                yield return EnsureInRange(i, interval);
                StartCoroutine(CellIn(crt[i], origX[i], move)); yield return new WaitForSecondsRealtime(interval);
            }
            if (animMask != null) animMask.gameObject.SetActive(false);
            Debug.Log("[BBPC.WBEnd] animacion de resultados terminada");
        }

        // PlayerResultCellAnimation.DoAnimation(moveTs): Parent activo, x += referenceScreenX (1536) -> DOAnchorPosX(original, moveTs)
        private IEnumerator CellIn(RectTransform rt, float x0, float dur)
        {
            rt.gameObject.SetActive(true); rt.anchoredPosition = new Vector2(x0 + 1536f, rt.anchoredPosition.y); float t = 0;
            while (t < dur && alive) { t += Time.unscaledDeltaTime; float k = Mathf.Clamp01(t / dur); k = 1f - (1f - k) * (1f - k); rt.anchoredPosition = new Vector2(Mathf.Lerp(x0 + 1536f, x0, k), rt.anchoredPosition.y); yield return null; } // DOTween Ease por defecto (OutQuad)
            if (alive) rt.anchoredPosition = new Vector2(x0, rt.anchoredPosition.y);
        }

        // PlayerResultScrollerAnimation.EnsureInRange(duration, index): desplaza el Content para que la celda quede dentro del viewport
        private IEnumerator EnsureInRange(int idx, float dur)
        {
            if (scroll == null || scroll.content == null || scroll.viewport == null) yield break;
            float h = ((RectTransform)cells[0]).sizeDelta.y, view = scroll.viewport.rect.height, y0 = scroll.content.anchoredPosition.y, y = y0;
            if (idx * h < y0) y = idx * h; else if ((idx + 1) * h > y0 + view) y = (idx + 1) * h - view;
            y = Mathf.Clamp(y, 0f, Mathf.Max(0f, scroll.content.rect.height - view)); if (Mathf.Abs(y - y0) < 0.5f) yield break;
            float t = 0; while (t < dur && alive) { t += Time.unscaledDeltaTime; scroll.content.anchoredPosition = new Vector2(scroll.content.anchoredPosition.x, Mathf.Lerp(y0, y, Mathf.Clamp01(t / dur))); yield return null; }
            scroll.content.anchoredPosition = new Vector2(scroll.content.anchoredPosition.x, y);
        }

        // WinParticleEffect.ShowWinParticles (Ghidra): apaga las 4, 0,5 s, SE_Win_Arena, 0,05 s, activa 1 (0,34 s), 2 (0,34 s), 3 (0,385 s), 4. Cada WinParticleN es un UIParticle (scale3D 120/120/120/240, typetree level18)
        // con LevelUpParticle (Glow/Clouds/Streamers). Se recrean con RecoveredParticleBuilder (set "win" = RankEffects/win.json). Streamers (RenderMode None, solo trail) no se hornean: sin trails.
        public void ReplayWin() { StartCoroutine(WinParticles()); } // solo diagnostico (driver wbfx)
        private IEnumerator WinParticles()
        {
            yield return new WaitForSecondsRealtime(0.5f);
            RecoveredSoundManager.PlayOneShot("SE_Win_Arena"); yield return new WaitForSecondsRealtime(0.05f);
            var host = P("Content/Particals"); float[] gap = { 0.34f, 0.34f, 0.385f, 0f };
            for (int i = 1; i <= 4 && alive; i++)
            {
                var par = host != null ? host.Find("WinParticle" + i) : null;
                if (par != null)
                {
                    foreach (Transform old in par) if (old.name.StartsWith("BBPC_WinFx")) Destroy(old.gameObject);
                    par.gameObject.SetActive(true);
                    foreach (Transform c in par) c.gameObject.SetActive(false);
                    var h = new GameObject("BBPC_WinFx" + i, typeof(RectTransform)); h.layer = par.gameObject.layer; h.transform.SetParent(par, false); var rt = (RectTransform)h.transform; rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f); rt.anchoredPosition = Vector2.zero; rt.sizeDelta = Vector2.zero; rt.localScale = Vector3.one;
                    try { h.AddComponent<RecoveredRankFx>().Build("win", null, i == 4 ? 240f : 120f); } catch (Exception e) { Debug.LogWarning("[BBPC.WBEnd] WinParticle" + i + ": " + e.Message); }
                }
                Debug.Log("[BBPC.WBEnd] WinParticle" + i); if (gap[i - 1] > 0) yield return new WaitForSecondsRealtime(gap[i - 1]);
            }
            yield return new WaitForSecondsRealtime(0.8f); // diagnostico de las particulas de victoria
            if (host != null) foreach (var fx in host.GetComponentsInChildren<RecoveredRankFx>(true)) Debug.Log("[BBPC.WBEnd] DIAGFX " + fx.Diag());
        }

        // OK (Awake b__15_0): Tracker click_OK + GoToNextGame (ArenaTransition; no repite)
        private void OnOk()
        {
            if (going) return; going = true; RecoveredSoundManager.PlayOneShot("SE_Tap"); /* _Awake_b__15_0 0x2A60F54 */ Debug.Log("[BBPC.WBEnd] Tracker battle_mode/world_boss_end/click_OK -> GoToNextGame");
            RecoveredArenaTransition.Play(fe, fe.transform, () => { var f = onOk; onOk = null; if (f != null) f(); });
        }

        public void Dispose()
        {
            alive = false; StopAllCoroutines();
            foreach (var t in trees) if (t != null && t.Root != null) Destroy(t.Root);
            if (helper != null) Destroy(helper.gameObject);
            Destroy(gameObject);
        }
    }
}
