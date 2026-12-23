using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // SeasonPanel de la pagina Versus (jerarquia original de navigation.json). Replica PeriodicUpdateHandler (recalculo cada 1 s) +
    // PeriodicGameModeButtonStyle/HolidayDisplayButtonStyle (visibilidad y texto). Sin navegacion a destinos todavia.
    // Faltan: sonido SE_Tap (no existe en el port), sprite unknownFight/closedTint (no estan en el json de navigation), rango real del jugador (-1).
    public sealed class RecoveredSeasonPanel : MonoBehaviour
    {
        private static readonly SeasonButton[] Order = { SeasonButton.TeamVS, SeasonButton.BossFight, SeasonButton.WorldBoss, SeasonButton.Holiday };
        private static readonly string[] Names = { "3V3Button", "BossFightButton", "WorldBossButton", "HolidayEntryButton" };
        private RecoveredFrontend frontend;
        private readonly GameObject[] buttons = new GameObject[4];
        private readonly Text[] labels = new Text[4];
        private readonly PeriodState[] states = new PeriodState[4];
        private bool open, refreshedThisOpen, deferredOpen; private float nextTick; public static bool QuietOpen;

        private RecoveredSeasonHotfixLoader loader; private RecoveredVsHome home;

        public void Initialize(RecoveredFrontend host)
        {
            frontend = host;
            var page = frontend.Navigation.Pages[MainPage.Versus];
            Bind(page.Find);
            // Season hotfix (S28...): descarga/convierte el bundle y reemplaza el contenedor S25 sin bloquear (RecoveredSeasonHotfixLoader).
            loader = gameObject.AddComponent<RecoveredSeasonHotfixLoader>(); loader.Initialize(host);
            home = gameObject.AddComponent<RecoveredVsHome>(); home.Initialize(host);
            gameObject.AddComponent<RecoveredHolidayVsBackground>().Initialize(host); // fondo VS de evento (VSPanelBgPresident.TryReplaceForHolidayIfValid)
        }

        // Los botones del override (SeasonPanelSelector.overrideContainer) sustituyen a los del contenedor por defecto.
        public void UseOverride(RecoveredUiTree tree)
        {
            foreach (var b in buttons) if (b != null) b.SetActive(false);
            overridden = true; Array.Clear(defaultSprites, 0, defaultSprites.Length); Bind(tree.Find);
            if (open) ActivateChain();
        }

        private void Bind(Func<string, GameObject> find)
        {
            for (int i = 0; i < 4; i++)
            {
                buttons[i] = find(Names[i]);
                if (buttons[i] == null) throw new InvalidOperationException("SeasonPanel: falta " + Names[i]);
                labels[i] = null; var t = buttons[i].transform.Find("OpenTimeText"); if (t == null && Order[i] == SeasonButton.Holiday) t = buttons[i].transform.Find("Time"); /* HolidayDisplayButtonStyle.openTimeText en el prefab S29 es el hijo "Time" */ if (t != null) labels[i] = t.GetComponent<Text>();
                var b = buttons[i].GetComponent<Button>(); int k = i;
                if (b != null) { b.interactable = true; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => { Debug.Log("[BBPC.Season] click " + Order[k] + " state=" + states[k]); if (Order[k] == SeasonButton.BossFight && states[k] == PeriodState.Opening) RecoveredBossFight.Open(frontend); if (Order[k] == SeasonButton.TeamVS && states[k] == PeriodState.Opening) RecoveredTeamVsPrepare.Open(frontend); if (Order[k] == SeasonButton.WorldBoss && frontend.Services != null && frontend.Services.Season != null && frontend.Services.Season.world_boss_entry != null) { RecoveredSoundManager.PlayOneShot("SE_Tap"); RecoveredWorldBoss.Open(frontend); } if (Order[k] == SeasonButton.Holiday && states[k] == PeriodState.Opening) RecoveredHolidayEvent.Open(frontend); }); } // WorldBossButtonEventHandler.ProceedToPageAsync (0x29097D8): solo exige WorldBossEntry != null; SE_Tap y WorldBossDisplayDialog (sin comprobar Opening)
                buttons[i].SetActive(false);
            }
        }

        public void SetOpen(bool value)
        {
            // Bug 20: la sala privada cuelga de la pagina VS en el port; activar la pagina para ella solo refresca datos (OnlineGameHelper._JoinPrivateRoom -> VSGameManager.RefreshSeasonInfoAsync, sin reconstruir el panel). El resto (loader/home) se aplaza hasta salir de la sala.
            if (value && QuietOpen) { open = true; deferredOpen = true; ActivateChain(); frontend.Services.RefreshSeasonForVersusPanel(); return; }
            deferredOpen = false;
            open = value; if (loader != null) loader.SetPageOpen(value); if (home != null) home.SetOpen(value); if (!value) return; long bt=RecoveredBoot.Begin();
            // Navigation deja inactivo el SeasonPanel (lleva .SeasonPanelPresenter): se activa la cadena hasta la raiz de la pagina.
            ActivateChain();
            refreshedThisOpen = false; frontend.Services.RefreshSeasonForVersusPanel(); RecoveredVsPopupQueue.Offer(frontend); nextTick = 0; RecoveredBoot.End("SeasonPanel.SetOpen",bt);
        }

        private void ActivateChain()
        {
            var root = frontend.Navigation.Pages[MainPage.Versus].Root.transform;
            foreach (var b in buttons) for (var t = b.transform.parent; t != null && t != root; t = t.parent) t.gameObject.SetActive(true);
        }

        // HolidayDisplayButtonStyle.HandleResult: Opening -> modelo de la actividad actual; Incoming -> el de la siguiente. Title.text = entry_title, Title.color = entry_title_color
        // (si no parsea: negro), imagen = NetImage.LoadWithIndicator(entry_cover) solo si cambia la URL, Button.enabled = Opening, tinte closedTint (0.5 gris, del prefab) si no esta abierto.
        private GameObject holidayButton; private string holidayUrl;
        private void ApplyHoliday(GameObject button, PeriodState state)
        {
            var s = frontend.Services; if (s == null || s.Season == null) return;
            var model = RecoveredSeasonData.HolidayModel(s.DynamicConfiguration, state == PeriodState.Opening ? s.Season.activity_id : s.Season.next_activity_id);
            if (model == null) return;
            // HolidayDisplayButtonStyle.hintObj ("Hint") suscrito a VSActivityModel.ShouldShowHint.
            var hint = button.transform.Find("Hint"); if (hint != null) { var act = state == PeriodState.Opening ? RecoveredHolidayEvent.StateOf(s.Season) : null; hint.gameObject.SetActive(act != null && act.ShouldHint); }
            var titleT = button.transform.Find("Title"); var title = titleT == null ? null : titleT.GetComponent<Text>();
            if (title != null)
            {
                object text, color; Color parsed = Color.black;
                title.text = model.TryGetValue("entry_title", out text) ? text as string : "";
                title.color = model.TryGetValue("entry_title_color", out color) && color is string && ColorUtility.TryParseHtmlString((string)color, out parsed) ? parsed : new Color(0, 0, 0, 1);
            }
            var btn = button.GetComponent<Button>(); if (btn != null) { btn.enabled = state == PeriodState.Opening; if (btn.targetGraphic != null) btn.targetGraphic.color = state == PeriodState.Opening ? Color.white : new Color(.5f, .5f, .5f, 1); }
            var raw = button.GetComponent<RawImage>(); object cover = null; if (raw == null || !model.TryGetValue("entry_cover", out cover)) return;
            var image = CoverOf(cover); string url = RecoveredCoverCache.PublicUrl(image);
            if (url == null || (holidayButton == button && holidayUrl == url)) return;
            var cache = frontend.GetComponent<RecoveredCoverCache>(); if (cache == null) { cache = frontend.gameObject.AddComponent<RecoveredCoverCache>(); cache.AllowRemote = Application.isPlaying; }
            var indicator = button.transform.Find("LoadingIndicator");
            if (indicator != null && indicator.GetComponent<RecoveredLoadingIndicator>() == null) indicator.gameObject.AddComponent<RecoveredLoadingIndicator>();
            (button.GetComponent<RecoveredCoverBinding>() ?? button.AddComponent<RecoveredCoverBinding>()).Bind(cache, image, raw, indicator == null ? null : indicator.gameObject, true);
            holidayButton = button; holidayUrl = url;
        }

        private static SongImage CoverOf(object cover)
        {
            var d = cover as Dictionary<string, object>; var r = new SongImage(); if (d == null) return r;
            object uri, urls; if (d.TryGetValue("uri", out uri)) r.uri = uri as string;
            var list = new List<string>(); if (d.TryGetValue("urls", out urls) && urls is IEnumerable && !(urls is string)) foreach (var u in (IEnumerable)urls) if (u is string) list.Add((string)u);
            r.urls = list.ToArray(); return r;
        }

        // PeriodicGameModeButtonStyle.HandleResult (0x2907F50): IncomingNextSeason(2) -> unknownFightSprite (null => oculto); Incoming(1) -> buttonImage.color = closedTint (prefab base_seasonpanel:
        // 3V3 y Boss 0.5 gris, WorldBoss blanco); resto blanco + defaultSprite (el Image del prefab). Sprites unknownFight originales exportados del UI base (BOSSfightrukou-tongyong, shijiebossg).
        private bool overridden; private readonly Sprite[] defaultSprites = new Sprite[4];
        private bool ApplyGameModeStyle(int i, PeriodState state)
        {
            var o = Order[i]; if (o == SeasonButton.Holiday) return false;
            var img = buttons[i].GetComponent<Image>(); if (img == null) return false;
            if (defaultSprites[i] == null) defaultSprites[i] = img.sprite;
            Sprite unknown = overridden ? null : o == SeasonButton.BossFight ? Resources.Load<Sprite>("Recovered606/Sprites/BOSSfightrukou-tongyong") : o == SeasonButton.WorldBoss ? Resources.Load<Sprite>("Recovered606/Sprites/shijiebossg") : null;
            if (state == PeriodState.IncomingNextSeason && unknown == null && !overridden) return true;
            img.sprite = state == PeriodState.IncomingNextSeason && unknown != null ? unknown : defaultSprites[i];
            img.color = state == PeriodState.Incoming && o != SeasonButton.WorldBoss ? new Color(.5f, .5f, .5f, 1f) : Color.white;
            return false;
        }

        private void Update()
        {
            if (deferredOpen && open) { var rm = RecoveredPrivateRoom.Current; if (rm == null || !rm.Engaged) { deferredOpen = false; if (loader != null) loader.SetPageOpen(true); if (home != null) home.SetOpen(true); } }
            if (!open || Time.unscaledTime < nextTick) return;
            nextTick = Time.unscaledTime + 1f;
            var s = frontend.Services; bool refresh = false;
            for (int i = 0; i < 4; i++)
            {
                var r = s.GetPeriodState(Order[i]); states[i] = r.State;
                if (r.State == PeriodState.NeedRefresh) { refresh = true; buttons[i].SetActive(false); continue; }
                if (r.State == PeriodState.NoIncoming) { buttons[i].SetActive(false); continue; }
                bool hide = ApplyGameModeStyle(i, r.State); buttons[i].SetActive(!hide); if (hide) continue;
                if (Order[i] == SeasonButton.Holiday) ApplyHoliday(buttons[i], r.State);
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
