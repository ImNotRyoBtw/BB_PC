using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Emojis y silenciar dentro de una partida (TeamVSEmoticonPresenters.Start 0x2B161A0 / BossFightEmoticonPresenters.Start 0x2960528 sobre BaseEmoticonPresenter).
    //  - EmojiButton: abre PopupWindow (EmojiScrollView, mismo selector que la sala privada); al elegir: EmoticonManager.SendEmoticon = WS 3020 {emoticon, battle_id, play_mode, location}.
    //  - MuteButton (<Start>b__0_1): SE_Tap, EmojiObjHelper.mute (ReactiveProperty<bool> estatico, falso al arrancar) = !mute; <Start>b__0_0 cambia el sprite del boton
    //    (muteSprites[mute?1:0]: xianshi / yincang; temporadas 14/15 on/off no usadas).
    //  - Recepcion (BaseEmoticonPresenter AddObserver b__9_1 / b__9_0): con mute activo se ignora todo emoji ajeno; el propio siempre se ve. RoleDecorContainer.ShowEmoji muestra
    //    ShowEmoticonComponent (2 s) sobre el rol del auid.
    // El WS de partida (BattleWebSocket) no esta portado: el envio es dry-run (log del body) con eco local; los rivales se simulan (Development Build).
    public sealed class RecoveredBattleEmoji : MonoBehaviour
    {
        public static bool Muted; // EmojiObjHelper.mute: estatico, no persiste (ReactiveProperty<bool>(false))
        public const string EmojiPack = "387e8c76ac95ee9a422557e923688dc2";
        private const float ShowTime = 2f;
        private static List<RecoveredFriendsDialog.EmojiItem> items;
        private RecoveredFrontend fe; private string logTag, selfAuid; private int playMode;
        private Transform popup; private Image muteImg; private Sprite spOn, spOff; private Func<string, Transform> anchorOf;
        // 1v1 (RecoveredVsEmoji / RecoveredVsSocial): burbuja del propio prefab, envio y grabacion a cargo de quien lo monta, y cierre al tocar fuera (EmoticonPresenters.ReceivedFingerDownHandler con blockTouchRects).
        public Func<string, GameObject> BubbleOf; public Action<string, string> OnSend; public RectTransform[] BlockTouchRects; public Camera TouchCamera;
        private bool oldDrawer; private Vector3 Closed { get { return new Vector3(oldDrawer ? 0.1f : openScale.x, 0f, 1f); } }
        // EmoticonComponent.RefreshDrawer 0x2D61BD4: newType=false usa emojiTransformOld (DialogImage) entre (0,1; 0; 1) y Vector3.one; newType=true, emojiTransformNew (PopupWindow) con targetScaleNew.
        public void UseDrawer(bool old, float targetScaleNew)
        {
            var ec = transform.Find("EmoticonComponent"); if (ec == null) return; oldDrawer = old; var d = ec.Find("DialogImage"); var w = ec.Find("PopupWindow"); if (d != null) d.gameObject.SetActive(old); if (w != null) w.gameObject.SetActive(!old);
            popup = old ? d : w; openScale = old ? Vector3.one : new Vector3(targetScaleNew, targetScaleNew, 1f); if (popup != null) popup.localScale = Closed;
        }
        private void Update()
        {
            if (!popupOpen || BlockTouchRects == null || !Input.GetMouseButtonDown(0)) return;
            foreach (var r in BlockTouchRects) if (r != null && RectTransformUtility.RectangleContainsScreenPoint(r, Input.mousePosition, TouchCamera)) return;
            Tween(false);
        }
        private Vector3 openScale = new Vector3(1.66f, 1.66f, 1f); private bool loading, popupOpen; private Coroutine tween;
        private RecoveredUiData emoPack; private RecoveredCoverCache covers;
        private readonly Dictionary<string, GameObject> bubbles = new Dictionary<string, GameObject>(); private readonly Dictionary<string, Coroutine> hides = new Dictionary<string, Coroutine>();

        // presenters = UI/<X>EmoticonPresenters; anchorOf(auid) = placa/rol del jugador.
        public static RecoveredBattleEmoji Attach(RecoveredFrontend fe, Transform presenters, Func<string, Transform> anchorOf, string selfAuid, int playMode, string tag)
        {
            if (presenters == null) return null;
            var e = presenters.gameObject.AddComponent<RecoveredBattleEmoji>(); e.fe = fe; e.anchorOf = anchorOf; e.selfAuid = selfAuid; e.playMode = playMode; e.logTag = tag;
            e.covers = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>();
            e.emoPack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = EmojiPack });
            e.BindMute(presenters.Find("MuteButton")); e.BindEmoji(presenters.Find("EmoticonComponent"));
            return e;
        }

        // Sin botones (Trial: solo recibe los emoticonos grabados del maker via CheckEmoticonSimSend -> notificacion 0xe -> EmoticonPresenters.AddObserver b__14_0).
        public static RecoveredBattleEmoji AttachReceiver(RecoveredFrontend fe, Transform host, Func<string, Transform> anchorOf, string selfAuid, int playMode, string tag)
        {
            var e = host.gameObject.AddComponent<RecoveredBattleEmoji>(); e.fe = fe; e.anchorOf = anchorOf; e.selfAuid = selfAuid; e.playMode = playMode; e.logTag = tag;
            e.emoPack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = EmojiPack }); return e;
        }

        private void BindMute(Transform t)
        {
            if (t == null) return; muteImg = t.GetComponent<Image>();
            spOn = muteImg != null ? muteImg.sprite : null; spOff = emoPack != null ? RecoveredUiPacks.Find(emoPack, "yincang") : null; // muteSprites[1] = Sprite yincang (resources.assets)
            if (spOff == null) Debug.LogWarning("[" + logTag + "] sprite yincang ausente del pack de emojis");
            if (t.TryGetComponent<Button>(out var b)) { b.interactable = true; b.onClick.RemoveAllListeners(); b.onClick.AddListener(ToggleMute); } // la escena trae el Button con interactable=false (se activa en TeamVSEmoticonPresenters.Start)
            RefreshMute();
        }
        private void ToggleMute() { RecoveredSoundManager.PlayOneShot("SE_Tap"); Muted = !Muted; RefreshMute(); Debug.Log("[" + logTag + "] MuteButton: emojis de rivales " + (Muted ? "silenciados" : "activos")); }
        private void RefreshMute() { if (muteImg != null) { var s = Muted && spOff != null ? spOff : spOn; if (s != null) muteImg.sprite = s; } }

        private void BindEmoji(Transform ec)
        {
            if (ec == null) return;
            var old = ec.Find("DialogImage"); if (old != null) old.gameObject.SetActive(false);
            popup = ec.Find("PopupWindow"); if (popup != null) { popup.gameObject.SetActive(true); openScale = popup.localScale; popup.localScale = new Vector3(openScale.x, 0f, 1f); }
            var bt = ec.Find("EmojiButton");
            if (bt != null && bt.TryGetComponent<Button>(out var b)) { b.interactable = true; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => { RecoveredSoundManager.PlayOneShot("SE_Tap"); StartCoroutine(Toggle()); }); }
        }
        private IEnumerator Toggle()
        {
            if (popup == null) yield break;
            if (popupOpen) { Tween(false); yield break; }
            if (items == null)
            {
                if (loading) yield break; loading = true; string body = null;
                yield return fe.Services.FetchObserved(RecoveredReadContracts.EmoticonList, v => body = v); loading = false;
                if (body == null) { Debug.LogWarning("[" + logTag + "] emoticon/list sin respuesta"); yield break; }
                items = RecoveredFriendsDialog.ParseEmojis(body); Debug.Log("[" + logTag + "] emoticon/list items=" + items.Count);
            }
            Transform content = null; foreach (var t in popup.GetComponentsInChildren<Transform>(true)) if (t.name == "Content") { content = t; break; }
            if (content == null) { Debug.LogWarning("[" + logTag + "] PopupWindow sin Content"); yield break; }
            if (content.childCount == 0) yield return Fill(content);
            Tween(true); Debug.Log("[" + logTag + "] selector de emojis abierto (celdas=" + content.childCount + ")");
        }
        private IEnumerator Fill(Transform content)
        {
            var toast = RecoveredUiPacks.Load(new RemoteSongFile { md5 = "0a2378bc443c3786e119719266020a93" });
            var sc = toast != null ? Array.Find(toast.scenes, x => x.name == "EmoticonUseCell") : null;
            if (sc == null) { Debug.LogWarning("[" + logTag + "] EmoticonUseCell ausente"); yield break; }
            if (content.TryGetComponent<HorizontalLayoutGroup>(out var hl)) { hl.childControlWidth = false; hl.childControlHeight = false; hl.childForceExpandWidth = false; }
            if (content.GetComponent<ContentSizeFitter>() == null) { var f = content.gameObject.AddComponent<ContentSizeFitter>(); f.horizontalFit = ContentSizeFitter.FitMode.PreferredSize; }
            var sr = popup.GetComponentInChildren<ScrollRect>(true);
            if (sr != null) { sr.horizontal = true; sr.vertical = false; sr.movementType = ScrollRect.MovementType.Clamped; if (sr.content == null) sr.content = content as RectTransform; }
            int n = 0;
            foreach (var it in items)
            {
                if (content == null) yield break;
                var ct = RecoveredUiBuilder.Build(toast, sc, content, fe.PortraitCamera);
                var cell = ct.Find("EmoticonUseCell"); if (cell == null) { Destroy(ct.Root); continue; }
                cell.transform.SetParent(content, false); Destroy(ct.Root);
                var le = cell.GetComponent<LayoutElement>() ?? cell.AddComponent<LayoutElement>(); le.preferredWidth = 132; le.preferredHeight = 132;
                var bt = cell.transform.Find("Button");
                if (bt != null)
                {
                    if (bt.TryGetComponent<RawImage>(out var raw) && it.cover != null) { var cb = bt.GetComponent<RecoveredCoverBinding>() ?? bt.gameObject.AddComponent<RecoveredCoverBinding>(); cb.Bind(covers, it.cover, raw, null, true, true); }
                    var cap = it; if (bt.TryGetComponent<Button>(out var btn)) { btn.interactable = true; btn.onClick.RemoveAllListeners(); btn.onClick.AddListener(() => Send(cap)); }
                }
                var tg = cell.transform.Find("TagImage"); if (tg != null) tg.gameObject.SetActive(it.state == 1);
                if (++n % 10 == 0) yield return null;
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(content as RectTransform);
        }
        private void Tween(bool open) { popupOpen = open; if (tween != null) StopCoroutine(tween); tween = StartCoroutine(TweenScale(open ? openScale : Closed)); }
        private IEnumerator TweenScale(Vector3 to)
        {
            var from = popup.localScale; float t = 0f;
            while (t < 0.15f && popup != null) { t += Time.unscaledDeltaTime; float u = Mathf.Clamp01(t / 0.15f); u = 1f - (1f - u) * (1f - u); popup.localScale = Vector3.LerpUnclamped(from, to, u); yield return null; }
            if (popup != null) popup.localScale = to;
        }

        // EmoticonManager.SendEmoticon (0x277127C): tipo 3020 {emoticon, battle_id, play_mode, location=1}. Sin WS de partida: dry-run (log del body) y eco local.
        private void Send(RecoveredFriendsDialog.EmojiItem it)
        {
            if (popupOpen) Tween(false);
            if (OnSend != null) OnSend(it.eid, it.raw); else Debug.Log("[" + logTag + "] WS 3020 SendEmoticon " + it.eid + " (dry-run, no enviado) body={\"emoticon\":" + it.raw + ",\"battle_id\":1,\"play_mode\":" + playMode + ",\"location\":1}");
            Receive(selfAuid, it.raw);
        }

        // BaseEmoticonPresenter AddObserver: el propio siempre; ajeno solo sin mute. RoleDecorContainer.ShowEmoji -> ShowEmoticonComponent 2 s sobre el rol.
        public void Receive(string auid, string rawEmoticon)
        {
            if (auid != selfAuid && Muted) { Debug.Log("[" + logTag + "] emoji de " + auid + " ignorado (mute)"); return; }
            var anchor = anchorOf != null ? anchorOf(auid) : null; if (anchor == null && (BubbleOf == null || BubbleOf(auid) == null)) { Debug.LogWarning("[" + logTag + "] emoji de jugador sin contenedor: " + auid); return; }
            StartCoroutine(Show(auid, anchor, rawEmoticon));
        }
        private IEnumerator Show(string auid, Transform anchor, string raw)
        {
            GameObject comp; if (!bubbles.TryGetValue(auid, out comp) || comp == null) { comp = BubbleOf != null ? BubbleOf(auid) : MakeBubble(anchor); bubbles[auid] = comp; }
            if (comp == null) yield break;
            var et = comp.transform.Find("BgImage/EmojiTransform"); if (et == null) { Debug.LogWarning("[" + logTag + "] ShowEmoticonComponent sin BgImage/EmojiTransform"); yield break; }
            var li = comp.transform.Find("BgImage/SpriteLoadingIndicator"); if (li != null) li.gameObject.SetActive(true);
            for (int i = et.childCount - 1; i >= 0; i--) Destroy(et.GetChild(i).gameObject);
            comp.SetActive(true);
            var a = RecoveredStickerAsset.AssetOf(raw); RecoveredStickerAsset.Sticker st = null;
            if (a != null) yield return RecoveredStickerAsset.Prepare(a, r => st = r);
            if (st == null || et == null || comp == null) { if (comp != null) comp.SetActive(false); yield break; }
            if (li != null) li.gameObject.SetActive(false);
            RecoveredStickerAsset.Show(et, st);
            Debug.Log("[" + logTag + "] emoji " + auid + " visible " + ShowTime + " s");
            Coroutine old; if (hides.TryGetValue(auid, out old) && old != null) StopCoroutine(old);
            hides[auid] = StartCoroutine(HideAfter(auid, comp));
        }
        private IEnumerator HideAfter(string auid, GameObject comp) { float t = ShowTime; while (t > 0f) { t -= Time.deltaTime; yield return null; } if (comp != null) comp.SetActive(false); hides.Remove(auid); }

        // ShowEmoticonComponent original (BgImage + EmojiTransform + SpriteLoadingIndicator) extraido del pack EmoticonShopDialog; colgado de la placa del jugador.
        private GameObject MakeBubble(Transform anchor)
        {
            if (emoPack == null) return null; var sc = Array.Find(emoPack.scenes, x => x.name == "EmoticonShopDialog"); if (sc == null) return null;
            var tr = RecoveredUiBuilder.Build(emoPack, sc, transform, fe.PortraitCamera); var c = tr.Find("ShowEmoticonComponent"); if (c == null) { Destroy(tr.Root); return null; }
            c.transform.SetParent(anchor, false); Destroy(tr.Root);
            var rt = c.transform as RectTransform; if (rt != null) { rt.anchoredPosition = new Vector2(0f, 160f); rt.localScale = Vector3.one; }
            var cv = c.GetComponent<Canvas>(); if (cv != null) { cv.overrideSorting = true; cv.sortingOrder = 260; }
            c.SetActive(false); return c;
        }

        // Solo pruebas (Development Build): paso del driver "battleemoji" = clic en la primera celda del selector.
        public void DebugSendFirst() { if (Debug.isDebugBuild && items != null && items.Count > 0) Send(items[0]); else Debug.LogWarning("[" + logTag + "] DebugSendFirst: selector sin abrir"); }

        // Solo pruebas (Development Build): emojis de rivales con el emoticono real del log (sticker_sonic_sleeping, WS 3020 de BossFightWebSocket).
        public const string SimEmoji = "{\"eid\":\"sticker_sonic_sleeping\",\"cover\":{\"uri\":\"mtools/beatmusic/image/sticker_sonic_sleeping.png\",\"urls\":[\"http://cdn.makeawesomeapps.com/mtools/beatmusic/image/sticker_sonic_sleeping.png\"]},\"state\":0,\"asset\":{\"android\":{\"url\":\"http://cdn.makeawesomeapps.com/mtools/beatmusic/animation/android_sticker_sonic_sleeping_1016\",\"md5\":\"1552c4aff7a60992d56c2b0774d89654\"},\"iphone\":{\"url\":\"http://cdn.makeawesomeapps.com/mtools/beatmusic/animation/ios_sticker_sonic_sleeping_1016\",\"md5\":\"d52beb7730406c6af869cbbfa6ad5cf7\"}},\"used_ts\":1797050386801}";
        public void SimRivals(IList<string> rivalAuids, float firstDelay, float gap) { StartCoroutine(SimRun(rivalAuids, firstDelay, gap)); }
        private IEnumerator SimRun(IList<string> auids, float d, float gap)
        {
            yield return new WaitForSeconds(d);
            for (int i = 0; i < auids.Count && i < 2; i++) { Debug.Log("[" + logTag + "] sim IN 3020 de " + auids[i]); Receive(auids[i], SimEmoji); yield return new WaitForSeconds(gap); }
        }
    }
}
