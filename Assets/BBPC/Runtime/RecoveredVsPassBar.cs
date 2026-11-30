using System;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // VSPassBar del lobby VS (Ghidra: RefreshUIImmediate 0x2732..., UpdateSliderProgressText, UpdateTipContent 0x2732BB4, UpdateRemainingTime).
    // NumText = nivel; Slider maxValue = exp objetivo del nivel, value = exp del nivel, texto "{Round(norm*100,1)}%"; RevText = tiempo restante;
    // HasAnyCompleteReward -> ClaimTip activo y Content (progreso) oculto. Clic = VSPassDialog.
    public sealed class RecoveredVsPassBar : MonoBehaviour
    {
        private RecoveredFrontend frontend; private Action open; private int version = -1; private float nextTick; private string sig;

        public void Bind(RecoveredFrontend host, Action openDialog) { frontend = host; open = openDialog; version = -1; Refresh(true); }

        private void OnEnable() { version = -1; }
        private void Update()
        {
            if (frontend == null || Time.unscaledTime < nextTick) return;
            nextTick = Time.unscaledTime + 1f; Refresh(false);
        }

        private void Refresh(bool force)
        {
            var se = frontend != null && frontend.Services != null ? frontend.Services.Season : null;
            var pass = RecoveredVsPassState.Get(se);
            if (pass == null) { gameObject.SetActive(false); return; }
            string remain = RecoveredVsPassState.RemainingText(se, frontend.Services.CurrentServerTimestamp);
            string s = RecoveredVsPassState.Version + "|" + remain;
            if (!force && version == RecoveredVsPassState.Version && s == sig) return;
            bool rebuild = version != RecoveredVsPassState.Version; version = RecoveredVsPassState.Version; sig = s;
            var rev = transform.Find("Content/RevText"); if (rev != null && rev.TryGetComponent<Text>(out var rt)) { rt.supportRichText = true; rt.text = remain; }
            if (!rebuild && !force) return;
            int level = RecoveredVsPassState.CurrentLevel(pass), exp = RecoveredVsPassState.CurrentLevelExp(pass), target = RecoveredVsPassState.CurrentLevelTargetExp(pass);
            var num = transform.Find("NumText"); if (num != null && num.TryGetComponent<Text>(out var nt)) nt.text = level.ToString();
            var slider = transform.Find("Content/Slider");
            if (slider != null && slider.TryGetComponent<Slider>(out var sl))
            {
                sl.minValue = 0; sl.maxValue = target; sl.value = Mathf.Clamp(exp, 0, target);
                var t = slider.Find("Text"); if (t != null && t.TryGetComponent<Text>(out var tx)) tx.text = Math.Round(sl.normalizedValue * 100.0, 1, MidpointRounding.AwayFromZero).ToString(System.Globalization.CultureInfo.InvariantCulture) + "%";
            }
            bool any = RecoveredVsPassState.HasAnyCompleteReward(pass);
            var content = transform.Find("Content"); if (content != null) content.gameObject.SetActive(!any);
            var tip = transform.Find("ClaimTip"); if (tip != null) tip.gameObject.SetActive(any);
            if (TryGetComponent<Button>(out var b)) { b.interactable = true; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => { if (open != null) open(); }); }
            Debug.Log("[BBPC.VsPass] bar level=" + level + " exp=" + exp + "/" + target + " claimTip=" + any + " remain=" + remain);
        }
    }
}
