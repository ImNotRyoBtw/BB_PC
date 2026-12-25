using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Escena WorldBossLoading = level17 de data.unity3d (WorldBossLoadingPresenter + PlayerInfoGroup/PlayerInfoCell de VersusBattle.Online.Scripts.WorldBoss.Loading + BossInfoComponent).
    // OJO: el pack b055f16c (level14/31) es BossFightLoading, NO este; aqui se usa b055f17a (level_to_pack.py level17 ScrollerCanvas Canvas10 Canvas30 + WinConditionLoading de sharedassets17.assets + anim.json de toda la jerarquia).
    // Ghidra: el Animator raiz "Loading" (parametro loadingStartHash) solo conmuta m_IsActive: estado Matching (ScrollerCanvas, IconParent, CancelObject, Aura) y estado Loading (clip 3,3 s: BossInfoCell 2,0 s,
    // VsObject 1,8 s, BG, PlayerInfo/Parent de cada celda a 2,1..2,9 s, WinConditions 2,0 s); aqui se reproducen las claves del clip tal cual (anim.json owner go23).
    // WorldBossLoadingPresenter.StartMatch: BossInfoComponent.RefreshUI(stage propio, boss), una WinConditionLoading por condicion (WinConditionModel.GetConditionText), loadEffect.SetBool(loadingStart).
    // PlayerInfoCell.RefreshUserData(model,isMe): sin user/rank_info apaga roleQueue/nameBox/rankEffect/rankImage/loadingIndicator/progress y desactiva los Graphic; con datos nombre (verde si es el propio), rango, roles.
    // SetSliderValue(v): progressBarParent activo y Progress.fillAmount = v/100. SetRoles: primer rol reescalado a referencedSize (113,52) con el factor del CanvasScaler.
    // NO portado: ScrollerCanvas (EnhancedScroller de tragaperras con RoleShowcaseGenerator/VSSlotController: queda RedLight/MatchLine sin casillas), MatchAudio, CancelMatch (POST), ReturnButton, fallo de carga.
    public sealed class RecoveredWorldBossLoading : MonoBehaviour
    {
        public const string Pack = "b055f17a1d2e3a4b5c6d7e8f9a0b1c2d";
        private const int OrderScroller = 140, Order10 = 150, Order30 = 160;
        private const float ReferencedSize = 113.52f; // PlayerInfoCell.referencedSize (typetree level17)
        private static readonly Color MyColor = new Color(0f, 1f, 0f, 1f), OthersColor = Color.white;

        private sealed class Cell
        {
            public Transform root, parent, nameBox, rankEffect, rankImage, queue, loading, indicator; public Image progress, parentImg, coverImg; public Text nameText; public bool has; public int pct = -1;
        }

        private RecoveredFrontend fe; private RecoveredUiData pack; private UcData anim; private RecoveredCoverCache covers; private RecoveredVsLoading helper;
        private readonly Dictionary<string, Transform> canvases = new Dictionary<string, Transform>(); private readonly List<RecoveredUiTree> trees = new List<RecoveredUiTree>();
        private readonly Cell[] cells = new Cell[9]; private Text matchTime; private float matchStart; private bool matching = true, alive = true;
        private WbPlayer[] players; private WbPlayer self; private WbBoss boss; private SongMetadata stage; private WbWinCondition[] conds;
        public bool LoadingShown { get; private set; }
        public Action OnReturn; // ReturnButton (aparece si StartMatchWithTimeout vence: AppConfig worldboss_load_duration, 120 s por defecto)

        public static RecoveredWorldBossLoading Show(RecoveredFrontend fe, WbPlayer[] players, WbPlayer self, WbBoss boss, SongMetadata stage, WbWinCondition[] conds)
        {
            var r = new GameObject("WorldBossLoading").AddComponent<RecoveredWorldBossLoading>(); r.transform.SetParent(fe.transform, false);
            try { r.Build(fe, players, self, boss, stage, conds); } catch (Exception e) { Debug.LogWarning("[BBPC.WBLoading] " + e); }
            return r;
        }

        private RecoveredUiTree BuildScene(string scene, int order, bool canvas)
        {
            var sc = Array.Find(pack.scenes, s => s.name == scene); if (sc == null) throw new InvalidOperationException("escena " + scene + " ausente");
            var tree = RecoveredUiBuilder.Build(pack, sc, fe.transform, fe.PortraitCamera); tree.Root.transform.SetParent(transform, false); trees.Add(tree);
            var cgo = tree.Find(scene); cgo.transform.SetParent(tree.Root.transform, false);
            if (!canvas) return tree;
            var cv = cgo.GetComponent<Canvas>(); cv.overrideSorting = true; cv.sortingOrder = order;
            var r = (RectTransform)cgo.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one; r.localPosition = new Vector3(r.localPosition.x, r.localPosition.y, 0f);
            canvases[scene] = cgo.transform; return tree;
        }

        private void Build(RecoveredFrontend frontend, WbPlayer[] pl, WbPlayer me, WbBoss b, SongMetadata st, WbWinCondition[] cd)
        {
            fe = frontend; players = pl; self = me; boss = b; stage = st; conds = cd; matchStart = Time.realtimeSinceStartup;
            pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = Pack }); if (pack == null) throw new InvalidOperationException(RecoveredUiPacks.LastError);
            anim = RecoveredUiAnim.Load(RecoveredUiPacks.FindDirectory(Pack));
            covers = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>(); covers.AllowRemote = Application.isPlaying;
            var t0 = BuildScene("ScrollerCanvas", OrderScroller, true); var t10 = BuildScene("Canvas10", Order10, true); var t30 = BuildScene("Canvas30", Order30, true);
            foreach (var t in new[] { t0, t10, t30 }) if (anim != null && anim.animators != null) foreach (var a in anim.animators) { GameObject go; if (t.Objects.TryGetValue(a.owner, out go)) RecoveredUiClipPlayer.Attach(go, anim, a, pack); }
            helper = RecoveredVsLoading.Helper(fe, transform, stage, Order10);
            ApplyClipActive("Matching", 99f); // estado inicial del Animator "Loading" (Matching)
            // PlayerInfoGroup: LoadingPlayerInfo 1..9 (Row 1..3) en orden = playerInfoCells[0..8]
            var pig = canvases["Canvas10"].Find("PlayerInfo/PlayerInfoGroup");
            for (int i = 0; i < 9; i++)
            {
                Transform root = null; foreach (Transform row in pig) { var c = row.Find("LoadingPlayerInfo " + (i + 1)); if (c != null) root = c; }
                if (root == null) continue;
                var c2 = new Cell { root = root, parent = root.Find("Parent") };
                c2.loading = root.Find("Parent/Loading"); c2.progress = root.Find("Parent/Loading/Progress") != null ? root.Find("Parent/Loading/Progress").GetComponent<Image>() : null;
                c2.queue = root.Find("Parent/BFCover/RoleQueue"); c2.indicator = root.Find("Parent/BFCover/LoadingIndicator"); c2.nameBox = root.Find("Parent/NameBoxComponent");
                c2.rankEffect = root.Find("Parent/Rank/RankEffectController"); c2.rankImage = root.Find("Parent/Rank/RankImageComponent");
                c2.parentImg = c2.parent != null ? c2.parent.GetComponent<Image>() : null; var bf = root.Find("Parent/BFCover"); c2.coverImg = bf != null ? bf.GetComponent<Image>() : null;
                var nt = root.Find("Parent/NameBoxComponent/NameParent/NameText"); c2.nameText = nt != null ? nt.GetComponent<Text>() : null;
                cells[i] = c2;
                if (c2.loading != null) c2.loading.gameObject.SetActive(false); // Awake: SetSliderValue(null)
            }
            var ct = canvases["Canvas30"].Find("CancelObject/TimeText"); matchTime = ct != null ? ct.GetComponent<Text>() : null;
            var cb = canvases["Canvas30"].Find("CancelObject/CancelButton"); if (cb != null && cb.TryGetComponent<Button>(out var cbb)) cbb.onClick.AddListener(() =>
            {
                // CancelMatch 0x2A5A044: SE_Tap, boton y su texto apagados, LoadingIndicator, WS 1034.
                Debug.Log("[BBPC.WBLoading] CancelMatch"); if (OnCancel == null) return; RecoveredSoundManager.PlayOneShot("SE_Tap"); cbb.enabled = false; var tx = cbb.GetComponentInChildren<Text>(true); if (tx != null) tx.gameObject.SetActive(false);
                var li = canvases["Canvas30"].Find("CancelObject/CancelButton/LoadingIndicator"); if (li != null) li.gameObject.SetActive(true); OnCancel();
            });
            // InitUI: BossInfoComponent vacio, ReturnButton apagado
            var bi = canvases["Canvas10"].Find("BossInfoCell"); if (bi != null) { var bic = bi.Find("BossIcon"); if (bic != null) bic.gameObject.SetActive(false); foreach (var n in new[] { "BossNameText", "SongNameText", "SingerNameText", "DifficultyText" }) { var x = bi.Find(n); if (x != null && x.TryGetComponent<Text>(out var tx)) tx.text = ""; } }
            var rb = canvases["Canvas30"].Find("ReturnButton"); if (rb != null) rb.gameObject.SetActive(false);
            for (int i = 0; i < 9; i++) if (cells[i] != null) Refresh(cells[i], i < players.Length ? players[i] : null);
            RecoveredSoundManager.StopBGM();
            if (RecoveredSoundManager.EffectOn) // MatchAudio (AudioSource en bucle con SE_Match_N / SE_Match segun la variante de ui_config)
            {
                var clip = Resources.Load<AudioClip>("RecoveredUiConfig/" + RecoveredUiConfig.Variant + "/se/" + (RecoveredUiConfig.Variant == "white" ? "SE_Match" : "SE_Match_N"));
                if (clip != null) { var a = gameObject.AddComponent<AudioSource>(); a.clip = clip; a.loop = true; a.playOnAwake = false; a.Play(); Debug.Log("[BBPC.WBLoading] MatchAudio " + clip.name); }
                else Debug.LogWarning("[BBPC.WBLoading] MatchAudio: clip no encontrado");
            }
            StartCoroutine(TimeoutReturn());
            Debug.Log("[BBPC.WBLoading] escena montada (Matching)");
        }

        public Action OnCancel; // cancelar la busqueda (solo partida real)
        // IN 1040: la sala que estaba buscando ya tiene jugadores, jefe y cancion.
        public void Fill(WbPlayer[] pl, WbPlayer me, WbBoss b, SongMetadata st, WbWinCondition[] cd)
        {
            players = pl; self = me; boss = b; stage = st; conds = cd; if (helper != null) Destroy(helper.gameObject); helper = RecoveredVsLoading.Helper(fe, transform, st, Order10);
            for (int i = 0; i < 9; i++) if (cells[i] != null) Refresh(cells[i], i < players.Length ? players[i] : null);
        }

        private IEnumerator TimeoutReturn()
        {
            yield return new WaitForSecondsRealtime(120f); if (!alive) yield break;
            var rb = canvases["Canvas30"].Find("ReturnButton"); if (rb == null) yield break; rb.gameObject.SetActive(true);
            if (rb.TryGetComponent<Button>(out var b)) { b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => { Debug.Log("[BBPC.WBLoading] ReturnButton"); if (OnReturn != null) OnReturn(); }); }
            Debug.LogWarning("[BBPC.WBLoading] StartMatch Timeout: ReturnButton activo");
        }

        // Aplica las claves m_IsActive de un clip del Animator raiz "Loading" (anim.json owner go23) hasta el instante t.
        private readonly HashSet<string> applied = new HashSet<string>();
        private void ApplyClipActive(string clipName, float t)
        {
            if (anim == null || anim.clips == null) return;
            foreach (var c in anim.clips)
            {
                if (c.name != clipName || c.owner != "go23" || c.tracks == null) continue;
                foreach (var tr in c.tracks)
                {
                    if (tr.prop != "m_IsActive" || tr.t == null) continue;
                    for (int k = 0; k < tr.t.Length; k++)
                    {
                        string id = clipName + "|" + tr.path + "|" + k; if (tr.t[k] > t || applied.Contains(id)) continue; applied.Add(id);
                        int sl = tr.path.IndexOf('/'); string cv = sl < 0 ? tr.path : tr.path.Substring(0, sl); Transform root; if (!canvases.TryGetValue(cv, out root)) continue;
                        var tg = sl < 0 ? root : root.Find(tr.path.Substring(sl + 1)); if (tg != null) tg.gameObject.SetActive(tr.v[k] > 0.5f);
                    }
                }
            }
        }

        // StartMatch: BossInfoComponent.RefreshUI + condiciones + loadingStart=true.
        public void BeginLoading()
        {
            if (LoadingShown) return; LoadingShown = true; matching = false;
            // Animator: al pasar a Loading, las propiedades que solo animaba Matching (PlayerInfo) vuelven al valor por defecto de la escena (activo)
            if (anim != null && anim.clips != null) foreach (var mc in anim.clips) if (mc.name == "Matching" && mc.owner == "go23" && mc.tracks != null) foreach (var mt in mc.tracks)
            {
                if (mt.prop != "m_IsActive") continue; bool inLoading = false;
                foreach (var lc in anim.clips) if (lc.name == "Loading" && lc.owner == "go23" && lc.tracks != null) foreach (var lt in lc.tracks) if (lt.path == mt.path) inLoading = true;
                if (inLoading) continue; int sl = mt.path.IndexOf('/'); Transform root; if (!canvases.TryGetValue(sl < 0 ? mt.path : mt.path.Substring(0, sl), out root)) continue;
                var tg = sl < 0 ? root : root.Find(mt.path.Substring(sl + 1)); if (tg != null) tg.gameObject.SetActive(true);
            }
            var bi = canvases["Canvas10"].Find("BossInfoCell"); Action<string, string> txt = (n, v) => { var c = bi != null ? bi.Find(n) : null; if (c != null && c.TryGetComponent<Text>(out var x)) x.text = v ?? ""; };
            txt("BossNameText", boss != null ? boss.title : ""); txt("SongNameText", stage != null ? stage.title : ""); txt("SingerNameText", stage != null ? stage.boss_name : ""); // StageMetaModel +0x30 titulo, +0xA8 BossName
            var icon = bi != null ? bi.Find("BossIcon") : null;
            if (icon != null && boss != null && boss.icon != null) { icon.gameObject.SetActive(true); var cb = icon.GetComponent<RecoveredCoverBinding>() ?? icon.gameObject.AddComponent<RecoveredCoverBinding>(); cb.fitBox = new Vector2(520f, 530f); if (icon.TryGetComponent<RawImage>(out var raw)) cb.Bind(covers, boss.icon, raw, null); } // referenceSize 520x530
            var d = bi != null ? bi.Find("DifficultyText") : null; if (d != null && d.TryGetComponent<Text>(out var dt) && stage != null) { d.gameObject.SetActive(true); RecoveredDifficultyStyles.ApplyLabel(dt, stage.CurrentDifficulty); }
            var wc = canvases["Canvas10"].Find("PlayerInfo/WinConditions");
            if (wc != null && conds != null) for (int i = 0; i < conds.Length; i++)
            {
                if (conds[i] == null) continue;
                var t = BuildScene("WinConditionLoading", 0, false); var go = t.Find("WinConditionLoading"); go.transform.SetParent(wc, false);
                var tx = go.GetComponentInChildren<Text>(true); if (tx != null) tx.text = RecoveredLocalization.Text("win_condition_type_" + conds[i].type, "").Replace("_$$_", conds[i].value.ToString());
                t.Root.SetActive(true);
            }
            StartCoroutine(LoadingClip());
            Debug.Log("[BBPC.WBLoading] loadingStart: boss=" + (boss != null ? boss.title : "?") + " cancion=" + (stage != null ? stage.title : "?") + " condiciones=" + (conds != null ? conds.Length : 0));
        }

        private IEnumerator LoadingClip() { float t0 = Time.realtimeSinceStartup; while (alive) { float e = Time.realtimeSinceStartup - t0; ApplyClipActive("Loading", e); if (e > 3.4f) break; yield return null; } }

        // PlayerInfoCell.RefreshUserData
        private void Refresh(Cell c, WbPlayer p)
        {
            var inner = p != null ? p.player : null; bool has = inner != null && inner.user != null && inner.rank_info != null; c.has = has;
            Action<Transform> on = t => { if (t != null) t.gameObject.SetActive(has); };
            on(c.queue); on(c.nameBox); on(c.rankEffect); on(c.rankImage); on(c.indicator); on(c.loading);
            if (c.parentImg != null) c.parentImg.enabled = has; if (c.coverImg != null) c.coverImg.enabled = has; if (c.nameText != null) c.nameText.enabled = has;
            if (!has) return;
            var u = inner.user; var rk = inner.rank_info; bool isMe = ReferenceEquals(p, self);
            string guild = u.guild != null ? u.guild.guild_name : null;
            RecoveredNameBox.Bind(c.nameBox, covers, u.name_box, u.screen_name, guild, false);
            if (c.nameText != null) c.nameText.color = isMe ? MyColor : OthersColor;
            RecoveredNameBox.ApplyRank(c.rankImage, rk.rank, rk.level, rk.rank_num);
            if (c.rankEffect != null && rk.rank > 0) { try { RecoveredParticleBuilder.ApplyRankEffect(c.rankEffect, rk.rank, 80f); } catch (Exception e) { Debug.LogWarning("[BBPC.WBLoading] RankEffect: " + e.Message); } }
            var bp = new RecoveredBattlePlayer { user = u, rank_info = rk };
            helper.StartCoroutine(RolesFlow(c, bp));
        }

        private IEnumerator RolesFlow(Cell c, RecoveredBattlePlayer bp)
        {
            yield return helper.LoadRoles(c.queue, RecoveredVsLoading.RolesOf(bp), null);
            if (!alive || c.queue == null) yield break;
            if (c.indicator != null) c.indicator.gameObject.SetActive(false); // SetRoles: loadingIndicator off
            yield return null; yield return null; FitRole(c);
        }

        // PlayerInfoCell.SetRoles: el primer rol se escala a referencedSize (en px de canvas) y se compensa la posicion con extents.y*(1-escala).
        private void FitRole(Cell c)
        {
            Transform group = null; foreach (Transform t in c.queue) if ((t.name == "Single" || t.name == "Couple" || t.name == "Triple") && t.gameObject.activeSelf) group = t;
            if (group == null || group.childCount == 0 || group.GetChild(0).childCount == 0) return;
            var slot0 = group.Find(group.name == "Single" ? "SingleMiddle" : group.name == "Couple" ? "CoupleLeft" : "TripleMiddle"); /* RoleQueue.roleList[0] = rol del primer slot (LoadRoles lo instancia primero) */ if (slot0 == null || slot0.childCount == 0) return; var actor = slot0.GetChild(0); if (actor.name.Contains("_ugoku") && actor.childCount > 0) actor = actor.GetChild(0);
            var srs = actor.GetComponentsInChildren<SpriteRenderer>(); if (srs.Length == 0) return;
            var bounds = srs[0].bounds; foreach (var sr in srs) bounds.Encapsulate(sr.bounds);
            var cam = fe.PortraitCamera; var cv = c.root.GetComponentInParent<Canvas>(); if (cam == null || cv == null) return;
            var a = cam.WorldToScreenPoint(bounds.center - bounds.extents); var b = cam.WorldToScreenPoint(bounds.center + bounds.extents);
            float size = Mathf.Max(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y)); if (size <= 0.01f) return;
            float s = cv.rootCanvas.scaleFactor * ReferencedSize / size;
            Debug.Log("[BBPC.WBLoading] FitRole " + c.root.name + " size=" + size + " canvasScale=" + cv.rootCanvas.scaleFactor + " s=" + s + " actor=" + actor.name + " scale=" + actor.localScale + " extents=" + bounds.extents);
            RecoveredWorldBossRoomEnd.ApplyFit(actor, s, bounds.extents.y);
        }

        // SetSliderValue(pct) del PlayerInfoGroup (idx = clave del diccionario = posicion en la lista del servidor)
        public void SetProgress(int idx, int pct)
        {
            if (idx < 0 || idx >= cells.Length || cells[idx] == null || !cells[idx].has || cells[idx].pct == pct) return; var c = cells[idx]; c.pct = pct;
            if (c.loading != null) c.loading.gameObject.SetActive(true); if (c.progress != null) c.progress.fillAmount = Mathf.Clamp(pct, 0, 100) / 100f;
        }

        private void Update()
        {
            if (!matching || matchTime == null) return; // Update: TimeSpan.FromMilliseconds(matchDuration + (ahora - matchTs)).ToString("mm:ss")
            matchTime.text = TimeSpan.FromSeconds(Time.realtimeSinceStartup - matchStart).ToString(@"mm\:ss");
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
