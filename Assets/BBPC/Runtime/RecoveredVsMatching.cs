using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Pantalla de matching del 1v1 (escena VSLoading = level7 de data.unity3d; VSLoadingPresenter). Pack 9a4f7c21... (level_to_pack.py level7 ScrollerCanvas Canvas10 Canvas30 + level_anim.py fusionado).
    // Ghidra VSLoadingPresenter.Start: Tracker battle_mode/matching_page/enter; roleQueue, enemyCell, nameInfo, whiteLight y songCell apagados; CancelButton activo (clic: Tracker click_cancel + CancelMatch -> SendCancelMatchActionRequest);
    // Update: VSGameManager.matchTime += deltaTime y timeText = TimeSpan.FromSeconds(t).ToString("mm\\:ss") (solo con textChange).
    // Portado: slot scroller (BuildSlots/BeginSnap), MatchAudio, Miss, EnemyCell con los roles del rival. NO portado: RelicPart y el flujo de arena (sin evidencia); las animaciones del pack (MatchLine/RedLight...) se reproducen tal cual.
    public interface IVsLoadView { void SetOwnProgress(int pct); void SetRivalProgress(int pct); void OwnLoaded(); void Dispose(); }

    public sealed class RecoveredVsMatching : MonoBehaviour, IVsLoadView
    {
        public const string Pack = "9a4f7c21d3e84b05a6c1f2d9e7b30815";
        public static RecoveredVsMatching Current;
        private RecoveredFrontend fe; private RecoveredUiData pack; private UcData anim; private readonly List<RecoveredUiTree> trees = new List<RecoveredUiTree>(); private RecoveredUiTree tsT, t10T, t30T; private Text timeText; private float t0; private Action onCancel; private GameObject slotsRoot; private readonly List<RectTransform> cells = new List<RectTransform>(); private float slotStep; private float snapRemaining = -1f; private bool snapped; private int randomPos; private float slotWidth;
        // Slot scroller (VSSlotController + VSSlotCellView + EnhancedScroller de 'Slots Scroller'): slotSprites del Presenter (16 roles), celdas de 256 con spacing 30 (scrollDirection horizontal), KeepUniformVelocityScroll = velocidad 1400 px/s
        // (0x44AF0000), Reload con indices al azar (UnityEngine.Random.Range) y en bucle. VSSlotCellView.SetData: sprite en 'Slot Image' (pivot abajo-centro) con alto 400 y ancho tex.w/tex.h*400; si el ancho pasa de 256 -> ancho 256 y alto 256/ancho*400.
        private static readonly string[] SlotNames = { "bf0_n_peekaboo__3", "bf_n_allgreen__0", "BF_N_amongusbf__0", "BF_N_aside__0", "bf_n_bluey", "bf_n_boyfriend2__1", "bf_n_boyfriend3__1", "bf_n_darkbf__0", "bf_n_mindgame_cover2", "bf_n_psychic", "bf_n_xdrip2__1", "boss0_n_catfight__6", "BOSS0_N_MySon", "impostor_red_kill__4", "metalsonic_giant_cover2", "takeover_finn_0__31" };
        private void BuildSlots()
        {
            if (slotsRoot == null) return; var sprites = new List<Sprite>();
            foreach (var n in SlotNames) { try { var f = System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/VsSlots/" + n + ".png"); var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false); if (tex.LoadImage(System.IO.File.ReadAllBytes(f))) sprites.Add(Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0f))); } catch (Exception e) { Debug.LogWarning("[BBPC.VsMatching] slot " + n + ": " + e.Message); } }
            if (sprites.Count == 0) return;
            var rt = (RectTransform)slotsRoot.transform; slotWidth = rt.rect.width; slotStep = 256f + 30f; int count = Mathf.CeilToInt(rt.rect.width / slotStep) + 3;
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject("SlotCell" + i, typeof(RectTransform)); var c = (RectTransform)go.transform; c.SetParent(rt, false); c.anchorMin = c.anchorMax = new Vector2(0f, 0f); c.pivot = new Vector2(0.5f, 0f); c.sizeDelta = new Vector2(256f, 0f); cells.Add(c);
                var imgGo = new GameObject("Slot Image", typeof(RectTransform), typeof(Image)); var ir = (RectTransform)imgGo.transform; ir.SetParent(c, false); ir.anchorMin = ir.anchorMax = new Vector2(0.5f, 0f); ir.pivot = new Vector2(0.5f, 0f); ir.anchoredPosition = Vector2.zero;
                var sp = sprites[UnityEngine.Random.Range(0, sprites.Count)]; var im = imgGo.GetComponent<Image>(); im.sprite = sp; im.raycastTarget = false;
                float w = (float)sp.texture.width / sp.texture.height * 400f, h = 400f; if (w > 256f) { h = 256f / w * 400f; w = 256f; } ir.sizeDelta = new Vector2(w, h);
                c.anchoredPosition = new Vector2(10f + 128f + i * slotStep, 0f);
            }
        }
        private bool scrolling = true;
        private void LateUpdate()
        {
            if (cells.Count == 0 || slotsRoot == null) return; float total = cells.Count * slotStep, dx = 1400f * Time.unscaledDeltaTime;
            if (!scrolling) return;
            if (snapRemaining >= 0f) { if (dx >= snapRemaining) { dx = snapRemaining; snapRemaining = -1f; snapped = true; scrolling = false; } else snapRemaining -= dx; }
            foreach (var c in cells) { var p = c.anchoredPosition; p.x += dx; if (p.x > total - slotStep + 138f) p.x -= total; c.anchoredPosition = p; }
        }
        // ScrollerSnapped sobre randomPos: tras 'finish' la tira sigue a velocidad uniforme hasta que la celda objetivo (indice randomPos, al azar) queda centrada; ahi SetDoNotNeedScroll
        private void BeginSnap()
        {
            if (cells.Count == 0) { snapped = true; scrolling = false; return; }
            randomPos = UnityEngine.Random.Range(0, cells.Count); float total = cells.Count * slotStep; float d = (slotWidth * 0.5f - cells[randomPos].anchoredPosition.x) % total; if (d < 0f) d += total; snapRemaining = d; if (snapRemaining < 1f) snapRemaining = total;
        }
        private void HideSnappedCell() { if (cells.Count > randomPos) foreach (Transform c in cells[randomPos]) c.gameObject.SetActive(false); } // ScrollerSnapped: slotImage y roleTransform OFF

        public static RecoveredVsMatching Show(RecoveredFrontend frontend, Action cancelled)
        {
            if (Current != null) return Current;
            var go = new GameObject("VsMatching"); go.transform.SetParent(frontend.transform, false);
            var r = go.AddComponent<RecoveredVsMatching>(); Current = r;
            try { r.Build(frontend, cancelled); } catch (Exception e) { Debug.LogWarning("[BBPC.VsMatching] " + e); }
            return r;
        }
        public void Dispose() { if (Current == this) Current = null; Destroy(gameObject); }
        private void OnDestroy() { if (Current == this) Current = null; foreach (var t in trees) if (t != null && t.Root != null) Destroy(t.Root); }

        private RecoveredUiTree BuildCanvas(string scene, int order)
        {
            var sc = Array.Find(pack.scenes, s => s.name == scene); if (sc == null) throw new InvalidOperationException("escena " + scene + " ausente");
            var tree = RecoveredUiBuilder.Build(pack, sc, fe.transform, fe.PortraitCamera); tree.Root.transform.SetParent(transform, false);
            var cgo = tree.Find(scene); cgo.transform.SetParent(tree.Root.transform, false);
            var cv = cgo.GetComponent<Canvas>(); cv.overrideSorting = true; cv.sortingOrder = order;
            var r = (RectTransform)cgo.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one; r.localPosition = new Vector3(r.localPosition.x, r.localPosition.y, 0f);
            trees.Add(tree); return tree;
        }
        private static void Off(RecoveredUiTree t, string name) { var g = t.Find(name); if (g != null) g.SetActive(false); }

        private void Build(RecoveredFrontend frontend, Action cancelled)
        {
            fe = frontend; onCancel = cancelled;
            pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = Pack }); if (pack == null) throw new InvalidOperationException(RecoveredUiPacks.LastError);
            anim = RecoveredUiAnim.Load(RecoveredUiPacks.FindDirectory(Pack));
            var ts = BuildCanvas("ScrollerCanvas", 155); var t10 = BuildCanvas("Canvas10", 160); var t30 = BuildCanvas("Canvas30", 170); tsT = ts; t10T = t10; t30T = t30; // escena aparte en el original: tapa la pagina VS
            foreach (var t in new[] { ts, t10, t30 }) if (anim != null && anim.animators != null) foreach (var a in anim.animators) { GameObject go; if (t.Objects.TryGetValue(a.owner, out go)) RecoveredUiClipPlayer.Attach(go, anim, a, pack); }
            // Start: enemyCell, nameInfo, whiteLight, songCell apagados (roleQueue y MatchStatus ya vienen apagados en el prefab)
            Off(ts, "EnemyCell"); Off(t30, "NameInfo"); Off(t30, "WhiteLight"); Off(t30, "MatchStatus"); Off(t10, "VSSongCell"); Off(t30, "GodInfoCell"); Off(t30, "MortalInfoCell");
            var cancel = t10.Find("CancelButton") ?? t30.Find("CancelButton"); var tt = t10.Find("TimeText") ?? t30.Find("TimeText"); if (tt != null) timeText = tt.GetComponent<Text>();
            if (cancel != null) { cancel.SetActive(true); if (cancel.TryGetComponent<Button>(out var b)) { b.interactable = true; b.onClick.RemoveAllListeners(); b.onClick.AddListener(Cancel); } } else Debug.LogWarning("[BBPC.VsMatching] CancelButton ausente");
            slotsRoot = ts.Find("Slots Scroller"); BuildSlots();
            t0 = Time.unscaledTime; RecoveredSoundManager.StopBGM();
            if (RecoveredSoundManager.EffectOn) // MatchAudio.Awake: clip match de ui_config en bucle
            {
                var clip = Resources.Load<AudioClip>("RecoveredUiConfig/" + RecoveredUiConfig.Variant + "/se/" + (RecoveredUiConfig.Variant == "white" ? "SE_Match" : "SE_Match_N"));
                if (clip != null) { var a = gameObject.AddComponent<AudioSource>(); a.clip = clip; a.loop = true; a.playOnAwake = false; a.Play(); Debug.Log("[BBPC.VsMatching] MatchAudio " + clip.name); } else Debug.LogWarning("[BBPC.VsMatching] MatchAudio: clip no encontrado");
            }
            Debug.Log("[BBPC.VsMatching] Tracker battle_mode/matching_page/enter; pantalla montada (CancelButton=" + (cancel != null) + " TimeText=" + (timeText != null) + ")");
        }

        // ---- Revelacion del rival (VSLoadingPresenter.MatchGame/ScrollerSnapped/Miss/<ScrollerSnapped>b__58_0, Ghidra) dentro de la misma escena (level7): sin pasar por OnlineVSLoading (level10) ----
        // MatchGame: rellena RoleRankInfo izq/dcha (RefreshRankInfo/BoxData/LoadSelfPrefabs/SetAsBoyFriendText/RefreshIsYou, SetMirror solo en leftInfo; playType 2 -> propio a la izquierda) y VSSongCell.RefreshData; _MatchGame_b__54_0(delay): CancelButton se oculta tras delay ms (0 = ya).
        // ScrollerSnapped en la celda objetivo: SetDoNotNeedScroll, redBgImage ON, ChangeMatchStateToEnterVSPanel, Miss (0,8 s -> Red ON), DOSizeDelta(redBgImage, y=5802, 1,2 s), EnemyCell ON + Animator.Play(EnemyLeft si PlayType==1, si no EnemyRight);
        // OnComplete b__58_0: roleQueue ON, matchLine/scroller/redLightPart OFF, redLight.anchoredPosition=(0,80), whiteLight ON, nameInfo ON, redBgImage OFF, songCell ON, redObj OFF, Invoke LoadMatchAssets 1,2 s (sliders de carga).
        // El enemigo se monta con RoleQueue del rival (LoadRoles); el snap se hace sobre randomPos (BeginSnap). NO portado: RelicPart, arena, GodLoad1V1Panel.
        public bool Shown { get; private set; }
        private RecoveredVsLoading helper; private Transform infoL, infoR; private Slider selfSlider, rivalSlider; private RecoveredBattlePlayer me, rival; private SongMetadata stage; private bool selfLeft;
        public RecoveredVsMatching Reveal(RecoveredBattlePlayer self, RecoveredBattlePlayer rv, SongMetadata st, int delayMs)
        {
            if (me != null) return this; // RecoveredVsMatch ya la hizo al acabar el delay del 1210
            me = self; rival = rv; stage = st; selfLeft = me != null && me.play_type == 2; helper = RecoveredVsLoading.Helper(fe, transform, stage, 165);
            var ni = t30T.Find("NameInfo"); var infos = new List<Transform>(); if (ni != null) foreach (Transform c in ni.transform) if (c.name == "RoleRankInfo") infos.Add(c);
            if (infos.Count >= 2) { infos.Sort((a, b) => ((RectTransform)a).anchoredPosition.x.CompareTo(((RectTransform)b).anchoredPosition.x)); infoL = infos[0]; infoR = infos[1]; }
            // SortingGroup de RoleQueue en level7: 20 en los RoleRankInfo (entre Canvas10=10 y Canvas30=30) y 15 en EnemyCell. El pack no trae el orden (sortingGroup nulo) y desde cc2c82c UiBuilder crea el grupo con 0:
            // los roles quedaban detras de Canvas10. Aqui Canvas10=160 y Canvas30=170.
            SortQueue(infoL, 168); SortQueue(infoR, 168); SortQueue(tsT.Find("EnemyCell")?.transform, 165);
            if (infoL != null)
            {
                var selfInfo = selfLeft ? infoL : infoR; var rivalInfo = selfLeft ? infoR : infoL; selfSlider = SliderOf(selfInfo); rivalSlider = SliderOf(rivalInfo);
                helper.FillInfo(infoL, selfLeft ? me : rival, selfLeft, true); helper.FillInfo(infoR, selfLeft ? rival : me, !selfLeft, false);
                StartCoroutine(helper.LoadRoles(infoL.Find("RoleQueue"), RecoveredVsLoading.RolesOf(selfLeft ? me : rival), selfLeft ? infoL : null));
                StartCoroutine(helper.LoadRoles(infoR.Find("RoleQueue"), RecoveredVsLoading.RolesOf(selfLeft ? rival : me), selfLeft ? null : infoR));
                var q = infoL.Find("RoleQueue"); if (q != null) foreach (var n in new[] { "Single", "Couple", "Triple" }) { var t = q.Find(n); if (t != null) t.localScale = new Vector3(-1f, 1f, 1f); } // SetMirror solo en leftInfo
            }
            SetSlider(selfSlider, 0); SetSlider(rivalSlider, 0); // MatchGame: las dos barras salen a 0
            FillSong();
            StartCoroutine(HideCancel(delayMs)); StartCoroutine(RevealFlow());
            return this;
        }
        private static void SortQueue(Transform cell, int order) { var q = cell != null ? FindDeep(cell, "RoleQueue") : null; if (q == null) return; (q.GetComponent<UnityEngine.Rendering.SortingGroup>() ?? q.gameObject.AddComponent<UnityEngine.Rendering.SortingGroup>()).sortingOrder = order; }
        private static Slider SliderOf(Transform info) { var s = info != null ? info.Find("LoadingSlider") : null; return s != null ? s.GetComponent<Slider>() : null; }
        public void HideCancelButton() { StartCoroutine(HideCancel(0)); }
        private IEnumerator HideCancel(int delayMs) { if (delayMs > 0) yield return new WaitForSecondsRealtime(delayMs / 1000f); var c = t10T.Find("CancelButton") ?? t30T.Find("CancelButton"); if (c != null) c.SetActive(false); }
        private IEnumerator RevealFlow()
        {
            BeginSnap(); textFrozen = true; StartCoroutine(HideCancel(0)); while (!snapped) yield return null; HideSnappedCell(); // SetDoNotNeedScroll
            var red = t10T.Find("RedBgImg"); var redObj = t10T.Find("Red"); if (red != null) red.SetActive(true);
            Debug.Log("[BBPC.VsMatching] ScrollerSnapped: redBgImage ON, EnterVSPanel"); StartCoroutine(Miss(redObj));
            var ec = tsT.Find("EnemyCell"); if (ec != null) { ec.SetActive(true); var erq = FindDeep(ec.transform, "RoleQueue"); if (erq != null) { StartCoroutine(helper.LoadRoles(erq, RecoveredVsLoading.RolesOf(rival), null)); StartCoroutine(FreezeAnimators(erq)); } /* MatchGame: RoleQueue.RefreshAnimators(roleQueue, roles del rival) */ var pl = ec.GetComponent<RecoveredUiClipPlayer>(); if (pl != null) pl.PlayState(me != null && me.play_type == 1 ? "EnemyLeft" : "EnemyRight"); }
            if (red != null) { var rt = (RectTransform)red.transform; float y0 = rt.sizeDelta.y; for (float t = 0; t < 1.2f; t += Time.unscaledDeltaTime) { rt.sizeDelta = new Vector2(rt.sizeDelta.x, Mathf.Lerp(y0, 5802f, t / 1.2f)); yield return null; } rt.sizeDelta = new Vector2(rt.sizeDelta.x, 5802f); } else yield return new WaitForSecondsRealtime(1.2f);
            // <ScrollerSnapped>b__58_0
            var rq = ec != null ? FindDeep(ec.transform, "RoleQueue") : null; if (rq != null) rq.gameObject.SetActive(true);
            Off(tsT, "MatchLine"); Off(tsT, "Slots Scroller"); Off(t10T, "RedLightPart"); var rl = t10T.Find("RedLight"); if (rl != null) ((RectTransform)rl.transform).anchoredPosition = new Vector2(0f, 80f);
            var wl = t30T.Find("WhiteLight"); if (wl != null) wl.SetActive(true); var ni = t30T.Find("NameInfo"); if (ni != null) ni.SetActive(true); if (red != null) red.SetActive(false);
            var sc = t10T.Find("VSSongCell"); if (sc != null) { sc.SetActive(true); BindCover(); } if (redObj != null) redObj.SetActive(false);
            yield return new WaitForSecondsRealtime(1.2f); Shown = true; Debug.Log("[BBPC.VsMatching] reveal: LoadMatchAssets");
        }
        private static Transform FindDeep(Transform t, string n) { foreach (Transform c in t) { if (c.name == n) return c; var r = FindDeep(c, n); if (r != null) return r; } return null; }
        // MatchGame: enemyObject = Instantiate(rol del rival) + GameHelper.SetAnimatorEnable(obj, false): pose estatica
        private IEnumerator FreezeAnimators(Transform q) { yield return new WaitForSecondsRealtime(2f); if (q == null) yield break; foreach (var a in q.GetComponentsInChildren<Animator>(true)) a.enabled = false; }
        private IEnumerator Miss(GameObject redObj) { yield return new WaitForSecondsRealtime(0.8f); if (redObj != null) redObj.SetActive(true); }
        private void FillSong()
        {
            var sc = t10T.Find("VSSongCell"); if (sc == null || stage == null) return; var t = sc.transform;
            Action<string, string> txt = (n, v) => { var c = t.Find(n); if (c != null && c.TryGetComponent<Text>(out var x)) x.text = v ?? ""; };
            txt("SongText", stage.title); txt("ArtistText", stage.artist);
            var d = t.Find("DifficultyText"); if (d != null && d.TryGetComponent<Text>(out var dt)) { d.gameObject.SetActive(true); RecoveredDifficultyStyles.ApplyLabel(dt, stage.CurrentDifficulty); }
            var bd = t.Find("BorderImage"); RecoveredDifficultyStyle ds;
            if (bd != null && bd.TryGetComponent<Image>(out var bi) && RecoveredDifficultyStyles.TryGet(stage.CurrentDifficulty, out ds)) { var spr = RecoveredUiBuilder.Asset<Sprite>(RecoveredDifficultyStyles.Data, ds.resourceId); if (spr != null) bi.sprite = spr; }
        }
        private void BindCover()
        {
            var sc = t10T.Find("VSSongCell"); if (sc == null || stage == null || stage.cover == null) return; var cover = sc.transform.Find("CoverIcon"); if (cover == null) return;
            var covers = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>(); covers.AllowRemote = Application.isPlaying;
            var b = cover.GetComponent<RecoveredCoverBinding>() ?? cover.gameObject.AddComponent<RecoveredCoverBinding>(); cover.gameObject.SetActive(true);
            if (cover.TryGetComponent<RawImage>(out var ri)) b.Bind(covers, stage.cover, ri, null); else if (cover.TryGetComponent<Image>(out var ci)) b.BindSprite(covers, stage.cover, ci);
        }
        // LoadMatchAssets / LoadAssets: sliders de carga de los RoleRankInfo (SetSliderValue)
        public void SetOwnProgress(int pct) { SetSlider(selfSlider, pct); }
        public void SetRivalProgress(int pct) { SetSlider(rivalSlider, pct); }
        public void OwnLoaded() { }
        // _FakeRivalLoading_d__62 0x2745AA8: contra una repeticion la barra del rival se finge al entrar en LoadMatchAssets: cada Random(0,150) ms sube 5*Random(1..3) hasta 100. _LoadMatchAssets_b__3 0x2745804 no deja empezar antes de 100.
        public bool RivalReady { get { return rivalSlider == null || rivalSlider.value > 99f; } }
        public void StartFakeRival() { StartCoroutine(FakeRivalLoading()); }
        private IEnumerator FakeRivalLoading()
        {
            while (!Shown) yield return null; int p = 0;
            while (p < 100) { yield return new WaitForSecondsRealtime(UnityEngine.Random.Range(0, 150) / 1000f); p = Mathf.Min(100, p + 5 * UnityEngine.Random.Range(1, 4)); SetRivalProgress(p); }
        }
        private static void SetSlider(Slider s, int pct) { if (s == null) return; if (!s.gameObject.activeSelf) s.gameObject.SetActive(true); s.value = Mathf.Clamp(pct, 0, 100); }
        private bool textFrozen; // _Start_b__46_1 0x2744CC0: al llegar la ruleta a su sitio, Cancelar se apaga y textChange = 0 (el reloj se queda parado)
        private void Update() { if (timeText != null && !textFrozen) timeText.text = TimeSpan.FromSeconds(Time.unscaledTime - t0).ToString("mm\\:ss"); }
        private bool cancelSent;
        private void Cancel()
        {
            RecoveredSoundManager.PlayOneShot("SE_Tap"); Debug.Log("[BBPC.VsMatching] Tracker battle_mode/matching_page/click_cancel");
            if (cancelSent) return; cancelSent = true; if (onCancel != null) onCancel(); else Dispose(); // cb (RecoveredVsMatch.CancelNow) cierra la pantalla detras de la pagina rota
        }
    }
}
