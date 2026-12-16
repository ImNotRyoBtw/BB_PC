using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Escena BeingSummonedRoom (level29 de data.unity3d; pack BeingSummonedPack = tools\uipack\level_to_pack.py level29 ... Parent + level_anim.py): pantalla "te estan invocando" tras aceptar la invitacion de Summon (PassiveStartState).
    // BeingSummonedPresenter (Ghidra 0x2B89D60 Start, _Start_b__5_0/1/2, ManualCancelAsync 0x2B8A634): StopBGM; startTs = server timestamp; CancelButton -> SE_Tap + ManualCancelAsync;
    // cada 1 s TimeText = TimeSpan(ahora - startTs).ToString(@"mm\:ss"). ManualCancelAsync: cancelClickObj (Text del boton) off + cancelWaitingObj (LoadingIndicator) on + boton deshabilitado,
    // SummonManager.ManualCancelCurrentState (OUT 976 PlayerSendCancelWaitingSummon) y si ok -> SceneHelper.ShowMainBattleTab(1) (pestana VS); si falla restaura los tres.
    // Sin red real: 976 queda en dry-run (sin captura del payload). Particulas del prefab: particles.json + ptextures del pack (tools/uipack/level_particles.py level29), las crea RecoveredStageParticles via RecoveredUiBuilder. NO portado: BeingSummonedState (errores -> ShowErrorAndReturnToTab).
    public sealed class RecoveredBeingSummoned : MonoBehaviour
    {
        public const string Pack = "7a1e0c1ed4f84b6a9e3d5c7b1f2a4d60";
        private static RecoveredBeingSummoned current;
        private RecoveredFrontend fe; private RecoveredUiTree tree; private Text timeText; private Button cancel; private GameObject waiting, click; private long startTs; private bool cancelling;

        public static RecoveredBeingSummoned Show(RecoveredFrontend fe)
        {
            if (current != null) return current;
            var go = new GameObject("BBPC.BeingSummoned"); go.transform.SetParent(fe.transform, false); var r = go.AddComponent<RecoveredBeingSummoned>();
            try { r.Build(fe); current = r; } catch (Exception e) { Debug.LogWarning("[BBPC.BeingSummoned] " + e); Destroy(go); return null; }
            return r;
        }

        private void Build(RecoveredFrontend frontend)
        {
            fe = frontend; var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = Pack }); if (pack == null) throw new InvalidOperationException(RecoveredUiPacks.LastError);
            var anim = RecoveredUiAnim.Load(RecoveredUiPacks.FindDirectory(Pack));
            tree = RecoveredUiBuilder.Build(pack, pack.scenes[0], fe.transform, fe.PortraitCamera); tree.Root.transform.SetParent(transform, false);
            foreach (var cn in new[] { "Canvas10", "Canvas30" })
            {
                var cgo = tree.Find(cn); if (cgo == null) continue; var cv = cgo.GetComponent<Canvas>(); int ord = cv.sortingOrder; cv.overrideSorting = true; cv.sortingOrder = 1000 + (cn == "Canvas10" ? 10 : 30);
                var r = (RectTransform)cgo.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one; r.localPosition = new Vector3(r.localPosition.x, r.localPosition.y, 0f);
            }
            foreach (var pr in tree.Root.GetComponentsInChildren<ParticleSystemRenderer>(true)) pr.sortingOrder += 1000; // particulas del prefab (particles.json) en la misma capa que sus sprites
            foreach (var sr in tree.Root.GetComponentsInChildren<SpriteRenderer>(true)) sr.sortingOrder += 1000; // entre BlackBackground (Canvas10) y la UI (Canvas30), como en la escena
            // La escena original usa Main Camera ortografica size 5 (1 unidad = 1/10 de la altura); el port renderiza en unidades UI (PortraitCamera size 896): el arte de sprites (shenzhaohuan) se escala por 896/5 para el mismo encuadre.
            var sz = tree.Find("shenzhaohuan"); if (sz != null && fe.PortraitCamera != null) { float k = fe.PortraitCamera.orthographicSize / 5f; sz.transform.localPosition *= k; sz.transform.localScale *= k; }
            if (Debug.isDebugBuild) { var cam = fe.PortraitCamera; Debug.Log("[BBPC.BeingSummoned] cam ortho=" + (cam != null ? cam.orthographic + " size=" + cam.orthographicSize + " mask=" + cam.cullingMask + " z=" + cam.transform.position.z : "null")); foreach (var sr in tree.Root.GetComponentsInChildren<SpriteRenderer>(true)) Debug.Log("[BBPC.BeingSummoned] SR " + sr.name + " pos=" + sr.transform.position + " lossy=" + sr.transform.lossyScale + " size=" + (sr.sprite != null ? sr.bounds.size.ToString() : "nosprite") + " layer=" + sr.gameObject.layer + " active=" + sr.gameObject.activeInHierarchy + " a=" + sr.color.a); }
            if (anim != null && anim.animators != null) foreach (var a in anim.animators) { GameObject go; if (tree.Objects.TryGetValue(a.owner, out go)) RecoveredUiClipPlayer.Attach(go, anim, a, pack); }
            var t = tree.Find("TimeText"); timeText = t != null ? t.GetComponent<Text>() : null; var b = tree.Find("CancelButton"); cancel = b != null ? b.GetComponent<Button>() : null;
            waiting = tree.Find("LoadingIndicator"); var tx = b != null ? b.transform.Find("Text") : null; click = tx != null ? tx.gameObject : null;
            RecoveredSoundManager.StopBGM(); long? now = fe.Services != null ? fe.Services.CurrentServerTimestamp : null; startTs = now ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (cancel != null) { cancel.transition = Selectable.Transition.None; cancel.onClick.RemoveAllListeners(); cancel.onClick.AddListener(OnCancel); }
            Tick(); StartCoroutine(Interval()); Debug.Log("[BBPC.BeingSummoned] pantalla abierta (BeingSummonedRoom)");
        }

        private IEnumerator Interval() { while (true) { yield return new WaitForSecondsRealtime(1f); Tick(); } }
        private void Tick()
        {
            long? s = fe != null && fe.Services != null ? fe.Services.CurrentServerTimestamp : null; long now = s ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (timeText != null) timeText.text = TimeSpan.FromMilliseconds(now - startTs).ToString(@"mm\:ss");
        }

        private void OnCancel()
        {
            RecoveredSoundManager.PlayOneShot("SE_Tap"); if (cancelling) return; cancelling = true;
            if (click != null) click.SetActive(false); if (waiting != null) waiting.SetActive(true); if (cancel != null) cancel.enabled = false;
            Debug.Log("[BBPC.BeingSummoned] DRY-RUN: OUT 976 PlayerSendCancelWaitingSummon no enviado (payload sin captura real)");
            StartCoroutine(Back());
        }
        private IEnumerator Back() { yield return new WaitForSecondsRealtime(0.5f); if (fe != null && fe.Navigation != null) fe.Navigation.Select(MainPage.Versus); Close(); }

        public void Close() { if (tree != null && tree.Root != null) Destroy(tree.Root); if (current == this) current = null; Destroy(gameObject); }
        private void OnDestroy() { if (current == this) current = null; }
    }
}
