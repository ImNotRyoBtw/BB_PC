using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Transicion original del Button (ColorTint / SpriteSwap con m_Colors y m_SpriteState del prefab). Los dialogos del port ponen Button.transition=None
    // para manejar el clic ellos, asi que la transicion se aplica aqui, aparte, replicando Selectable.DoStateTransition (normal/highlighted/pressed/selected).
    // Disabled no se aplica: el builder deja interactable=false hasta que cada pantalla engancha el boton.
    public sealed class RecoveredButtonTransition : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler, ISelectHandler, IDeselectHandler
    {
        private Button button; private UiButtonTransition cfg; private Sprite sHigh, sPress, sSel; private bool inside, down, selected; private int state = -1;
        public static bool Log = false; // solo cambios de estado (enter/down/up/exit)

        public void Configure(Button b, RecoveredUiData data, UiButtonTransition t)
        {
            button = b; cfg = t;
            if (t.mode == 2 && t.sprites != null) { sHigh = Load(data, t.sprites.highlighted); sPress = Load(data, t.sprites.pressed); sSel = Load(data, t.sprites.selected); }
        }
        private static Sprite Load(RecoveredUiData d, string id) => string.IsNullOrEmpty(id) ? null : RecoveredUiBuilder.Asset<Sprite>(d, id);
        public void OnPointerEnter(PointerEventData e) { inside = true; Apply(false); }
        public void OnPointerExit(PointerEventData e) { inside = false; Apply(false); }
        public void OnPointerDown(PointerEventData e) { if (e.button != PointerEventData.InputButton.Left) return; down = true; Apply(false); }
        public void OnPointerUp(PointerEventData e) { down = false; Apply(false); }
        public void OnSelect(BaseEventData e) { selected = true; Apply(false); }
        public void OnDeselect(BaseEventData e) { selected = false; Apply(false); }
        private void OnDisable() { inside = down = selected = false; Apply(true); }

        private void Apply(bool instant)
        {
            if (button == null || cfg == null) return;
            if (!button.interactable && !instant) return;
            int s = down && inside ? 2 : inside ? 1 : selected ? 3 : 0;
            if (s == state && !instant) return;
            state = s; var g = button.targetGraphic; if (g == null) return;
            if (cfg.mode == 1 && cfg.colors != null)
            {
                float[] c = s == 2 ? cfg.colors.pressed : s == 1 ? cfg.colors.highlighted : s == 3 ? cfg.colors.selected : cfg.colors.normal;
                var col = new Color(c[0], c[1], c[2], c[3]) * cfg.colors.multiplier;
                if (Log) Debug.Log("[BBPC.ButtonTint] " + name + " state=" + s + " color=" + col);
                if (g.canvasRenderer != null) g.CrossFadeColor(col, instant || !isActiveAndEnabled ? 0f : cfg.colors.fade, true, true);
            }
            else if (cfg.mode == 2 && g is Image im)
            {
                im.overrideSprite = s == 2 ? sPress : s == 1 ? sHigh : s == 3 ? sSel : null;
                if (Log) Debug.Log("[BBPC.ButtonTint] " + name + " state=" + s + " sprite=" + (im.overrideSprite != null ? im.overrideSprite.name : "normal"));
            }
        }
    }
}
