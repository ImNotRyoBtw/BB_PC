using System;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // SeasonPanel de la pagina Versus (jerarquia original de navigation.json). Replica PeriodicUpdateHandler (recalculo cada 1 s) +
    // PeriodicGameModeButtonStyle/HolidayDisplayButtonStyle (visibilidad y texto). Sin navegacion a destinos todavia.
    // Faltan: sonido SE_Tap (no existe en el port), sprite unknownFight/closedTint (no estan en el json de navigation), imagen/titulo Holiday (EntryCover/EntryTitle), rango real del jugador (-1).
    public sealed class RecoveredSeasonPanel : MonoBehaviour
    {
        private static readonly SeasonButton[] Order = { SeasonButton.TeamVS, SeasonButton.BossFight, SeasonButton.WorldBoss, SeasonButton.Holiday };
        private static readonly string[] Names = { "3V3Button", "BossFightButton", "WorldBossButton", "HolidayEntryButton" };
        private RecoveredFrontend frontend;
        private readonly GameObject[] buttons = new GameObject[4];
        private readonly Text[] labels = new Text[4];
        private readonly PeriodState[] states = new PeriodState[4];
        private bool open, refreshedThisOpen; private float nextTick;

        public void Initialize(RecoveredFrontend host)
        {
            frontend = host;
            var page = frontend.Navigation.Pages[MainPage.Versus];
            for (int i = 0; i < 4; i++)
            {
                buttons[i] = page.Find(Names[i]);
                if (buttons[i] == null) throw new InvalidOperationException("SeasonPanel: falta " + Names[i]);
                var t = buttons[i].transform.Find("OpenTimeText"); if (t != null) labels[i] = t.GetComponent<Text>();
                var b = buttons[i].GetComponent<Button>(); int k = i;
                if (b != null) { b.interactable = true; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => Debug.Log("[BBPC.Season] click " + Order[k] + " state=" + states[k])); }
                buttons[i].SetActive(false);
            }
        }

        public void SetOpen(bool value)
        {
            open = value; if (!value) return; long bt=RecoveredBoot.Begin();
            // Navigation deja inactivo el SeasonPanel (lleva .SeasonPanelPresenter): se activa la cadena hasta la raiz de la pagina.
            var root = frontend.Navigation.Pages[MainPage.Versus].Root.transform;
            foreach (var b in buttons) for (var t = b.transform.parent; t != null && t != root; t = t.parent) t.gameObject.SetActive(true);
            refreshedThisOpen = false; frontend.Services.RefreshSeasonForVersusPanel(); nextTick = 0; RecoveredBoot.End("SeasonPanel.SetOpen",bt);
        }

        private void Update()
        {
            if (!open || Time.unscaledTime < nextTick) return;
            nextTick = Time.unscaledTime + 1f;
            var s = frontend.Services; bool refresh = false;
            for (int i = 0; i < 4; i++)
            {
                var r = s.GetPeriodState(Order[i]); states[i] = r.State;
                if (r.State == PeriodState.NeedRefresh) { refresh = true; buttons[i].SetActive(false); continue; }
                if (r.State == PeriodState.NoIncoming) { buttons[i].SetActive(false); continue; }
                buttons[i].SetActive(true);
                if (labels[i] == null) continue;
                string color = "#FEC53D";
                if (Order[i] == SeasonButton.Holiday && s.Season != null) { var c = s.Season.HolidayTimeColor(s.DynamicConfiguration); if (!string.IsNullOrEmpty(c)) color = c; }
                labels[i].supportRichText = true;
                labels[i].text = RecoveredLocalization.Text(r.State == PeriodState.Opening ? "close_in" : "open_in", r.State == PeriodState.Opening ? "Closes in" : "Opens in")
                    + " <color=" + color + ">" + RecoveredTimeText.RemainingString(r.DiffTs) + "</color>";
            }
            // Original: Merge(OnRefreshRequested).Buffer(1 s).Where(n>0).First() -> una sola peticion por OnEnable.
            if (refresh && !refreshedThisOpen) { refreshedThisOpen = true; Debug.Log("[BBPC.Season] NeedRefresh -> refetch"); s.RefreshSeasonForVersusPanel(); }
        }
    }
}
