using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Summon (Beat God): SummonInvitationDialog (pack summondialog d652b8af..., UiPackWorker). Evidencia: Logs_frida_v3 LOG_NET_uddp_2.txt:119-131: IN 973 (payload {}) -> dialogo -> OUT 974 {"type":2} need_ack -> IN 1 {request_type:974}.
    // Ghidra SummonInvitationDialog (Start/AutoClose/OnApply/SendAndWaitForCancel/Block): Tracker battle_mode/god_summon_window/show; cuenta atras 5..1 (I18N auto_close_countdown) y al llegar a 0 SendSummonReply(2 Reject) + cierra;
    // Go (done) = OnApply -> SummonManager.PassiveStart: envia SendSummonReply(1 Accept) (WS 974 {type:1}, dry-run en Dev Build) y espera la respuesta; el resto de estados de la partida de dios NO esta portado; Cancel/Close = Tracker close + SendSummonReply(2); Block (blockButton) = Tracker block + Reply(2) + HermitageConfirmationDialog (no portado).
    // AppManager._StartSubscribeWSAppFriendEvents_b__21_2: solo con CanShowPopup y CurrentAppLocation == -3 (pestana VS).
    public static class RecoveredSummon
    {
        public const string Pack = "d652b8af23c107ef70acee1af7e9fd8f";
        public static RecoveredUiData PackData() { return RecoveredUiPacks.Load(new RemoteSongFile { md5 = Pack }); }
        private static GameObject current;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Hook() { RecoveredWebSocket.SummonWaiting -= OnWaiting; RecoveredWebSocket.SummonWaiting += OnWaiting; }
        private static void OnWaiting()
        {
            if (RecoveredWebSocket.AppLocationValue != -3) { Debug.Log("[BBPC.Summon] 973 ignorado: no estamos en la pestana VS (app_location=" + RecoveredWebSocket.AppLocationValue + ")"); return; }
            var fe = UnityEngine.Object.FindObjectOfType<RecoveredFrontend>(); if (fe != null) ShowInvitation(fe);
        }

        public static GameObject ShowInvitation(RecoveredFrontend fe)
        {
            if (current != null) return current;
            try
            {
                var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = Pack }); if (pack == null) { Debug.LogWarning("[BBPC.Summon] " + RecoveredUiPacks.LastError); return null; }
                var scene = Array.Find(pack.scenes, s => s.name == "SummonInvitationDialog"); if (scene == null) return null;
                var parent = fe.Navigation.Pages[MainPage.Versus].Root.transform;
                var tree = RecoveredUiBuilder.Build(pack, scene, parent, fe.PortraitCamera); var root = tree.Root; root.transform.SetAsLastSibling();
                var cgo = tree.Find("Canvas"); // el dialogo del original lleva su propio Canvas hijo (RectTransform a cero): se estira como en RecoveredVsMatching.BuildCanvas
                if (cgo != null) { cgo.transform.SetParent(root.transform, false); var cv = cgo.GetComponent<Canvas>(); if (cv != null) { cv.overrideSorting = true; cv.sortingOrder = 1000; } var r = (RectTransform)cgo.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one; r.localPosition = new Vector3(r.localPosition.x, r.localPosition.y, 0f); }
                current = root; Debug.Log("[BBPC.Summon] Tracker battle_mode/god_summon_window/show");
                var count = tree.Find("MessageText (2)") != null ? tree.Find("MessageText (2)").GetComponent<Text>() : null; bool done = false;
                Action<string, int> finish = (tracker, reply) =>
                {
                    if (done) return; done = true; Debug.Log("[BBPC.Summon] Tracker battle_mode/god_summon_window/" + tracker);
                    // Ghidra SummonInvitationDialog.AutoClose: al acabar la cuenta atras el original SI envia SendSummonReply(2); politica de red: sin verificar -> dry-run salvo BBPC_SUMMON_REAL=1 en Dev
                    if (reply > 0 && !RecoveredNetPolicy.SendUnverified("BBPC_SUMMON_REAL")) Debug.Log("[BBPC.Summon] DRY-RUN: OUT 974 {type:" + reply + "} no enviado (BBPC_SUMMON_REAL=1 para enviarlo)");
                    else if (reply > 0) { var ws = RecoveredWebSocket.Instance; if (ws != null) ws.SendSummonReply(reply); else Debug.Log("[BBPC.Summon] sin WS: reply " + reply + " no enviado"); }
                    if (root != null) UnityEngine.Object.Destroy(root); current = null;
                };
                Wire(tree.Find("CancelButton"), () => finish("close", 2));
                Wire(tree.Find("MoreButton"), () => finish("block", 2));
                Wire(tree.Find("ConfirmButton"), () => { Debug.Log("[BBPC.Summon] go: OnApply -> SummonManager.PassiveStart: PassiveStartState.SendStart = SummonHelper.SendSummonReply(1 Accept) y espera 5 s el mensaje WS de confirmacion (Ghidra PassiveStartState._SendStart_d__1); los estados siguientes (GlobalWebSocketState -> ModeSpecificWebSocketState -> UDPPingState -> BeingSummonedState / ShowBeingSummonedWithTransition) NO portados: sin logs de aceptacion"); finish("go", 1); RecoveredBeingSummoned.Show(fe); /* ShowBeingSummonedWithTransition: pantalla de espera BeingSummonedRoom (red: dry-run) */ });
                fe.StartCoroutine(Countdown(count, () => finish("close", 2), () => done));
                return root;
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Summon] " + e.Message); return null; }
        }
        private static IEnumerator Countdown(Text label, Action timeout, Func<bool> isDone)
        {
            for (int i = 5; i >= 1 && !isDone(); i--)
            {
                if (label != null) label.text = RecoveredLocalization.Text("auto_close_countdown", "_$$_").Replace("_$$_", i.ToString());
                yield return new WaitForSecondsRealtime(1f);
            }
            if (!isDone()) timeout();
        }
        private static void Wire(GameObject go, Action act)
        {
            if (go == null || !go.TryGetComponent<Button>(out var b)) return;
            b.interactable = true; b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => { RecoveredSoundManager.PlayOneShot("SE_Tap"); act(); });
        }
    }
}
