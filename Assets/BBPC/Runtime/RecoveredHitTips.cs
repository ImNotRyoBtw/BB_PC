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
    //  - ChangeCountDownImage 0x2D38968 -> CountDownContainer.GetSprite 0x284247C: indice 0 y 1 = READY, 2 = SET, 3 = GO (hasta el indice 0 queda el READY del prefab).
    // El port ya lleva reloj y sonidos de la cuenta atras en Overlays (imagen de la sala offline, y=284, que se pisaria con el panel): aqui solo se apaga esa imagen y se pinta la de la sala online.
    public sealed class RecoveredHitTips : MonoBehaviour
    {
        private RecoveredPlayRoom pr; private GameObject mask; private Image tips, count, offline; private Func<bool> hidden; private int shown = -1; private bool on;

        // hidden: condicion extra para no mostrarlo (efectos de entrada en curso; WorldBoss antes de su callback).
        public static RecoveredHitTips Attach(RecoveredPlayRoom pr, Transform mainCanvas, Func<bool> hidden = null)
        {
            var t = mainCanvas != null ? mainCanvas.Find("UI/TipsMask") : null; if (pr == null || t == null) { Debug.LogWarning("[BBPC.HitTips] HUD sin UI/TipsMask"); return null; }
            var c = mainCanvas.gameObject.AddComponent<RecoveredHitTips>(); c.pr = pr; c.mask = t.gameObject; c.hidden = hidden;
            c.tips = Img(t, "HitTips"); c.count = Img(t, "CountDownImage");
            if (c.tips != null) { var sp = RecoveredUiConfig.Png("tips"); if (sp != null) c.tips.sprite = sp; c.tips.gameObject.SetActive(true); }
            var custom = t.Find("CustomTips"); if (custom != null) custom.gameObject.SetActive(false); // VSPlayRoomCustomTipGroup: apagado en el prefab
            var view = pr.Overlays != null && pr.Overlays.CountdownView != null ? pr.Overlays.CountdownView.Find("SpriteImage") : null; c.offline = view != null ? view.GetComponent<Image>() : null;
            if (c.count != null && c.offline != null) c.offline.enabled = false;
            c.on = true; c.Set(c.Want()); return c;
        }
        private static Image Img(Transform t, string n) { var x = t.Find(n); return x != null ? x.GetComponent<Image>() : null; }
        private bool Want() { return (pr.State == RecoveredPlayState.Prepared || pr.State == RecoveredPlayState.Countdown) && (hidden == null || !hidden()); }
        private void Set(bool v)
        {
            if (on == v && mask.activeSelf == v) return; on = v; mask.SetActive(v);
            if (Debug.isDebugBuild) Debug.Log("[BBPC.HitTips] " + (v ? "visible" : "oculto") + " estado=" + pr.State + " sprite=" + (tips != null && tips.sprite != null ? tips.sprite.name + " " + tips.sprite.rect.width + "x" + tips.sprite.rect.height : "-"));
        }
        private void LateUpdate()
        {
            if (pr == null || mask == null) return; bool v = Want(); Set(v); if (!v || count == null || pr.State != RecoveredPlayState.Countdown || pr.Countdown == null) return;
            int index = 4 - pr.Countdown.Remaining, s = index <= 1 ? 1 : Mathf.Min(index, 3); if (s == shown) return; shown = s;
            var sp = RecoveredUiConfig.Png("cd_" + s) ?? pr.Overlays.CountdownSprite(s); if (sp != null) count.sprite = sp;
        }
        private void OnDestroy() { if (offline != null) offline.enabled = true; }
    }
}
