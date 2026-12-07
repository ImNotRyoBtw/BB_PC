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
        private RecoveredFrontend fe; private RecoveredUiData pack; private UcData anim; private readonly List<RecoveredUiTree> trees = new List<RecoveredUiTree>(); private Text timeText; private float t0; private Action onCancel;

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
            var ts = BuildCanvas("ScrollerCanvas", 149); var t10 = BuildCanvas("Canvas10", 150); var t30 = BuildCanvas("Canvas30", 160);
            foreach (var t in new[] { ts, t10, t30 }) if (anim != null && anim.animators != null) foreach (var a in anim.animators) { GameObject go; if (t.Objects.TryGetValue(a.owner, out go)) RecoveredUiClipPlayer.Attach(go, anim, a, pack); }
            var bg = ts.Find("BgImage"); if (bg != null) { var ri = bg.GetComponent<RawImage>() ?? bg.AddComponent<RawImage>(); ri.texture = Texture2D.whiteTexture; ri.color = Color.black; ri.raycastTarget = true; } // BgImage = RawImage negro a pantalla completa (typetree level7 ScrollerCanvas/BgImage: color 0,0,0,1; sin textura)
            // Start: enemyCell, nameInfo, whiteLight, songCell apagados (roleQueue y MatchStatus ya vienen apagados en el prefab)
            Off(ts, "EnemyCell"); Off(t30, "NameInfo"); Off(t30, "WhiteLight"); Off(t30, "MatchStatus"); Off(t10, "VSSongCell"); Off(t30, "GodInfoCell"); Off(t30, "MortalInfoCell");
            var cancel = t10.Find("CancelButton") ?? t30.Find("CancelButton"); var tt = t10.Find("TimeText") ?? t30.Find("TimeText"); if (tt != null) timeText = tt.GetComponent<Text>();
            if (cancel != null) { cancel.SetActive(true); if (cancel.TryGetComponent<Button>(out var b)) { b.interactable = true; b.onClick.RemoveAllListeners(); b.onClick.AddListener(Cancel); } } else Debug.LogWarning("[BBPC.VsMatching] CancelButton ausente");
            t0 = Time.unscaledTime; RecoveredSoundManager.StopBGM();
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
