using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Pantalla de matching del 1v1 (escena VSLoading = level7 de data.unity3d; VSLoadingPresenter). Pack 9a4f7c21... (level_to_pack.py level7 ScrollerCanvas Canvas10 Canvas30 + level_anim.py fusionado).
    // Ghidra VSLoadingPresenter.Start: Tracker battle_mode/matching_page/enter; roleQueue, enemyCell, nameInfo, whiteLight y songCell apagados; CancelButton activo (clic: Tracker click_cancel + CancelMatch -> SendCancelMatchActionRequest);
    // Update: VSGameManager.matchTime += deltaTime y timeText = TimeSpan.FromSeconds(t).ToString("mm\\:ss") (solo con textChange).
    // NO portado: el slot scroller (VSSlotController/EnhancedScroller de roles al azar, ScrollerSnapped/SetMove/Miss), RelicPart, MatchAudio y el flujo de arena; las animaciones del pack (MatchLine/RedLight...) se reproducen tal cual.
    public sealed class RecoveredVsMatching : MonoBehaviour
    {
        public const string Pack = "9a4f7c21d3e84b05a6c1f2d9e7b30815";
        public static RecoveredVsMatching Current;
        private RecoveredFrontend fe; private RecoveredUiData pack; private UcData anim; private readonly List<RecoveredUiTree> trees = new List<RecoveredUiTree>(); private Text timeText; private float t0; private Action onCancel; private GameObject slotsRoot; private readonly List<RectTransform> cells = new List<RectTransform>(); private float slotStep;
        // Slot scroller (VSSlotController + VSSlotCellView + EnhancedScroller de 'Slots Scroller'): slotSprites del Presenter (16 roles), celdas de 256 con spacing 30 (scrollDirection horizontal), KeepUniformVelocityScroll = velocidad 1400 px/s
        // (0x44AF0000), Reload con indices al azar (UnityEngine.Random.Range) y en bucle. VSSlotCellView.SetData: sprite en 'Slot Image' (pivot abajo-centro) con alto 400 y ancho tex.w/tex.h*400; si el ancho pasa de 256 -> ancho 256 y alto 256/ancho*400.
        private static readonly string[] SlotNames = { "bf0_n_peekaboo__3", "bf_n_allgreen__0", "BF_N_amongusbf__0", "BF_N_aside__0", "bf_n_bluey", "bf_n_boyfriend2__1", "bf_n_boyfriend3__1", "bf_n_darkbf__0", "bf_n_mindgame_cover2", "bf_n_psychic", "bf_n_xdrip2__1", "boss0_n_catfight__6", "BOSS0_N_MySon", "impostor_red_kill__4", "metalsonic_giant_cover2", "takeover_finn_0__31" };
        private void BuildSlots()
        {
            if (slotsRoot == null) return; var sprites = new List<Sprite>();
            foreach (var n in SlotNames) { try { var f = System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/VsSlots/" + n + ".png"); var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false); if (tex.LoadImage(System.IO.File.ReadAllBytes(f))) sprites.Add(Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0f))); } catch (Exception e) { Debug.LogWarning("[BBPC.VsMatching] slot " + n + ": " + e.Message); } }
            if (sprites.Count == 0) return;
            var rt = (RectTransform)slotsRoot.transform; slotStep = 256f + 30f; int count = Mathf.CeilToInt(rt.rect.width / slotStep) + 3;
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject("SlotCell" + i, typeof(RectTransform)); var c = (RectTransform)go.transform; c.SetParent(rt, false); c.anchorMin = c.anchorMax = new Vector2(0f, 0f); c.pivot = new Vector2(0.5f, 0f); c.sizeDelta = new Vector2(256f, 0f); cells.Add(c);
                var imgGo = new GameObject("Slot Image", typeof(RectTransform), typeof(Image)); var ir = (RectTransform)imgGo.transform; ir.SetParent(c, false); ir.anchorMin = ir.anchorMax = new Vector2(0.5f, 0f); ir.pivot = new Vector2(0.5f, 0f); ir.anchoredPosition = Vector2.zero;
                var sp = sprites[UnityEngine.Random.Range(0, sprites.Count)]; var im = imgGo.GetComponent<Image>(); im.sprite = sp; im.raycastTarget = false;
                float w = (float)sp.texture.width / sp.texture.height * 400f, h = 400f; if (w > 256f) { h = 256f / w * 400f; w = 256f; } ir.sizeDelta = new Vector2(w, h);
                c.anchoredPosition = new Vector2(10f + 128f + i * slotStep, 0f);
            }
        }
        private void LateUpdate()
        {
            if (cells.Count == 0 || slotsRoot == null) return; float total = cells.Count * slotStep, dx = 1400f * Time.unscaledDeltaTime;
            foreach (var c in cells) { var p = c.anchoredPosition; p.x += dx; if (p.x > total - slotStep + 138f) p.x -= total; c.anchoredPosition = p; }
        }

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
            var ts = BuildCanvas("ScrollerCanvas", 155); var t10 = BuildCanvas("Canvas10", 160); var t30 = BuildCanvas("Canvas30", 170); // escena aparte en el original: tapa la pagina VS
            foreach (var t in new[] { ts, t10, t30 }) if (anim != null && anim.animators != null) foreach (var a in anim.animators) { GameObject go; if (t.Objects.TryGetValue(a.owner, out go)) RecoveredUiClipPlayer.Attach(go, anim, a, pack); }
            { // fondo negro: ScrollerCanvas/BgImage (RawImage 0,0,0,1 a pantalla completa) no se dibuja con el builder; canvas de camara propio y negro por debajo del resto (orden 150 < ScrollerCanvas 155)
                var go = new GameObject("BlackBackdrop", typeof(Canvas), typeof(UnityEngine.UI.CanvasScaler)); go.transform.SetParent(transform, false); var cv = go.GetComponent<Canvas>(); cv.renderMode = RenderMode.ScreenSpaceCamera; cv.worldCamera = fe.PortraitCamera; cv.planeDistance = 100f; cv.overrideSorting = true; cv.sortingOrder = 150;
                var im = new GameObject("Black", typeof(RectTransform), typeof(Image)); var r = (RectTransform)im.transform; r.SetParent(go.transform, false); r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; im.GetComponent<Image>().color = Color.black;
            }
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
        private void Update() { if (timeText != null) timeText.text = TimeSpan.FromSeconds(Time.unscaledTime - t0).ToString("mm\\:ss"); }
        private void Cancel()
        {
            RecoveredSoundManager.PlayOneShot("SE_Tap"); Debug.Log("[BBPC.VsMatching] Tracker battle_mode/matching_page/click_cancel");
            var cb = onCancel; Dispose(); if (cb != null) cb();
        }
    }
}
