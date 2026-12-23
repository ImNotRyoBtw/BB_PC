using System;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // PlayRoom.NoteUI.TipsMask ("Hit it! / Don't Hit!") + CountDownImage de las salas online. MainCanvas/UI/TipsMask del prefab de cada sala: velo negro alfa 0,298,
    // HitTips (0,350) 828x369 y CountDownImage (0,-168,8) 757x364. Ghidra (VA 6.0.6):
    //  - TipsMask.ReSetTipsUI 0x2845330: hitTips.sprite = SceneConfig.tipsIcon (+0x68) del ui_config activo; nulo -> sprite del prefab ("yd"). No depende de play_type, bando ni rol.
    //  - Visible desde que se entra a la sala; con efectos de entrada se apaga al empezar (CheckGameSyncStart 0x2D3653C) y el callback lo vuelve a encender si aun no empezo (b__115_0 0x2D3D0DC).
    //    WorldBoss trae el nodo apagado: solo lo enciende ese callback (b__94_0 0x2A8A024).
    //  - DismissCountDownPanel (1v1 0x2D38070, BossFight 0x2C07E48, WorldBoss 0x2A835A0, 3v3 0x2B22198, Trial 0x2A9D4F4): SetActive(false) de golpe, sin animacion, al arrancar la partida (4 periodos + 16 ms).
    //  - ChangeCountDownImage 0x2D38968 -> CountDownContainer.GetSprite 0x284247C(indice de periodo): 0 y 1 -> lista[1], 2 -> lista[2], 3 -> lista[3], otro -> lista[0] (vacio, 4x4). La lista entera es la de
    //    SceneConfig.countDown (ReSetUIConfig 0x284222C): white READY/SET/GO, black PREPARE/HOLD/START.
    //  DIFERENCIA a proposito: hasta CountDownStartTs el original deja el sprite del prefab, que es el PREPARE de black en las dos variantes; aqui la espera ensena ya lista[1] de la variante activa.
    // El port ya lleva reloj y sonidos de la cuenta atras en Overlays (imagen de la sala offline, y=284, que se pisaria con el panel): aqui se mantiene apagada esa imagen y se pinta la de la sala online.
    public sealed class RecoveredHitTips : MonoBehaviour
    {
        private RecoveredPlayRoom pr; private GameObject mask; private Image tips, count, offline; private Func<bool> hidden; private readonly Sprite[] list = new Sprite[4]; private int shown = -1; private bool on; private Canvas canvas; private bool canvasOff;

        // canvasToo: con efectos de entrada el original apaga ademas mainCanvas entero (3v3: TeamVSPlayRoomPresenter.Start 0x2B1F5AC con GetMaxEffectTime > 0 -> SetCanvasEnable(false) 0x2B1FDAC).
        // hidden: condicion extra para no mostrarlo (efectos de entrada en curso; WorldBoss antes de su callback).
        public static RecoveredHitTips Attach(RecoveredPlayRoom pr, Transform mainCanvas, Func<bool> hidden = null, bool canvasToo = false)
        {
            var t = mainCanvas != null ? mainCanvas.Find("UI/TipsMask") : null; if (pr == null || t == null) { Debug.LogWarning("[BBPC.HitTips] HUD sin UI/TipsMask"); return null; }
            var c = mainCanvas.gameObject.AddComponent<RecoveredHitTips>(); c.pr = pr; c.mask = t.gameObject; c.hidden = hidden; c.canvas = canvasToo ? mainCanvas.GetComponent<Canvas>() : null;
            c.tips = Img(t, "HitTips"); c.count = Img(t, "CountDownImage");
            if (c.tips != null) { var sp = RecoveredUiConfig.Png("tips"); if (sp != null) c.tips.sprite = sp; c.tips.gameObject.SetActive(true); }
            var custom = t.Find("CustomTips"); if (custom != null) custom.gameObject.SetActive(false); // VSPlayRoomCustomTipGroup: apagado en el prefab
            var view = pr.Overlays != null && pr.Overlays.CountdownView != null ? pr.Overlays.CountdownView.Find("SpriteImage") : null; c.offline = view != null ? view.GetComponent<Image>() : null;
            c.LoadList(); c.Paint(1); c.KeepSingle();
            c.on = true; c.Set(c.Want()); return c;
        }
        // SetCanvasEnable(true) (1v1 0x2D37F5C, 3v3 0x2B1FDAC) si mainCanvas estaba apagado: CanvasGroup.alpha = 0 y DOFade(1, 0,5 s) con el ease por defecto de DOTween (OutQuad). Visto en la partida real 6.1.
        public static void FadeIn(Transform mainCanvas)
        {
            if (mainCanvas == null) return; var g = mainCanvas.GetComponent<CanvasGroup>(); if (g == null) g = mainCanvas.gameObject.AddComponent<CanvasGroup>(); // level8/11/22 lo traen; el pack no lo exporta
            var f = mainCanvas.GetComponent<HudFade>(); if (f == null) f = mainCanvas.gameObject.AddComponent<HudFade>(); var h = mainCanvas.GetComponent<RecoveredHitTips>(); f.Begin(g, h != null ? h.Keys() : null); if (Debug.isDebugBuild) Debug.Log("[BBPC.HitTips] HUD vuelve con fundido");
        }
        private sealed class HudFade : MonoBehaviour
        {
            private CanvasGroup g, keys; private float t;
            public void Begin(CanvasGroup group, CanvasGroup lanes) { g = group; keys = lanes; t = 0f; g.alpha = 0f; if (keys != null) keys.alpha = 0f; enabled = true; }
            private void Update() { t += Time.deltaTime; float k = Mathf.Clamp01(t / 0.5f); g.alpha = 1f - (1f - k) * (1f - k); if (keys != null) keys.alpha = g.alpha; if (k >= 1f) enabled = false; }
        }
        // En el original las teclas (Keys/KeysContainer) cuelgan de mainCanvas y se apagan con el; en el port las pinta la sala offline (Canvas/StageContainer/NodesContainer).
        private CanvasGroup Keys()
        {
            var n = pr != null && pr.View != null ? pr.View.Find("NodesContainer") : null; if (n == null) return null; var k = n.GetComponent<CanvasGroup>(); return k != null ? k : n.AddComponent<CanvasGroup>();
        }
        public static void HideKeys(Transform mainCanvas) { var h = mainCanvas != null ? mainCanvas.GetComponent<RecoveredHitTips>() : null; var k = h != null ? h.Keys() : null; if (k != null) k.alpha = 0f; }
        // 1v1: canvas apagados por RecoveredVsHud.SetCanvasEnable(false). Al empezar la partida (Update/CheckGameSyncStart: isGaming = 1 -> SetCanvasEnable(true)) vuelven aunque el efecto de entrada siga; el callback tardio ya no hace nada.
        private System.Collections.Generic.List<Canvas> off;
        private bool Started { get { return pr != null && pr.State != RecoveredPlayState.Prepared && pr.State != RecoveredPlayState.Countdown; } }
        public static System.Collections.Generic.List<Canvas> TurnOff(Transform mainCanvas, Canvas[] all)
        {
            var l = new System.Collections.Generic.List<Canvas>(); var h = mainCanvas != null ? mainCanvas.GetComponent<RecoveredHitTips>() : null; if (h != null && h.Started) return l;
            foreach (var c in all) if (c.enabled) { c.enabled = false; l.Add(c); } if (h != null) { h.off = l; HideKeys(mainCanvas); } return l;
        }
        public static void TurnOn(Transform mainCanvas, System.Collections.Generic.List<Canvas> list)
        {
            var h = mainCanvas != null ? mainCanvas.GetComponent<RecoveredHitTips>() : null; if (h != null) { if (h.off == null) return; h.off = null; }
            foreach (var c in list) if (c != null) c.enabled = true; if (list.Count > 0) FadeIn(mainCanvas);
        }
        private void SyncCanvas()
        {
            if (canvas == null) return; bool off = pr.State == RecoveredPlayState.Prepared && hidden != null && hidden(); if (off == canvasOff) return; canvasOff = off; canvas.enabled = !off; if (off) HideKeys(canvas.transform); else FadeIn(canvas.transform);
            if (off && Debug.isDebugBuild) Debug.Log("[BBPC.HitTips] HUD apagado por los efectos de entrada");
        }
        private static Image Img(Transform t, string n) { var x = t.Find(n); return x != null ? x.GetComponent<Image>() : null; }
        // Lista completa de una sola variante, fijada al montar; si le falta alguna imagen se usa entera la de la sala offline.
        private void LoadList()
        {
            bool full = true; for (int i = 1; i < 4; i++) { list[i] = RecoveredUiConfig.Png("cd_" + i); full &= list[i] != null; }
            if (!full && pr.Overlays != null) for (int i = 1; i < 4; i++) list[i] = pr.Overlays.CountdownSprite(i);
        }
        private void Paint(int s)
        {
            if (count == null || s == shown) return; shown = s; if (list[s] != null) count.sprite = list[s];
            if (Debug.isDebugBuild) Debug.Log("[BBPC.HitTips] cuenta " + s + " variante=" + RecoveredUiConfig.Variant + " estado=" + pr.State);
        }
        private void KeepSingle() { if (count != null && offline != null && offline.enabled) offline.enabled = false; } // tambien si el HUD anterior la restauro al destruirse
        private bool Want() { return (pr.State == RecoveredPlayState.Prepared || pr.State == RecoveredPlayState.Countdown) && (hidden == null || !hidden()); }
        private void Set(bool v)
        {
            if (on == v && mask.activeSelf == v) return; on = v; mask.SetActive(v);
            if (Debug.isDebugBuild) Debug.Log("[BBPC.HitTips] " + (v ? "visible" : "oculto") + " estado=" + pr.State + " sprite=" + (tips != null && tips.sprite != null ? tips.sprite.name + " " + tips.sprite.rect.width + "x" + tips.sprite.rect.height : "-"));
        }
        private void LateUpdate()
        {
            if (pr == null || mask == null) return; KeepSingle(); if (off != null && Started) TurnOn(transform, off); SyncCanvas(); bool v = Want(); Set(v); if (!v) return;
            int index = pr.State == RecoveredPlayState.Countdown && pr.Countdown != null ? 4 - pr.Countdown.Remaining : 0; Paint(Mathf.Clamp(index, 1, 3));
        }
        private void OnDestroy() { if (offline != null) offline.enabled = true; var k = Keys(); if (k != null) k.alpha = 1f; }
    }
}
