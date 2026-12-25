using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Diagnostic aid (no gameplay effect). Only active when the player is started with:  -bbpc-driver <folder>
    // It runs <folder>/script.txt INSIDE the game: clicks / scroll / drag are sent straight to the EventSystem and
    // screenshots are read from the game's own back buffer. Nothing depends on window focus, on other windows
    // being on top, or on the real mouse/keyboard, so it also works while the user keeps using the PC.
    // Script syntax (same as the MCP): wait S | click X Y [right] | move X Y | drag X1 Y1 X2 Y2 | scroll N | shot LABEL
    //   inspect REGEX [max]                       -> logs matching active objects: path, rect (ref coords), animator clip, sprite, text
    //   clip LABEL SECONDS FPS [target=REGEX] [pad=PX] [max=N]  -> frames to <folder>/<LABEL>/fNNN.png; with target= each frame is cropped
    //       to that object's screen rect (follows it). Spaces are not allowed inside REGEX: use "." instead.
    // Coordinates are window pixels of a 1280x720 reference (origin top-left); `ref W H` changes the reference.
    // key / type are ignored (legacy Input cannot be injected); the game has no Enter handler in the menus.
    // Output: <folder>/status.txt (RUNNING | DONE | ERROR: ..), <folder>/driver.log, <folder>/<label>.png
    public sealed class RecoveredTestDriver : MonoBehaviour
    {
        // Safety net for the "no spins / purchases" rule: clicks whose target hierarchy matches are refused
        // unless the script contains `unsafe on`.
        private static readonly Regex Risky = new Regex("buy|purchase|roulette|lottery|spin|redeem|exchange", RegexOptions.IgnoreCase);
        private string folder; private float refW = 1280f, refH = 720f; private Vector2 pointer; private bool allowRisky;

        public static string FolderFromArgs()
        {
            var args = Environment.GetCommandLineArgs(); int i = Array.IndexOf(args, "-bbpc-driver");
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        public void Begin(string output)
        {
            folder = output; Application.runInBackground = true;
            try { Directory.CreateDirectory(folder); } catch { }
            StartCoroutine(Run());
        }

        private void Log(string line)
        {
            Debug.Log("[BBPC.Driver] " + line);
            try { File.AppendAllText(Path.Combine(folder, "driver.log"), DateTime.Now.ToString("HH:mm:ss.fff") + " " + line + "\n"); } catch { }
        }
        private void Status(string value) { try { File.WriteAllText(Path.Combine(folder, "status.txt"), value); } catch { } }
        private static string InactiveAnc(Transform t) { for (var c = t; c != null; c = c.parent) if (!c.gameObject.activeSelf) return c.name; return "-"; }
        private Vector2 ToScreen(float x, float y) => new Vector2(x * Screen.width / refW, Screen.height - y * Screen.height / refH);
        private static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);

        private IEnumerator WbSimLoop(RecoveredServiceClient svc)
        {
            string rawDone = null;
            for (float t = 0; t < 90f; t += 0.5f)
            {
                var se = svc.Season; long? nw = svc.CurrentServerTimestamp;
                if (se != null && nw.HasValue)
                {
                    long now = nw.Value;
                    if (se.world_boss_entry == null) se.world_boss_entry = new List<RecoveredWorldBossEntry>();
                    if (se.world_boss_entry.Count == 0) se.world_boss_entry.Add(new RecoveredWorldBossEntry { id = "sim", period_id = "sim", season_id = se.season_id });
                    var e = se.world_boss_entry[0]; e.start_ts = now - 60000; e.close_ts = now + 3600000; e.remaining_plays = 3; e.min_rank = 1;
                    // El dialogo WorldBossDisplay relee se.raw (como el original lee su modelo): parchear tambien el JSON crudo, solo driver.
                    if (!string.IsNullOrEmpty(se.raw) && !ReferenceEquals(se.raw, rawDone)) { int wi = se.raw.IndexOf("\"world_boss_entry\"", StringComparison.Ordinal); if (wi >= 0) { string head = se.raw.Substring(0, wi), tail = se.raw.Substring(wi); tail = Regex.Replace(tail, @"""start_ts""\s*:\s*\d+", "\"start_ts\":" + (now - 60000)); tail = Regex.Replace(tail, @"""close_ts""\s*:\s*\d+", "\"close_ts\":" + (now + 3600000)); tail = Regex.Replace(tail, @"""remaining_plays""\s*:\s*\d+", "\"remaining_plays\":3"); se.raw = head + tail; } rawDone = se.raw; }
                    se.player_rank = Math.Max(se.player_rank, 100); if (se.season_id < e.season_id) se.season_id = e.season_id;
                }
                yield return new WaitForSecondsRealtime(0.5f);
            }
        }
        private IEnumerator Run()
        {
            if (!logHooked) { Application.logMessageReceived += OnLogLine; logHooked = true; }
            Status("RUNNING"); pointer = new Vector2(Screen.width * .5f, Screen.height * .5f);
            string path = Path.Combine(folder, "script.txt");
            if (!File.Exists(path)) { Status("ERROR: falta script.txt"); yield break; }
            var steps = new List<string[]>();
            foreach (var raw in File.ReadAllText(path).Split(new[] { ';', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var line = raw.Split('#')[0].Trim(); if (line.Length == 0) continue;
                steps.Add(line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
            }
            Log("script: " + steps.Count + " pasos, ventana " + Screen.width + "x" + Screen.height);
            int n = 0;
            foreach (var s in steps)
            {
                n++; string cmd = s[0].ToLowerInvariant(); IEnumerator step = null;
                try
                {
                    switch (cmd)
                    {
                        case "wait": step = Wait(Mathf.Min(F(s[1]), 60f)); break;
                        case "click": step = Click(ToScreen(F(s[1]), F(s[2])), s.Length > 3 && s[3].ToLowerInvariant() == "right"); break;
                        case "move": pointer = ToScreen(F(s[1]), F(s[2])); Log(n + " move"); break;
                        case "drag": step = Drag(ToScreen(F(s[1]), F(s[2])), ToScreen(F(s[3]), F(s[4]))); break;
                        case "scroll": step = Scroll(F(s[1])); break;
                        case "aa": { var afe = FindObjectOfType<RecoveredFrontend>(); string akey = s[1]; if (afe != null) StartCoroutine(RecoveredAddressables.Ensure(akey, (apk, asc) => { if (asc == null) { Log(n + " aa FAIL " + RecoveredAddressables.LastError); return; } var at = RecoveredUiBuilder.Build(apk, asc, afe.Navigation.Pages[MainPage.Versus].Root.transform, afe.PortraitCamera); var apar = afe.Navigation.Pages[MainPage.Versus].Root; apar.SetActive(true); at.Root.transform.SetAsLastSibling(); var acg = at.Find("Canvas") ?? at.Find(akey); if (acg != null) { acg.transform.SetParent(at.Root.transform, false); var acv = acg.GetComponent<Canvas>(); if (acv != null) { acv.overrideSorting = true; acv.sortingOrder = 1000; } var ar = (RectTransform)acg.transform; ar.anchorMin = Vector2.zero; ar.anchorMax = Vector2.one; ar.offsetMin = ar.offsetMax = Vector2.zero; ar.localScale = Vector3.one; ar.localPosition = new Vector3(ar.localPosition.x, ar.localPosition.y, 0f); } Log(n + " aa OK " + akey); })); step = Wait(F(s.Length > 2 ? s[2] : "60")); break; }
                        case "clearcache": { var cfe = FindObjectOfType<RecoveredFrontend>(); if (cfe != null && cfe.HomeDialogs != null) cfe.HomeDialogs.ShowClearCacheConfirm(s.Length > 1 && s[1] == "go"); Log(n + " clearcache"); step = Wait(3f); break; }
                        case "rewardpreview": { var rfe = FindObjectOfType<RecoveredFrontend>(); if (rfe != null && rfe.HomeDialogs != null) rfe.HomeDialogs.PreviewReward(int.Parse(s[1]), s.Length > 2 ? s[2] : null); Log(n + " rewardpreview"); step = Wait(2f); break; }
                        case "eebtn": { UnityEngine.UI.Button eb = null; foreach (var b in FindObjectsOfType<UnityEngine.UI.Button>()) if (b.name == "EntryEffectButton" && b.gameObject.activeInHierarchy) eb = b; if (eb != null) eb.onClick.Invoke(); Log(n + " eebtn " + (eb != null)); step = Wait(3f); break; }
                        case "eeclick": { string nm = s[1]; int want = s.Length > 2 ? int.Parse(s[2]) : 0, seen = 0; UnityEngine.UI.Button cb = null; foreach (var b in FindObjectsOfType<UnityEngine.UI.Button>()) { if (b.name != nm || !b.gameObject.activeInHierarchy) continue; bool inEe = false; for (var t = b.transform; t != null; t = t.parent) if (t.name.StartsWith("EntryEffectShopDialog") || t.name.StartsWith("BuyEntryEffectInquiryDialog")) { inEe = true; break; } if (!inEe) continue; if (seen++ == want) cb = b; } if (cb != null) cb.onClick.Invoke(); Log(n + " eeclick " + nm + " " + (cb != null)); step = Wait(1.5f); break; }
                        case "opensettings": { var sfe0 = FindObjectOfType<RecoveredFrontend>(); if (sfe0 != null && sfe0.HomeDialogs != null) sfe0.HomeDialogs.ShowSettings(); Log(n + " opensettings"); step = Wait(1f); break; }
                        case "settoggle": { var sd = GameObject.Find("SettingsDialog(Clone)") ?? GameObject.Find("SettingsDialog"); var cb = sd != null ? sd.transform.Find("BgImage/MiniBg/List/" + s[1] + "/Parent/CheckBG") : null; if (cb != null) cb.GetComponent<UnityEngine.UI.Button>().onClick.Invoke(); Log(n + " settoggle " + s[1] + " found=" + (cb != null) + " sound_off=" + PlayerPrefs.GetInt("key_setting_sound_off", 0) + " bgm_off=" + PlayerPrefs.GetInt("key_setting_bgm_off", 0) + " vib_off=" + PlayerPrefs.GetInt("key_setting_vibrate_off", 0)); step = Wait(1f); break; }
                        case "opentasks": { var tfe2 = FindObjectOfType<RecoveredFrontend>(); if (tfe2 != null && tfe2.HomeDialogs != null) tfe2.HomeDialogs.ShowPeriodicTasks(); Log(n + " opentasks"); step = Wait(1f); break; }
                        case "holiday": { var hfe = FindObjectOfType<RecoveredFrontend>(); var hs = hfe != null ? hfe.Services : null; if (hs != null && hs.Season != null) { var hm = RecoveredSeasonData.HolidayModel(hs.DynamicConfiguration, hs.Season.activity_id); Log(n + " holiday activity_id=" + hs.Season.activity_id + " close=" + hs.Season.activity_close_ts + " next=" + hs.Season.next_activity_id + " now=" + hs.CurrentServerTimestamp + " model=" + (hm == null ? "null" : string.Join(",", new List<string>(hm.Keys).ToArray()))); if (hm != null) { object mw; if (hm.TryGetValue("main_window", out mw)) { var d = mw as Dictionary<string, object>; object an; if (d != null && d.TryGetValue("android", out an)) Log(n + " main_window " + d["name"] + " " + ((an as Dictionary<string, object>)["url"])); } } } else Log(n + " holiday: sin Season"); step = Wait(1f); break; }
                        case "holidayfetch": { var ffe = FindObjectOfType<RecoveredFrontend>(); if (ffe != null) StartCoroutine(RecoveredHolidayEvent.CaptureReads(ffe)); Log(n + " holidayfetch"); step = Wait(40f); break; } // Dev: solo GET (tasks/rewards por type) -> server_replies
                        case "holidaysim": { var sfe = FindObjectOfType<RecoveredFrontend>(); RecoveredHolidayEvent.CloseCurrent(); if (sfe != null) RecoveredHolidayEvent.OpenSim(sfe, s.Length > 1 ? s[1] : "halloween", s.Length > 2 ? int.Parse(s[2]) : -1); Log(n + " holidaysim"); step = Wait(6f); break; } // holidaysim [halloween|xmas] [saldo]
                        case "holidayopen": { var ofe = FindObjectOfType<RecoveredFrontend>(); RecoveredHolidayEvent.CloseCurrent(); if (ofe != null) RecoveredHolidayEvent.Open(ofe); Log(n + " holidayopen"); step = Wait(8f); break; } // dialogo del evento vigente, solo GET
                        case "triallist": { if (!Debug.isDebugBuild) break; var lfe = FindObjectOfType<RecoveredFrontend>(); RecoveredTrialList.SimFile = System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim/trial_list.json"); RecoveredTrial.OfferSim(lfe, true); Log(n + " triallist (sim)"); step = Wait(6f); break; }
                        case "teamvs": { var tvf = FindObjectOfType<RecoveredFrontend>(); if (Debug.isDebugBuild && s.Length > 1 && (s[1] == "sim" || s[1] == "sim29" || s[1] == "sim29pk")) { RecoveredTeamVsMatch.SimRoom = s[1] == "sim29pk" ? "teamvs_room_s29pk" : "teamvs_room_1040"; RecoveredTeamVsMatch.SimProcess = s[1] == "sim29pk" ? "teamvs_s29pk" : "teamvs"; RecoveredTeamVsPrepare.SimFile = System.IO.Path.Combine(Application.streamingAssetsPath, s[1] != "sim" ? "Recovered606/Sim/teamvs_info_s29.json" : "Recovered606/Sim/teamvs_info.json"); RecoveredTeamVsMatch.SimRoomDelay = s.Length > 2 && s[2] == "noroom" ? -1f : 6f; } RecoveredTeamVsPrepare.Open(tvf); Log(n + " teamvs"); step = Wait(6f); break; }
                        case "trialresultreal": { if (!Debug.isDebugBuild) break; var qfe = FindObjectOfType<RecoveredFrontend>(); var ll = RecoveredTrialList.LastLevels; if (ll != null && ll.Length > 0) RecoveredTrialResult.Show(qfe, ll[0], 3000, 3); Log(n + " trialresultreal niveles=" + (ll != null ? ll.Length : 0)); step = Wait(4f); break; }
                        case "trialresult": { if (!Debug.isDebugBuild) break; var rfe = FindObjectOfType<RecoveredFrontend>(); var renv = SongCatalog.Read<RecoveredTrialList.Env>(System.IO.File.ReadAllText(System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim/trial_list.json"))); RecoveredTrialResult.Show(rfe, renv.data.levels[0], 2947, 3); Log(n + " trialresult (sim, score del report grabado)"); step = Wait(4f); break; }
                        case "trialopen": { var ofe = FindObjectOfType<RecoveredFrontend>(); RecoveredTrialList.DebugOpenReal(ofe); Log(n + " trialopen (lista real)"); step = Wait(6f); break; }
                        case "trialenter": { int ti = 0; if (s.Length > 1) int.TryParse(s[1], out ti); RecoveredTrialList.DebugEnter(ti); Log(n + " trialenter " + ti); step = Wait(3f); break; }
                        case "seasonsim": { if (!Debug.isDebugBuild) break; var fss = FindObjectOfType<RecoveredFrontend>(); bool okss = fss.Services.Season == null && fss.Services.DebugSeasonFromFile(Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim/bossfight_week_20261213_battle_season.json")); Log(n + " seasonsim " + okss); break; }
                        case "trialsim": { if (!Debug.isDebugBuild) break; RecoveredTrialBattle.SimProcessFile = System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim/trial_process.json"); Log(n + " trialsim (process grabado con 8 god_effects type 1)"); break; }
                        case "trialown": { if (!Debug.isDebugBuild) break; int to = 0; if (s.Length > 1) int.TryParse(s[1], out to); var tl = RecoveredTrialList.LastLevels; RecoveredTrialBattle.SimOwnRoles = tl != null && to >= 0 && to < tl.Length && tl[to].record_info != null ? tl[to].record_info.battle_bfs : null; Log(n + " trialown " + to + " (SIMULACION: equipo propio = roles del maker de ese nivel) roles=" + (RecoveredTrialBattle.SimOwnRoles != null ? RecoveredTrialBattle.SimOwnRoles.Length : 0)); step = Wait(0.5f); break; }
                        case "trialaccept": { RecoveredTrialList.DebugAccept(); Log(n + " trialaccept"); step = Wait(1f); break; }
                        case "trialstart": { var sfe = FindObjectOfType<RecoveredFrontend>(); try { sfe.PlayRoom.StartPreparedPlayback(); Log(n + " trialstart (equivale a pulsar play)"); } catch (System.Exception ex) { Log(n + " trialstart fallo: " + ex.Message); } step = Wait(2f); break; }
                        case "trialprepare": { if (!Debug.isDebugBuild) break; RecoveredTrial.OfferSimPrepare(FindObjectOfType<RecoveredFrontend>()); Log(n + " trialprepare (sim)"); step = Wait(3f); break; }
                        case "trialpopup": { if (!Debug.isDebugBuild) { Log(n + " trialpopup solo Development Build"); break; } var tfe = FindObjectOfType<RecoveredFrontend>(); RecoveredTrial.OfferSim(tfe); Log(n + " trialpopup (entrada grabada, sin red)"); step = Wait(3f); break; }
                        case "holidaypopup": { var pfe2 = FindObjectOfType<RecoveredFrontend>(); if (pfe2 != null) RecoveredHolidayEvent.OfferPopupSim(pfe2, s.Length > 1 ? s[1] : "halloween"); Log(n + " holidaypopup"); step = Wait(8f); break; }
                        case "holidaydraw": { int hp = 0; int.TryParse(s.Length > 1 ? s[1] : "0", out hp); if (RecoveredHolidayEvent.Current != null) RecoveredHolidayEvent.Current.SimDraw(hp); Log(n + " holidaydraw " + hp); step = Wait(2f); break; }
                        case "holidaydecor": { int hd = 0; int.TryParse(s.Length > 1 ? s[1] : "0", out hd); if (RecoveredHolidayEvent.Current != null) RecoveredHolidayEvent.Current.SimDecor(hd); Log(n + " holidaydecor " + hd); step = Wait(1f); break; } // decoracion en el centro, sin POST
                        case "holidaycell": { int hc = 0; int.TryParse(s.Length > 1 ? s[1] : "0", out hc); if (RecoveredHolidayEvent.Current != null) RecoveredHolidayEvent.Current.SimCell(hc); Log(n + " holidaycell " + hc); step = Wait(1f); break; } // vista previa de una celda, sin POST
                        case "openpass": { var pfe = FindObjectOfType<RecoveredFrontend>(); if (pfe != null && pfe.HomeDialogs != null) pfe.HomeDialogs.ShowBattlePass(); Log(n + " openpass"); step = Wait(1f); break; }
                        case "vsscroll": { UnityEngine.UI.ScrollRect sc2 = null; foreach (var r in FindObjectsOfType<UnityEngine.UI.ScrollRect>()) if (r.name == "RewardScroll" && r.transform.parent != null && r.transform.parent.parent != null && r.transform.parent.parent.name == "VSPassDialog") sc2 = r; if (sc2 != null) { sc2.StopMovement(); sc2.content.anchoredPosition = new Vector2(0, F(s[1])); } Log(n + " vsscroll " + (sc2 != null)); step = Wait(1.5f); break; }
                        case "vsbuy": { UnityEngine.UI.Button bb = null; foreach (var b in FindObjectsOfType<UnityEngine.UI.Button>()) if (b.transform.parent != null && b.transform.parent.name == "NextByDiamond" && b.gameObject.activeInHierarchy) bb = b; if (bb != null) bb.onClick.Invoke(); Log(n + " vsbuy " + (bb != null)); step = Wait(2f); break; }
                        case "passscroll": { var sr = GameObject.Find("BattlePassDialog(Clone)") ?? GameObject.Find("BattlePassDialog"); var sc = sr == null ? null : sr.transform.Find("Rewards/RewardScroll").GetComponent<UnityEngine.UI.ScrollRect>(); if (sc != null) sc.verticalNormalizedPosition = F(s[1]); Log(n + " passscroll " + (sc != null)); step = Wait(1f); break; }
                        case "shopgoto": { UnityEngine.UI.ScrollRect gsr = null; foreach (var cand in FindObjectsOfType<UnityEngine.UI.ScrollRect>()) if (cand.content != null && cand.content.Find("RafflePanel") != null) gsr = cand; var gslot = gsr != null ? gsr.content.Find(s[1]) as RectTransform : null; if (gslot != null) { var cc = new Vector3[4]; var sc2 = new Vector3[4]; gsr.content.GetWorldCorners(cc); gslot.GetWorldCorners(sc2); float sy = gsr.content.lossyScale.y; var ap = gsr.content.anchoredPosition; ap.y = (cc[1].y - sc2[1].y) / sy - (s.Length > 2 ? F(s[2]) : 60f); gsr.content.anchoredPosition = ap; } Log(n + " shopgoto " + s[1] + " " + (gslot != null)); step = Wait(1.5f); break; }
                        case "passclaimsim": { string body = "{\"status\":1,\"data\":{\"reward\":{\"type\":1,\"quantity\":100}}}"; var parsed = RecoveredReadContracts.ReadBattlePassRewardResult(body); var pcf = FindObjectOfType<RecoveredFrontend>(); Log(n + " passclaimsim rewards=" + parsed.rewards.Length + " type=" + parsed.rewards[0].type + " q=" + parsed.rewards[0].quantity); if (pcf != null && pcf.HomeDialogs != null) pcf.HomeDialogs.PreviewReward(parsed.rewards[0].type, parsed.rewards[0].quantity.ToString()); step = Wait(2f); break; }
                        case "shopclick": { UnityEngine.UI.Button ck = null; foreach (var cand in FindObjectsOfType<UnityEngine.UI.ScrollRect>()) if (cand.content != null && cand.content.Find("RafflePanel") != null) { var sl = cand.content.Find(s[1]); if (sl != null) foreach (var bb2 in sl.GetComponentsInChildren<UnityEngine.UI.Button>()) if (bb2.interactable && (ck == null || bb2.name == "Button")) { ck = bb2; if (bb2.name == "Button") break; } if (ck != null) Log(n + " shopclick btn=" + ck.name + " listeners=" + ck.onClick.GetPersistentEventCount()); } if (ck != null) ck.onClick.Invoke(); Log(n + " shopclick " + s[1] + " " + (ck != null)); step = Wait(3f); break; }
                        case "scrollshop": { UnityEngine.UI.ScrollRect ssr = null; foreach (var cand in FindObjectsOfType<UnityEngine.UI.ScrollRect>()) if (cand.content != null && cand.content.Find("RafflePanel") != null) ssr = cand; if (ssr != null) ssr.verticalNormalizedPosition = F(s[1]); Log(n + " scrollshop " + (ssr != null)); step = Wait(1f); break; }
                        case "shot": step = Shot(s.Length > 1 ? s[1] : "shot" + n); break;
                        case "inspect": step = Inspect(s[1], s.Length > 2 ? (int)F(s[2]) : 12); break;
                        case "clip": step = Clip(s); break;
                        case "ref": refW = F(s[1]); refH = F(s[2]); break;
                        case "openchoose": { var cfe = FindObjectOfType<RecoveredFrontend>(); if (cfe != null) RecoveredRenameDialog.OpenChoose(cfe, null); Log(n + " openchoose"); step = Wait(2f); break; }
                        case "openframes": { var ffe2 = FindObjectOfType<RecoveredFrontend>(); if (ffe2 != null) RecoveredNameFrameDialog.Open(ffe2, null); Log(n + " openframes"); step = Wait(4f); break; }
                        case "skinsinfo": { var ife = FindObjectOfType<RecoveredFrontend>(); if (ife != null) RecoveredRenameDialog.Info(ife, RecoveredLocalization.Text("percentage_notify", "Instruction"), RecoveredLocalization.Text("bf_introduction", ""), true); Log(n + " skinsinfo"); step = Wait(2f); break; }
                        case "raffledraw": { string bn = s.Length > 1 && s[1] == "10" ? "10Button" : "1Button"; UnityEngine.UI.Button db = null; foreach (var cand in FindObjectsOfType<UnityEngine.UI.Button>()) if (cand.name == bn && cand.gameObject.activeInHierarchy && cand.interactable && cand.transform.parent != null && cand.transform.parent.name == "ButtonsContainer") { db = cand; break; } if (db != null) db.onClick.Invoke(); Log(n + " raffledraw " + bn + " " + (db != null)); step = Wait(6f); break; }
                        case "roomdecor": { var rdp = FindObjectOfType<RecoveredPrivateRoom>(); if (rdp != null) rdp.DebugOpenDecor(); Log(n + " roomdecor " + (rdp != null)); step = Wait(3f); break; }
                        case "roomsongs": { var rsp = FindObjectOfType<RecoveredPrivateRoom>(); if (rsp != null) rsp.DebugOpenSongs(); Log(n + " roomsongs " + (rsp != null)); step = Wait(3f); break; }
                        case "frienddelete": { var fdd = FindObjectOfType<RecoveredFriendsDialog>(); if (fdd != null) fdd.TestAskDelete(); Log(n + " frienddelete " + (fdd != null)); step = Wait(3f); break; }
                        case "friendcreate": { var fdc = FindObjectOfType<RecoveredFriendsDialog>(); if (fdc != null) fdc.TestInviteFirst(); Log(n + " friendcreate " + (fdc != null)); step = Wait(3f); break; }
                        case "openrename": { var rfe2 = FindObjectOfType<RecoveredFrontend>(); if (rfe2 != null) RecoveredRenameDialog.OpenRename(rfe2, null); Log(n + " openrename"); step = Wait(2f); break; }
                        case "settext": { foreach (var inf in FindObjectsOfType<UnityEngine.UI.InputField>()) if (inf.name == "InputField") inf.text = s[1]; Log(n + " settext " + s[1]); step = Wait(1f); break; }
                        case "starbooster": { var vh = FindObjectOfType<RecoveredVsHome>(); if (vh != null) vh.OpenStarBoosterDialog(); Log(n + " starbooster " + (vh != null)); step = Wait(2f); break; }
                        case "udpprobe": { var pr1 = FindObjectOfType<RecoveredPrivateRoom>(); if (pr1 != null) pr1.DebugUdpProbe(); Log(n + " udpprobe " + (pr1 != null)); step = Wait(1f); break; }
                        case "roomteam": { var prt = FindObjectOfType<RecoveredPrivateRoom>(); if (prt != null) prt.DebugClickTeam(); Log(n + " roomteam " + (prt != null)); step = Wait(4f); break; }
                        case "roombattle": { var prb = FindObjectOfType<RecoveredPrivateRoom>(); if (prb != null) prb.DebugBattle(s.Length > 1 ? s[1] : "left"); Log(n + " roombattle " + (prb != null)); step = Wait(2f); break; }
                        case "clickname": { int nb = 0; foreach (var cb in FindObjectsOfType<UnityEngine.UI.Button>()) if (cb.name == (s.Length > 1 ? s[1] : "") && cb.gameObject.activeInHierarchy) { if (!allowRisky && Risky.IsMatch(PathOf(cb.gameObject))) { Log("clickname BLOQUEADO (regla sin giros/compras): " + PathOf(cb.gameObject)); continue; } cb.onClick.Invoke(); nb++; } Log(n + " clickname " + (s.Length > 1 ? s[1] : "") + " x" + nb); step = Wait(3f); break; }
                        case "vs1042": { if (!Debug.isDebugBuild) { Log(n + " vs1042 solo Development Build"); break; } var rb = FindObjectOfType<RecoveredRoomBattle>(); var fe2 = FindObjectOfType<RecoveredFrontend>(); if (rb == null) { Log(n + " vs1042: sin RecoveredRoomBattle"); break; } long nowMs = fe2.Services != null && fe2.Services.CurrentServerTimestamp.HasValue ? fe2.Services.CurrentServerTimestamp.Value : System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(); rb.OnWs(1042, "{\"type\":1042,\"payload\":{\"event_detail\":{\"start_ts\":" + (nowMs + 4000) + "}}}"); Log(n + " vs1042 (IN 1042 simulado, start_ts=ahora+4 s)"); step = Wait(1f); break; }
                        case "vs1040": { if (!Debug.isDebugBuild) { Log(n + " vs1040 solo Development Build"); break; } var fe1 = FindObjectOfType<RecoveredFrontend>(); string f1 = System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim/" + (s.Length > 1 ? s[1] : "ws_1040_in_vs_asset.json")); RecoveredRoomBattle.SimFrom1040(fe1, System.IO.File.ReadAllText(f1)); Log(n + " vs1040 (IN 1040 grabado, sin red)"); step = Wait(1f); break; }
                        case "leaveroom": { var prl = FindObjectOfType<RecoveredPrivateRoom>(); if (prl != null) prl.LeaveWithArena(true); Log(n + " leaveroom " + (prl != null)); step = Wait(3f); break; } // sale de la sala (POST room/quit permitido)
                        case "createroom": { var pr0 = FindObjectOfType<RecoveredPrivateRoom>(); if (pr0 != null) pr0.CreateThen(null); Log(n + " createroom " + (pr0 != null)); step = Wait(3f); break; } // crea sala privada de prueba (POST room/create real; luego se sale con la partida)
                        case "bossfight": { var bfe = FindObjectOfType<RecoveredFrontend>(); RecoveredSeasonPanel.QuietOpen = true; try { bfe.Navigation.Select(MainPage.Versus); } finally { RecoveredSeasonPanel.QuietOpen = false; } RecoveredBossFight.Open(bfe); Log(n + " bossfight open"); step = Wait(1f); break; }
                        case "bossmatch": { if (RecoveredBossFight.Current != null) RecoveredBossFight.Current.DriverMatch(); Log(n + " bossmatch"); step = Wait(1f); break; }
                        case "bossrelic": { if (RecoveredBossFight.Current != null) RecoveredBossFight.Current.DriverRelic(s.Length > 1 ? s[1] : ""); Log(n + " bossrelic"); step = Wait(1f); break; } // bossrelic [open|use10]: clic en RelicUsageButton / Use10 del dialogo (solo Dev)
                        case "bossguest": { if (RecoveredBossFight.Current != null) RecoveredBossFight.Current.DriverGuest(); Log(n + " bossguest"); break; }
                        case "bossws": { if (!Debug.isDebugBuild || RecoveredBossFight.Current == null) break; RecoveredBossFight.Current.DriverWs(s[1]); Log(n + " bossws " + s[1]); step = Wait(1.5f); break; } // inyecta lineas IN (bossfight_ws.log) en OnWs; ROOMID = sala actual
                        case "wsinject": { if (!Debug.isDebugBuild) break; string tgt = s.Length > 2 ? s[2] : "auto"; int nl = 0; foreach (var ln in System.IO.File.ReadAllLines(s[1])) { if (ln.Trim().Length < 3) continue; nl++; if (tgt == "room" || (tgt == "auto" && RecoveredPrivateRoom.Current != null)) RecoveredPrivateRoom.Current.DriverWs(ln); else if ((tgt == "boss" || tgt == "auto") && RecoveredBossFight.Current != null) RecoveredBossFight.Current.DriverWs(s[1]); else RecoveredWebSocket.DriverIn(ln); if (tgt == "boss" || (tgt == "auto" && RecoveredPrivateRoom.Current == null && RecoveredBossFight.Current != null)) break; } Log(n + " wsinject " + s[1] + " " + tgt + " lineas=" + nl); step = Wait(2f); break; } // inyecta lineas IN (una por linea) en la sala privada / BossFight / WS de app
                        case "bossassault": { if (RecoveredBossFight.Current != null) RecoveredBossFight.Current.DriverAssault(); Log(n + " bossassault"); step = Wait(6f); break; }
                        case "bosscancel": { if (RecoveredBossFight.Current != null) RecoveredBossFight.Current.DriverCancel(); Log(n + " bosscancel"); step = Wait(1f); break; }
                        case "deadbtns": { DeadButtons(s.Length > 1 ? s[1] : "x"); Log(n + " deadbtns"); step = Wait(0.3f); break; }
                        case "worldboss": { var wfe = FindObjectOfType<RecoveredFrontend>(); RecoveredWorldBoss.Open(wfe); Log(n + " worldboss open"); step = Wait(1f); break; }
                        case "themedopen": { var tfe = FindObjectOfType<RecoveredFrontend>(); bool tok = tfe != null && tfe.ShopScreen != null && tfe.ShopScreen.DebugOpenThemed(s.Length > 1 ? (int)F(s[1]) : 0); Log(n + " themedopen " + tok); step = Wait(3f); break; }
                        case "themedcenter": { var tfe3 = FindObjectOfType<RecoveredFrontend>(); var td3 = tfe3 != null && tfe3.ShopScreen != null ? tfe3.ShopScreen.ThemedForDebug : null; if (td3 != null && Debug.isDebugBuild) td3.DebugCenter(s.Length > 1 ? (int)F(s[1]) : 1, s.Length > 2 ? (int)F(s[2]) : 50); Log(n + " themedcenter"); step = Wait(2f); break; }
                        case "themedskip": { var tfe4 = FindObjectOfType<RecoveredFrontend>(); var td4 = tfe4 != null && tfe4.ShopScreen != null ? tfe4.ShopScreen.ThemedForDebug : null; if (td4 != null && Debug.isDebugBuild) td4.DebugSkip(); Log(n + " themedskip"); step = Wait(2f); break; }
                        case "themedexplain": { var tfe5 = FindObjectOfType<RecoveredFrontend>(); var td5 = tfe5 != null && tfe5.ShopScreen != null ? tfe5.ShopScreen.ThemedForDebug : null; if (td5 != null && Debug.isDebugBuild) td5.DebugExplain(); Log(n + " themedexplain"); step = Wait(2f); break; }
                        case "themeddraw": { var tfe2 = FindObjectOfType<RecoveredFrontend>(); var td = tfe2 != null && tfe2.ShopScreen != null ? tfe2.ShopScreen.ThemedForDebug : null; if (td != null && Debug.isDebugBuild) td.DebugDraw(s.Length > 1 ? (int)F(s[1]) : 1); Log(n + " themeddraw"); step = Wait(2f); break; }
                        case "allbf": { var abf = FindObjectOfType<RecoveredFrontend>(); bool ok = abf != null && abf.ShopScreen != null && abf.ShopScreen.DebugOpenAllBf(s.Length > 1 && s[1] == "premium"); Log(n + " allbf " + ok); step = Wait(2f); break; }
                        case "wbsim": { if (!Debug.isDebugBuild) { Log(n + " wbsim solo Development Build"); break; } var wsf = FindObjectOfType<RecoveredFrontend>(); RecoveredWorldBossBattle.SimFrom1040(wsf, System.IO.File.ReadAllText(System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim/ws_1040_in_worldboss.json"))); Log(n + " wbsim (IN 1040 grabado, sin red)"); step = Wait(1f); break; }
                        case "wbws": { if (!Debug.isDebugBuild) { Log(n + " wbws solo Development Build"); break; } RecoveredWorldBoss.OpenLocal(FindObjectOfType<RecoveredFrontend>(), s.Length > 1 ? s[1] : "ws://127.0.0.1:8772/ws"); Log(n + " wbws"); step = Wait(1f); break; }
                        case "wbend": { if (!Debug.isDebugBuild) { Log(n + " wbend solo Development Build"); break; } var wef = FindObjectOfType<RecoveredFrontend>(); string sd = System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim"); RecoveredWorldBossBattle.SimEndFrom(wef, System.IO.File.ReadAllText(System.IO.Path.Combine(sd, "ws_1040_in_worldboss.json")), System.IO.File.ReadAllText(System.IO.Path.Combine(sd, "ws_1131_in_worldboss.json"))); Log(n + " wbend (IN 1040 + IN 1131 grabados)"); step = Wait(1f); break; }
                        case "wbfx": { if (RecoveredWorldBossBattle.Current != null) RecoveredWorldBossBattle.Current.ReplayWin(); Log(n + " wbfx"); step = Wait(0.2f); break; }
                        case "wbopen": { RecoveredWorldBoss.Open(FindObjectOfType<RecoveredFrontend>()); Log(n + " wbopen"); step = Wait(2f); break; }
                        case "wbinfo": { if (RecoveredWorldBoss.Current != null) RecoveredWorldBoss.Current.ShowInfo(); Log(n + " wbinfo"); step = Wait(1f); break; }
                        case "wblb": { if (RecoveredWorldBoss.Current != null) RecoveredWorldBoss.Current.ShowLeaderboard(); Log(n + " wblb"); step = Wait(1f); break; }
                        case "wblbtab": { if (RecoveredWorldBossLeaderboard.Current != null) RecoveredWorldBossLeaderboard.Current.SelectTabPublic(1); Log(n + " wblbtab"); step = Wait(1f); break; }
                        case "wblbdump": { if (RecoveredWorldBossLeaderboard.Current != null) RecoveredWorldBossLeaderboard.Current.Dump(); Log(n + " wblbdump"); step = Wait(0.5f); break; }
                        case "wbgo": { if (RecoveredWorldBoss.Current != null) RecoveredWorldBoss.Current.GoNow(); Log(n + " wbgo"); step = Wait(1f); break; }
                        case "wbleave": { if (RecoveredWorldBoss.Current != null) RecoveredWorldBoss.Current.StartCoroutine(RecoveredWorldBoss.Current.Leave()); Log(n + " wbleave"); step = Wait(1f); break; }
                        case "bossleave": { if (RecoveredBossFight.Current != null) RecoveredBossFight.Current.StartCoroutine(RecoveredBossFight.Current.Leave()); Log(n + " bossleave"); step = Wait(1f); break; }
                        case "vsload": { if (!Debug.isDebugBuild) { Log(n + " vsload solo Development Build"); break; } var fel = FindObjectOfType<RecoveredFrontend>(); RecoveredRoomBattle.SimLoading(fel, s.Length > 1 ? int.Parse(s[1]) : 2); Log(n + " vsload (pantalla de carga VS simulada)"); step = Wait(0.5f); break; }
                        case "vs1210": { if (!Debug.isDebugBuild) { Log(n + " vs1210 solo Development Build"); break; } var f12 = FindObjectOfType<RecoveredFrontend>(); if (!f12.PlayRoom.UsedBotplay) { Log(n + " vs1210 exige botplay on (evita reportes reales)"); break; } string d12 = System.Environment.GetEnvironmentVariable("BBPC_SIM_DIR") ?? ""; string k12 = s.Length > 1 ? s[1] : "1"; var b12 = RecoveredRoomBattle.CreateSimFrom1210(f12, System.IO.File.ReadAllText(System.IO.Path.Combine(d12, "ws_1210_" + k12 + ".json")), System.IO.File.ReadAllText(System.IO.Path.Combine(d12, "process_resource_v2_" + k12 + ".json"))); if (b12 != null) b12.StartSim(); Log(n + " vs1210 " + k12); step = Wait(0.5f); break; }
                        case "vsmatch": { if (!Debug.isDebugBuild) { Log(n + " vsmatch solo Development Build"); break; } var fm = FindObjectOfType<RecoveredFrontend>(); bool simm = s.Length > 1 && (s[1] == "sim" || s[1] == "simws"); RecoveredVsMatch.SimWs = simm && s[1] == "simws"; /* simws: rama WS contra tools\legacy\match_ws_sim.py */ if (simm && s.Length > 2) RecoveredVsMatch.SimKey = s[2]; /* vsmatch sim s29: Sim/ws_1210_s29.json + process_resource_v2_s29.json */ RecoveredVsMatch.Open(fm, simm ? (System.Environment.GetEnvironmentVariable("BBPC_SIM_DIR") ?? System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim")) : null); Log(n + " vsmatch " + (simm ? "sim" : "real")); step = Wait(1f); break; }
                        case "vsrivalleft": { var vh = FindObjectOfType<RecoveredVsHud>(); if (vh != null) vh.SetRivalLeft(); Log(n + " vsrivalleft " + (vh != null)); step = Wait(0.5f); break; }
                        case "vscancel": { RecoveredVsMatch.Cancel(); Log(n + " vscancel"); step = Wait(0.5f); break; }
                        case "vsloadhold": { RecoveredRoomBattle.DebugLoadHold = s.Length > 1 ? F(s[1]) : 0f; Log(n + " vsloadhold " + RecoveredRoomBattle.DebugLoadHold); break; }
                        case "summonwait": { var fw = FindObjectOfType<RecoveredFrontend>(); RecoveredBeingSummoned.Show(fw); Log(n + " summonwait"); step = Wait(2f); break; }
                        case "summoncancel": { var cb = GameObject.Find("CancelButton"); if (cb != null && cb.TryGetComponent<UnityEngine.UI.Button>(out var cbb)) cbb.onClick.Invoke(); Log(n + " summoncancel " + (cb != null)); step = Wait(2f); break; }
                        case "summoninv": { var fs = FindObjectOfType<RecoveredFrontend>(); RecoveredSummon.ShowInvitation(fs); Log(n + " summoninv"); step = Wait(1f); break; }
                        case "godlb": { if (!Debug.isDebugBuild) { Log(n + " godlb solo Development Build"); break; } var fg = FindObjectOfType<RecoveredFrontend>(); bool sg = s.Length > 1 && s[1] == "sim"; RecoveredGodLeaderboard.Open(fg, sg ? (System.Environment.GetEnvironmentVariable("BBPC_SIM_DIR") ?? "") + "/summon_leaderboard.json" : null); Log(n + " godlb " + (sg ? "sim" : "real")); step = Wait(3f); break; }
                        case "relicbtn": { var rb = FindObjectsOfType<Button>(true); foreach (var b in rb) if (b.name == "RelicUsageButton") { b.onClick.Invoke(); Log(n + " relicbtn click"); break; } step = Wait(2f); break; }
                        case "onlinealert": { RecoveredOnlineAlert.ShowGameInterrupted(FindObjectOfType<RecoveredFrontend>(), () => Log("onlinealert OK pulsado")); Log(n + " onlinealert"); step = Wait(1.5f); break; }
                        case "rankchange": { var fr = FindObjectOfType<RecoveredFrontend>(); bool upc = s.Length < 2 || s[1] == "up"; if (upc) RecoveredRankChange.Show(fr, 300, 2, 300, 1); else RecoveredRankChange.Show(fr, 400, 3, 300, 1); Log(n + " rankchange " + (upc ? "up" : "down")); step = Wait(1.2f); break; }
                        case "rankrevive": { var fv = FindObjectOfType<RecoveredFrontend>(); RecoveredRankRevive.Show(fv, s.Length > 1 && s[1] == "ok", 3, 2, null); Log(n + " rankrevive"); step = Wait(1f); break; }
                        case "rankstar": { var fo = FindObjectOfType<RecoveredFrontend>(); var pg = fo.Navigation.Pages[MainPage.Versus]; var go = pg.Find("StarLight" + (s.Length > 2 ? s[2] : "0")); RecoveredRankBarAnim.PlayStar(go, s.Length > 1 && s[1] == "up"); Log(n + " rankstar " + (go != null)); break; }
                        case "career": { var fc = FindObjectOfType<RecoveredFrontend>(); int cl = s.Length > 1 && s[1] == "healer" ? 2 : s.Length > 1 && s[1] == "attacker" ? 3 : 1; RecoveredCareerDialog.Show(fc, cl); Log(n + " career " + cl); step = Wait(1f); break; }
                        case "rankshield": { var fo2 = FindObjectOfType<RecoveredFrontend>(); var pg2 = fo2.Navigation.Pages[MainPage.Versus]; var df = pg2.Find("Defence" + (s.Length > 1 ? s[1] : "0")); RecoveredRankBarAnim.PlayDefend(df); Log(n + " rankshield " + (df != null)); break; }
                        case "relichint": { var fh = FindObjectOfType<RecoveredFrontend>(); RecoveredRelicNotEnough.Show(fh, s.Length > 1 ? int.Parse(s[1]) : 3, s.Length > 2 ? int.Parse(s[2]) : 1); Log(n + " relichint"); step = Wait(1f); break; }
                        case "vssim": { if (!Debug.isDebugBuild) { Log(n + " vssim solo Development Build"); break; } var fev = FindObjectOfType<RecoveredFrontend>(); if (s.Length < 2 || s[1] != "song") { RecoveredVsMatch.SimWs = false; RecoveredVsMatch.SimKey = s.Length > 1 ? s[1] : "s29"; RecoveredVsMatch.Open(fev, System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim")); Log(n + " vssim 1210 grabado " + RecoveredVsMatch.SimKey); step = Wait(1f); break; } /* `vssim song [1|2]`: antiguo, sobre la cancion de freeplay en curso */ if (!fev.PlayRoom.UsedBotplay) { Log(n + " vssim exige botplay on (evita reportes reales)"); break; } int ptv = s.Length > 2 ? int.Parse(s[2]) : 1; var bsim = RecoveredRoomBattle.CreateSim(fev, ptv); bsim.StartSim(); Log(n + " vssim playType=" + ptv); step = Wait(0.5f); break; }
                        case "emoedit": { var pre = FindObjectOfType<RecoveredPrivateRoom>(); if (pre != null) pre.DebugEmoEdit(s.Length > 1 ? s[1] : ""); Log(n + " emoedit " + (s.Length > 1 ? s[1] : "open")); step = Wait(2f); break; } // editor de emojis de sala: my|shop|pin|hide|buy|confirm|close
                        case "roomsend": { var prs = FindObjectOfType<RecoveredPrivateRoom>(); if (prs != null) prs.DebugSendEmoji(); Log(n + " roomsend " + (prs != null)); step = Wait(0.3f); break; }
                        case "roomemoji": { var pr = FindObjectOfType<RecoveredPrivateRoom>(); if (pr != null) pr.DebugSimulateEmoji(); Log(n + " roomemoji " + (pr != null)); step = Wait(0.3f); break; }
                        case "battleemoji": { var be = FindObjectOfType<RecoveredBattleEmoji>(); if (be != null) be.DebugSendFirst(); Log(n + " battleemoji " + (be != null)); step = Wait(0.3f); break; }
                        case "rclick": { UnityEngine.UI.Button best = null; int bo = int.MinValue, want = s.Length > 2 ? int.Parse(s[2]) : -1, seen = 0; foreach (var b in FindObjectsOfType<UnityEngine.UI.Button>()) if (b.name == s[1] && b.gameObject.activeInHierarchy) { var cvb = b.GetComponentInParent<Canvas>(); int so = cvb != null ? cvb.sortingOrder : 0; if (want >= 0) { if (seen++ == want) { best = b; break; } } else if (so > bo) { bo = so; best = b; } } if (best == null) { Log(n + " rclick " + s[1] + " no encontrado"); step = Wait(0.5f); break; } var rt2 = (RectTransform)best.transform; var cv2 = best.GetComponentInParent<Canvas>(); var cam2 = cv2 != null && cv2.renderMode != RenderMode.ScreenSpaceOverlay ? cv2.worldCamera : null; var sp2 = RectTransformUtility.WorldToScreenPoint(cam2, rt2.TransformPoint(rt2.rect.center)); Log(n + " rclick " + s[1] + " order=" + bo + " sp=" + (int)sp2.x + "," + (int)sp2.y); step = Click(sp2, false); break; }
                        case "btnpos": { foreach (var b in FindObjectsOfType<UnityEngine.UI.Button>()) if (b.name == s[1] && b.gameObject.activeInHierarchy) { var rt = (RectTransform)b.transform; var cv = b.GetComponentInParent<Canvas>(); var cam = cv != null && cv.renderMode != RenderMode.ScreenSpaceOverlay ? cv.worldCamera : null; var sp = RectTransformUtility.WorldToScreenPoint(cam, rt.TransformPoint(rt.rect.center)); GameObject tg; Hit(NewPointer(sp, false), out tg); Log(n + " btnpos " + s[1] + " x=" + (int)(sp.x * refW / Screen.width) + " y=" + (int)((Screen.height - sp.y) * refH / Screen.height) + " interactable=" + b.interactable + " hit=" + (tg != null ? PathOf(tg) : "null")); } step = Wait(0.5f); break; }
                        case "clickbtn": { UnityEngine.UI.Button cb = null; foreach (var b in FindObjectsOfType<UnityEngine.UI.Button>()) if (b.name == s[1] && b.gameObject.activeInHierarchy && b.interactable) { cb = b; break; } if (cb != null && !allowRisky && Risky.IsMatch(PathOf(cb.gameObject))) { Log("clickbtn BLOQUEADO (regla sin giros/compras): " + PathOf(cb.gameObject)); cb = null; } if (cb != null) cb.onClick.Invoke(); Log(n + " clickbtn " + s[1] + " " + (cb != null)); step = Wait(2f); break; }
                        case "openfriends": { var fd = FindObjectOfType<RecoveredFriendsDialog>(); if (fd != null) fd.Open(); Log(n + " openfriends " + (fd != null)); step = Wait(3f); break; }
                        case "friendemoji": { var fd3 = FindObjectOfType<RecoveredFriendsDialog>(); if (fd3 != null) fd3.StartCoroutine(fd3.TestOpenEmoji()); Log(n + " friendemoji " + (fd3 != null)); step = Wait(10f); break; }
                        case "friendpm": { var fd5 = FindObjectOfType<RecoveredFriendsDialog>(); if (fd5 != null) fd5.TestShowPrivateEmoji(); Log(n + " friendpm " + (fd5 != null)); step = Wait(3f); break; }
                        case "friendtoast": { var fdt = FindObjectOfType<RecoveredFriendsDialog>(); if (fdt != null) fdt.TestFriendToast(); Log(n + " friendtoast " + (fdt != null)); step = Wait(0.2f); break; }
                        case "btnsweep": { SweepButtons(s.Length > 1 ? s[1] : "x"); step = Wait(0.2f); break; }
                        case "guild": { var gb = GameObject.Find("GuildButton"); if (gb != null && gb.TryGetComponent<UnityEngine.UI.Button>(out var gbb)) gbb.onClick.Invoke(); Log(n + " guild " + (gb != null)); step = Wait(3f); break; }
                        case "guildjoin": { var gt = GameObject.Find("Join"); if (gt != null && gt.TryGetComponent<UnityEngine.UI.Button>(out var gtb)) gtb.onClick.Invoke(); Log(n + " guildjoin " + (gt != null)); step = Wait(4f); break; }
                        case "guildinv": { var gi = GameObject.Find("Invitations"); if (gi != null && gi.TryGetComponent<UnityEngine.UI.Button>(out var gib)) gib.onClick.Invoke(); Log(n + " guildinv " + (gi != null)); step = Wait(4f); break; }
                        case "guildcreate": { var gb2 = GameObject.Find("CreateGame"); if (gb2 != null && gb2.TryGetComponent<UnityEngine.UI.Button>(out var gbb2)) gbb2.onClick.Invoke(); Log(n + " guildcreate " + (gb2 != null)); step = Wait(1.5f); break; }
                        case "guildjoingame": { var gb3 = GameObject.Find("JoinGame"); if (gb3 != null && gb3.TryGetComponent<UnityEngine.UI.Button>(out var gbb3)) gbb3.onClick.Invoke(); Log(n + " guildjoingame " + (gb3 != null)); step = Wait(1.0f); break; }
                        case "guildgod": { var gb4 = GameObject.Find("GodSlaying"); if (gb4 != null && gb4.TryGetComponent<UnityEngine.UI.Button>(out var gbb4)) gbb4.onClick.Invoke(); Log(n + " guildgod " + (gb4 != null)); step = Wait(1.0f); break; }
                        case "guildtv": { var gb5 = GameObject.Find("TeamVS"); if (gb5 != null && gb5.TryGetComponent<UnityEngine.UI.Button>(out var gbb5)) gbb5.onClick.Invoke(); Log(n + " guildtv " + (gb5 != null)); step = Wait(1.0f); break; }
                        case "bossrewardsim": { if (!Debug.isDebugBuild) { Log(n + " solo Dev"); break; } var brf = FindObjectOfType<RecoveredFrontend>(); var bpath = Environment.GetEnvironmentVariable("BBPC_SIM_DIR"); if (brf != null && !string.IsNullOrEmpty(bpath)) RecoveredBossReward.ShowSim(brf, File.ReadAllText(Path.Combine(bpath, "bossfight_info_LogReal606.json"))); Log(n + " bossrewardsim"); step = Wait(3f); break; }
                        case "nopopup": { int np = 0; foreach (var go in Resources.FindObjectsOfTypeAll<GameObject>()) if (go.scene.IsValid() && (go.name == "TrialPopupDialog" || go.name.EndsWith("PopupDialog")) && go.transform.parent != null && go.transform.parent.parent == null) { Destroy(go); np++; } Log(n + " nopopup " + np); step = Wait(1f); break; } // cierra popups de la cola (Trial, Holiday...) para las capturas
                        // Simulacion SOLO bajo driver (memoria, sin peticiones): marca recompensas reclamables para ver el ClaimTip de Freeplay Pass / VS Pass.
                        case "passredsim": { var pfe2 = FindObjectOfType<RecoveredFrontend>(); var svc = pfe2 != null ? pfe2.Services : null; if (svc == null) { Log(n + " passredsim sin servicios"); break; }
                            if (svc.BattlePass != null) { svc.SetBattlePassPoint(1000000); Log(n + " passredsim freeplay haveComplete=" + RecoveredBattlePassHelpers.HaveCompleteTask(svc.BattlePass)); } else Log(n + " passredsim freeplay sin BattlePass");
                            var vpm = RecoveredVsPassState.Get(svc.Season); if (vpm != null && vpm.level_tasks.Length > 0) { RecoveredVsPassState.ApplyExchange(vpm, vpm.exp + 1000000); RecoveredVsPassState.Touch(); Log(n + " passredsim vs any=" + RecoveredVsPassState.HasAnyCompleteReward(vpm)); } else Log(n + " passredsim vs sin vs_pass");
                            step = Wait(3f); break; }
                        // Simulacion SOLO bajo driver: ventana abierta de world_boss_entry (la grabada trial_season_LOG_NET_v3 ya caduco) + rango/season suficientes; se repite 90 s porque el panel refresca /season al abrirse.
                        case "wbwin": { var wfe = FindObjectOfType<RecoveredFrontend>(); if (wfe == null || wfe.Services == null) { Log(n + " wbwin sin servicios"); break; } StartCoroutine(WbSimLoop(wfe.Services)); Log(n + " wbwin"); step = Wait(2f); break; }
                        case "wbclick": { Button wb = null; foreach (var b in FindObjectsOfType<Button>()) if (b.name == "WorldBossButton" && b.gameObject.activeInHierarchy) wb = b; Log(n + " wbclick " + (wb != null)); if (wb != null) wb.onClick.Invoke(); step = Wait(4f); break; }
                        case "seasonintro": { if (!Debug.isDebugBuild) break; var fe0 = FindObjectOfType<RecoveredFrontend>(); var si = fe0 != null ? RecoveredSeasonIntroduction.Get(fe0) : null; int sid0 = fe0 != null && fe0.Services != null && fe0.Services.Season != null ? fe0.Services.Season.season_id : 0; if (si != null) si.Open(sid0, false); Log(n + " seasonintro season=" + sid0 + " guide=" + (fe0 != null && RecoveredSeasonIntroduction.HasGuide(fe0, sid0))); step = Wait(2f); break; }
                        case "seasonintronext": { if (!Debug.isDebugBuild) break; var fe1 = FindObjectOfType<RecoveredFrontend>(); if (fe1 != null) RecoveredSeasonIntroduction.Get(fe1).DebugNext(); Log(n + " seasonintronext"); step = Wait(1f); break; }
                        case "vspasstip": { if (!Debug.isDebugBuild) break; RecoveredVsPassDialog.SimVipTip = true; var vpp = FindObjectOfType<RecoveredVsPassDialog>(); if (vpp != null) vpp.Open(); Log(n + " vspasstip " + (vpp != null)); step = Wait(6f); break; }
                        case "vspassticket": { if (!Debug.isDebugBuild) break; RecoveredVsPassDialog.SimTicket = true; var vpt = FindObjectOfType<RecoveredVsPassDialog>(); if (vpt != null) vpt.Open(); Log(n + " vspassticket " + (vpt != null)); step = Wait(6f); break; }
                        case "vsstate": { if (!Debug.isDebugBuild) break; RecoveredVsPanelStates.Sim = s.Length > 1 ? s[1] : null; Log(n + " vsstate " + RecoveredVsPanelStates.Sim); step = Wait(2f); break; }
                        case "vspass": { var vpd = FindObjectOfType<RecoveredVsPassDialog>(); if (vpd != null) vpd.Open(); Log(n + " vspass " + (vpd != null)); step = Wait(6f); break; } // VS Pass (VSPassBar), distinto de openpass (Battle Pass)
                        case "leaderboard": { var lfe = FindObjectOfType<RecoveredFrontend>(); if (lfe != null && lfe.HomeDialogs != null) lfe.HomeDialogs.ShowLeaderboard(); Log(n + " leaderboard " + (lfe != null)); step = Wait(8f); break; }
                        case "grand": { var rcd = FindObjectOfType<RecoveredRoleCollectDialog>(); if (rcd != null) rcd.Open(); Log(n + " grand " + (rcd != null)); step = Wait(8f); break; } // Grand Dash / Companions (RoleCollectionButton)
                        case "team": { var btd = FindObjectOfType<RecoveredBattleTeamDialog>(); if (btd != null) btd.Open(); Log(n + " team " + (btd != null)); step = Wait(6f); break; } // Edit Team
                        case "stickers": { var spr = FindObjectOfType<RecoveredPrivateRoom>(); if (spr != null) spr.OpenEmojiEditorFromHome(); Log(n + " stickers " + (spr != null)); step = Wait(6f); break; } // My Stickers + Sticker Store
                        case "clancreate": { var fcg = FindObjectOfType<RecoveredFriendsDialog>(); if (fcg != null) fcg.TestCreateGuild(); Log(n + " clancreate " + (fcg != null)); step = Wait(4f); break; }
                        case "guildmore": { var gm = GameObject.Find("MoreButton"); if (gm != null && gm.TryGetComponent<UnityEngine.UI.Button>(out var gmb)) gmb.onClick.Invoke(); Log(n + " guildmore " + (gm != null)); step = Wait(3f); break; }
                        case "uipackensure": { if (!Debug.isDebugBuild) break; step = RecoveredUiPacks.Ensure(new RemoteSongFile { md5 = s[1], url = s[2] }); Log(n + " uipackensure " + s[1]); break; }
                        case "btn": { var bg0 = GameObject.Find(s[1]); if (bg0 != null && bg0.TryGetComponent<UnityEngine.UI.Button>(out var bb0)) { if (!allowRisky && Risky.IsMatch(PathOf(bg0))) Log("btn BLOQUEADO (regla sin giros/compras): " + PathOf(bg0)); else bb0.onClick.Invoke(); } Log(n + " btn " + s[1] + " " + (bg0 != null)); step = Wait(3f); break; }
                        case "dropdown": { var dg = GameObject.Find(s[1]); if (dg != null && dg.TryGetComponent<UnityEngine.UI.Dropdown>(out var ddd)) ddd.Show(); Log(n + " dropdown " + s[1] + " " + (dg != null)); step = Wait(2f); break; }
                        case "guildlvpref": { var fdl = FindObjectOfType<RecoveredFriendsDialog>(); if (fdl != null) fdl.TestSetGuildLevelPref(); Log(n + " guildlvpref"); step = Wait(0.2f); break; }
                        case "guildedit": { var ge = GameObject.Find("Edit"); if (ge != null && ge.TryGetComponent<UnityEngine.UI.Button>(out var geb)) geb.onClick.Invoke(); Log(n + " guildedit " + (ge != null)); step = Wait(1.5f); break; }
                        case "noticetype": { int nn = 0; foreach (var ndi in FindObjectsOfType<UnityEngine.UI.InputField>()) if (ndi.name == "Description" && ndi.transform.Find("Preview") != null) { ndi.text = ndi.text + "H"; nn++; } Log(n + " noticetype " + nn); step = Wait(1f); break; }
                        case "noticeclose": { var nc = GameObject.Find("Close"); if (nc != null && nc.TryGetComponent<UnityEngine.UI.Button>(out var ncb)) ncb.onClick.Invoke(); Log(n + " noticeclose " + (nc != null)); step = Wait(1f); break; }
                        case "clanclose": { var fdx = FindObjectOfType<RecoveredFriendsDialog>(); if (fdx != null) fdx.CloseClanCall(); Log(n + " clanclose"); step = Wait(0.5f); break; }
                        case "clancall": { var fdc = FindObjectOfType<RecoveredFriendsDialog>(); if (fdc != null) fdc.OpenClanCall(); Log(n + " clancall " + (fdc != null)); step = Wait(4f); break; }
                        case "godquit": { var fdq = FindObjectOfType<RecoveredFriendsDialog>(); if (fdq != null) StartCoroutine(fdq.GuildGodSlayingQuit("gsJ4R6AH")); Log(n + " godquit (dry-run)"); step = Wait(0.5f); break; }
                        case "godroom": { var frg = FindObjectOfType<RecoveredFrontend>(); if (Debug.isDebugBuild && frg != null) RecoveredBossFight.OpenGuildGodSlaying(frg, "fvznfw"); Log(n + " godroom (dry-run)"); step = Wait(6f); break; } // sala GodSlaying de clan con la respuesta grabada
                        case "godplus": { int np = 0; foreach (var ib in FindObjectsOfType<UnityEngine.UI.Button>()) if (ib.name == "InviteButton" && ib.gameObject.activeInHierarchy && np == 0) { ib.onClick.Invoke(); np++; } Log(n + " godplus " + np); step = Wait(4f); break; }
                        case "godleave": { var rbf = RecoveredBossFight.Current; if (rbf != null) rbf.StartCoroutine(rbf.Leave()); Log(n + " godleave " + (rbf != null)); step = Wait(3f); break; }
                        case "guildclose": { var fdg = FindObjectOfType<RecoveredFriendsDialog>(); if (fdg != null) fdg.CloseGuild(); Log(n + " guildclose"); step = Wait(0.5f); break; }
                        case "dryrun": { if (!Debug.isDebugBuild) { Log(n + " dryrun solo Development Build"); break; } RecoveredFriendsDialog.SetDryRun(true); Log(n + " dryrun on"); step = Wait(0.2f); break; }
                        case "gameinvite": { var fd6 = FindObjectOfType<RecoveredFriendsDialog>(); if (fd6 != null) fd6.OpenGameInvitation(); Log(n + " gameinvite " + (fd6 != null)); step = Wait(8f); break; }
                        case "friendpending": { var fdp = FindObjectOfType<RecoveredFriendsDialog>(); if (fdp != null) fdp.TestPending(); Log(n + " friendpending " + (fdp != null)); step = Wait(3f); break; }
                        case "roomcreate": { if (!Debug.isDebugBuild) { Log(n + " roomcreate solo Development Build"); break; } var rcr = RecoveredPrivateRoom.Current; if (rcr != null) rcr.CreateThen(null); Log(n + " roomcreate " + (rcr != null)); step = Wait(2f); break; }
                        case "roomleave": { var rlv = RecoveredPrivateRoom.Current; if (rlv != null && rlv.InRoom) rlv.LeaveWithArena(true); Log(n + " roomleave"); step = Wait(2f); break; }
                        case "feedback": { var ffe = FindObjectOfType<RecoveredFrontend>(); if (ffe != null) RecoveredFeedbackDialog.Open(ffe); Log(n + " feedback " + (ffe != null)); step = Wait(2f); break; }
                        case "fbsend": { foreach (var ob in FindObjectsOfType<UnityEngine.UI.Button>()) if (ob.name == "OKButton") ob.onClick.Invoke(); Log(n + " fbsend"); step = Wait(3f); break; }
                        case "fbtext": { string ft = string.Join(" ", s, 1, s.Length - 1); foreach (var inf in FindObjectsOfType<UnityEngine.UI.InputField>()) if (inf.name == "Description") inf.text = ft; Log(n + " fbtext"); step = Wait(1f); break; }
                        case "periodicpopup": { var ppe = FindObjectOfType<RecoveredFrontend>(); RecoveredPopupQueue.TestPeriodic(ppe); Log(n + " periodicpopup " + (ppe != null)); step = Wait(5f); break; }
                        case "friendapply": { var fd5 = FindObjectOfType<RecoveredFriendsDialog>(); if (fd5 != null) fd5.TestShowFrApplyDialog(); Log(n + " friendapply " + (fd5 != null)); step = Wait(4f); break; }
                        case "friendinvite": { var fd4 = FindObjectOfType<RecoveredFriendsDialog>(); if (fd4 != null) fd4.TestShowInvite(); Log(n + " friendinvite " + (fd4 != null)); step = Wait(4f); break; }
                        case "friendaccept1": { if (!Debug.isDebugBuild) { Log(n + " friendaccept1 solo Development Build"); break; } var fd2 = FindObjectOfType<RecoveredFriendsDialog>(); if (fd2 != null) fd2.StartCoroutine(fd2.TestAcceptSingle()); Log(n + " friendaccept1 " + (fd2 != null)); step = Wait(8f); break; }
                        case "openskins": { var sfe = FindObjectOfType<RecoveredFrontend>(); if (sfe != null && sfe.Navigation != null) sfe.Navigation.Select(MainPage.Character); Log(n + " openskins " + (sfe != null)); step = Wait(2f); break; }
                        case "exbfsim": { if (!Debug.isDebugBuild) { Log(n + " exbfsim solo Development Build"); break; } var xfe = FindObjectOfType<RecoveredFrontend>(); int xn = RecoveredExBf.Sim(xfe, System.IO.File.ReadAllText(System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim/role_own_exbf.json"))); var xsk = FindObjectOfType<RecoveredSkinsScreen>(); if (xsk != null) xsk.Refresh(); Log(n + " exbfsim " + xn + " BF EX (memoria, dry-run)"); step = Wait(1f); break; } // role/own real grabado (3 BF EX); POST reales desactivados
                        case "decorpanel": { var dsk = FindObjectOfType<RecoveredSkinsScreen>(); var dp = dsk != null ? dsk.DecorPanel : null; if (dp != null && s.Length > 1) { if (s[1] == "hide") dp.Hide(); else if (s[1] == "pick" && s.Length > 2) dp.DebugPick(int.Parse(s[2])); else if (s[1] == "use" && s.Length > 2) Log(n + " decorpanel use " + dp.DebugUse(int.Parse(s[2]))); else dp.Show(int.Parse(s[1])); } Log(n + " decorpanel " + (s.Length > 1 ? s[1] : "") + " " + (dp != null)); step = Wait(1f); break; } // menu de decoraciones: 2|7|9 abre, "pick N" elige la celda N, "use N" la equipa (solo con el envio desactivado), "hide"
                        case "skinspick": { var xsk2 = FindObjectOfType<RecoveredSkinsScreen>(); if (xsk2 != null && s.Length > 1) { xsk2.JumpToRole(s[1]); xsk2.Refresh(); } Log(n + " skinspick " + (s.Length > 1 ? s[1] : "") + " " + (xsk2 != null)); step = Wait(1f); break; }
                        case "teampick": { var tdp = FindObjectOfType<RecoveredBattleTeamDialog>(); if (tdp != null && s.Length > 1) tdp.PickForTest(s[1]); Log(n + " teampick " + (s.Length > 1 ? s[1] : "") + " " + (tdp != null && tdp.IsOpen)); step = Wait(1f); break; }
                        case "exbflevelup": { if (!Debug.isDebugBuild) { Log(n + " solo Development Build"); break; } var lfe = FindObjectOfType<RecoveredFrontend>(); if (lfe != null && lfe.Navigation != null) lfe.Navigation.Select(MainPage.Shop); var lres = RecoveredReadContracts.Data<RecoveredLotteryResultData>(System.IO.File.ReadAllText(System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/Sim/lottery_exbf_levelup_SIM.json"))); StartCoroutine(RecoveredExBfLevelUp.ShowAll(lfe, lfe.Navigation.Pages[MainPage.Shop].Root.transform, lres.rewards)); Log(n + " exbflevelup (respuesta de sorteo SIMULADA, sin POST)"); step = Wait(3f); break; }
                        case "openteam": { var td = FindObjectOfType<RecoveredBattleTeamDialog>(); var tfe = FindObjectOfType<RecoveredFrontend>(); if (tfe != null && tfe.Navigation != null) tfe.Navigation.Select(MainPage.Versus); /* el dialogo cuelga de la pagina VS: debe estar activa */ if (td != null) td.Open(); Log(n + " openteam " + (td != null)); step = Wait(3f); break; }
                        case "openadv": { var afe = FindObjectOfType<RecoveredFrontend>(); if (afe != null && afe.Navigation != null) afe.Navigation.Select(MainPage.Adventure); Log(n + " openadv " + (afe != null && afe.Adventure != null ? afe.Adventure.DebugState() : "sin Adventure")); step = Wait(F(s.Length > 1 ? s[1] : "6")); break; }
                        case "advstart": { var afe = FindObjectOfType<RecoveredFrontend>(); if (afe != null && afe.Adventure != null) afe.Adventure.DebugStart(); Log(n + " advstart"); break; }
                        case "advroom": { if (!Debug.isDebugBuild) { Log(n + " advroom solo Development Build"); break; } var afe = FindObjectOfType<RecoveredFrontend>(); if (afe != null && afe.Adventure != null) afe.Adventure.DebugRoom(System.IO.File.ReadAllText(Environment.GetEnvironmentVariable("BBPC_ADV_REPLY"))); Log(n + " advroom"); step = Wait(3f); break; }
                        case "advtoggle": { var afe = FindObjectOfType<RecoveredFrontend>(); if (afe != null && afe.Adventure != null) afe.Adventure.DebugToggle(); Log(n + " advtoggle"); step = Wait(1f); break; }
                        case "advstep": { var afe = FindObjectOfType<RecoveredFrontend>(); if (afe != null && afe.Adventure != null) afe.Adventure.DebugStep((int)F(s[1])); Log(n + " advstep " + s[1]); step = Wait(4f); break; }
                        case "lotterysim": { var lse = FindObjectOfType<RecoveredFrontend>(); RecoveredLotteryDraw.Sim(lse, s.Length > 1 ? s[1] : "error", s.Length > 2 ? string.Join(" ", s, 2, s.Length - 2) : null); Log(n + " lotterysim " + (s.Length > 1 ? s[1] : "error")); step = Wait(3f); break; } // vip | diamond | error: nunca hace POST
                        case "allscroll": { var asr = GameObject.Find("BFs/Scroll View"); var asv = asr != null ? asr.GetComponent<UnityEngine.UI.ScrollRect>() : null; var asb = asr != null ? asr.transform.parent.Find("Slider").GetComponent<UnityEngine.UI.Slider>() : null; if (asv != null) { if (s.Length > 1) asb.value = F(s[1]); Log(n + " allscroll barra=" + asb.value.ToString("0.###") + " content.y=" + asv.content.anchoredPosition.y.ToString("0") + " alto=" + asv.content.rect.height.ToString("0")); var asc = new Vector3[4]; ((RectTransform)asv.viewport).GetWorldCorners(asc); var cam = FindObjectOfType<RecoveredFrontend>().PortraitCamera; pointer = RectTransformUtility.WorldToScreenPoint(cam, (asc[0] + asc[2]) * .5f); Log("puntero en la lista: x=" + (int)(pointer.x * refW / Screen.width) + " y=" + (int)((Screen.height - pointer.y) * refH / Screen.height)); } else Log(n + " allscroll sin lista"); break; }
                        case "popuptasks": { var pte = FindObjectOfType<RecoveredFrontend>(); RecoveredPopupQueue.TestTasks(pte); Log(n + " popuptasks " + (pte != null)); step = Wait(5f); break; } // cola FreeSong -> misiones, forzada
                        case "closedialog": { var cde = FindObjectOfType<RecoveredFrontend>(); if (cde != null && cde.HomeDialogs != null) cde.HomeDialogs.Close(); Log(n + " closedialog"); step = Wait(3f); break; }
                        case "freesongsim": { var sfe = FindObjectOfType<RecoveredFrontend>(); SongItem sf = null; if (sfe != null && sfe.Services != null && sfe.Services.Catalog != null) foreach (var it in SongCatalog.Enumerate(sfe.Services.Catalog.items)) if (it?.stage != null && it.stage.sid == s[1]) { sf = it; break; } if (sf != null) { sfe.Services.SimFreeSong(sf.stage, s.Length > 2 && s[2] == "1"); sfe.HomeDialogs.ShowFreeStage(); } Log(n + " freesongsim " + (sf != null)); break; }
                        case "freesong": { var ffe = FindObjectOfType<RecoveredFrontend>(); if (ffe != null && ffe.HomeDialogs != null) ffe.HomeDialogs.ShowFreeStage(); Log(n + " freesong"); break; }
                        case "window": step = Resize((int)F(s[1]), (int)F(s[2])); break;
                        case "starter": PlayerPrefs.SetInt("STARTER_PACK_REVIVE_TIMES", (int)F(s[1])); Log(n + " STARTER_PACK_REVIVE_TIMES=" + s[1]); break;
                        case "revive": { var rfe = FindObjectOfType<RecoveredFrontend>(); if (rfe != null && rfe.PlayRoom != null) foreach (var rn in new[] { "CountinueVipButton", "CountinueTimesButton", "CountinuePlayButton" }) { var rb = rfe.PlayRoom.Overlays.DeathView.Find(rn); if (rb != null && rb.activeInHierarchy) { rb.GetComponent<UnityEngine.UI.Button>().onClick.Invoke(); Log(n + " revive via " + rn); break; } } break; }
                        case "gamepad": step = GamePadStep(s); break;
                        case "gpunlock": step = GpUnlockStep(s); break;
                        case "gppopup": { var pfe2 = FindObjectOfType<RecoveredFrontend>(); RecoveredGamePadUnlocked.TryShowPopup(pfe2); Log(n + " gppopup"); step = Wait(4f); break; }
                        case "page": { var pfe = FindObjectOfType<RecoveredFrontend>(); if (pfe != null && Enum.TryParse<MainPage>(s.Length > 1 ? s[1] : "Home", true, out var mp)) pfe.Navigation.Select(mp); Log(n + " page " + (s.Length > 1 ? s[1] : "Home")); step = Wait(3f); break; }
                        case "gpbtn": { Button gb = null; foreach (var b in FindObjectsOfType<Button>()) if (b.name == "GamePadButton" && b.gameObject.activeInHierarchy) gb = b; Log(n + " gpbtn " + (gb != null)); if (gb != null) gb.onClick.Invoke(); step = Wait(5f); break; }
                        case "gpuse": { int want = s.Length > 1 ? (int)F(s[1]) : 0, seen = 0; var dlg = GameObject.Find("GamePadListDialog"); if (dlg != null) foreach (var b in dlg.GetComponentsInChildren<Button>()) if (b.name == "Use" && b.gameObject.activeInHierarchy && seen++ == want) { b.onClick.Invoke(); Log(n + " gpuse " + want); break; } step = Wait(3f); break; }
                        case "gpclose": { var dlg3 = GameObject.Find("GamePadListDialog"); Button cb = null; if (dlg3 != null) foreach (var b in dlg3.GetComponentsInChildren<Button>()) if (b.name == "Close") cb = b; Log(n + " gpclose " + (cb != null)); if (cb != null) cb.onClick.Invoke(); step = Wait(1f); break; }
                        case "gpscroll": { var dlg2 = GameObject.Find("GamePadListDialog"); var gsr = dlg2 != null ? dlg2.GetComponentInChildren<ScrollRect>() : null; if (gsr != null) gsr.verticalNormalizedPosition = Mathf.Clamp01(F(s[1])); Log(n + " gpscroll " + (gsr != null)); step = Wait(1f); break; }
                        case "bossopen": { if (!Debug.isDebugBuild) break; var bfe = FindObjectOfType<RecoveredFrontend>(); RecoveredSeasonPanel.QuietOpen = true; try { bfe.Navigation.Select(MainPage.Versus); } finally { RecoveredSeasonPanel.QuietOpen = false; } RecoveredBossFight.Open(bfe); Log(n + " bossopen"); step = Wait(2f); break; }
                        case "holclick": { if (!Debug.isDebugBuild) break; UnityEngine.UI.Button hcb = null; foreach (var b in FindObjectsOfType<UnityEngine.UI.Button>()) if (b.name == "CollectButton" && b.transform.parent != null && b.transform.parent.name == "Holiday" && b.gameObject.activeInHierarchy) { hcb = b; break; } if (hcb == null) foreach (var b in Resources.FindObjectsOfTypeAll<UnityEngine.UI.Button>()) if (b.name == "CollectButton") Log("holclick cand parent=" + (b.transform.parent != null ? b.transform.parent.name : "-") + " self=" + b.gameObject.activeSelf + " hier=" + b.gameObject.activeInHierarchy + " scene=" + b.gameObject.scene.name + " inactiveAnc=" + InactiveAnc(b.transform)); if (hcb != null) hcb.onClick.Invoke(); Log(n + " holclick " + (hcb != null)); step = Wait(3f); break; }
                        case "bossclick": { if (!Debug.isDebugBuild) break; UnityEngine.UI.Button bcb = null; foreach (var b in FindObjectsOfType<UnityEngine.UI.Button>()) if (b.name == s[1] && b.gameObject.activeInHierarchy) { bcb = b; break; } if (bcb != null) bcb.onClick.Invoke(); Log(n + " bossclick " + s[1] + " " + (bcb != null)); step = Wait(1f); break; }
                        case "botplay": step = Botplay(s.Length > 1 && s[1].ToLowerInvariant() == "on"); break;
                        case "play": step = PlaySong(s); break;
                        case "playjob": step = PlayJob(s); break;
                        case "waitstate": step = WaitState(s); break;
                        case "waitlog": step = WaitLog(s); break; // waitlog <regex sin espacios ('~' = espacio)> [timeout=S] [skip=N]: espera una linea nueva del log del juego
                        case "waitsong": step = WaitSong(s); break;
                        case "burst": step = Burst(s, n); break;
                        case "lanestate": { var lfe = FindObjectOfType<RecoveredFrontend>(); var li = lfe != null && lfe.PlayRoom != null ? lfe.PlayRoom.InputSource : null; Log(n + " lanestate Reading=" + (li != null ? li.Reading.ToString() : "null") + " Keep=" + (li != null && li.KeepReadingOnFocus)); break; } // Dev: estado de la lectura de carriles (tras minimizar/restaurar)
                        case "minrestore": step = MinRestore(); break; // Dev: minimiza la ventana propia (user32 ShowWindow) y la restaura 2 s despues: eventos de foco reales
                        case "nofocuspause": { var nfe = FindObjectOfType<RecoveredFrontend>(); if (nfe != null && nfe.PlayRoom != null && nfe.PlayRoom.Audio != null) nfe.PlayRoom.Audio.PauseOnFocusLoss = false; Log(n + " PauseOnFocusLoss=false"); break; }
                        case "replay": { var yfe = FindObjectOfType<RecoveredFrontend>(); if (yfe != null && yfe.PlayRoom != null && yfe.PlayRoom.Content != null) yfe.PlayRoom.Replay?.Invoke(yfe.PlayRoom.Content.Definition.variant); Log(n + " replay"); step = Wait(1f); break; } // = ReplayButton de resultados, sin acabar la cancion (no reporta nada)
                        case "pause": { var pfe0 = FindObjectOfType<RecoveredFrontend>(); if (pfe0 != null && pfe0.PlayRoom != null) pfe0.PlayRoom.Pause(); Log(n + " pause"); break; }
                        case "resume": { var rfe0 = FindObjectOfType<RecoveredFrontend>(); if (rfe0 != null && rfe0.PlayRoom != null) rfe0.PlayRoom.Resume(); Log(n + " resume"); break; }
                        case "role": step = RoleTest(s); break;
                        case "eeplay": { // eeplay <efecto empaquetado, p.ej. legend|beatgod>: preview del efecto en un canvas (solo driver)
                            var eec = FindObjectOfType<Canvas>(); if (eec == null || s.Length < 2) { Log(n + " eeplay sin canvas/nombre"); break; }
                            var eep = RecoveredEntryEffectPreview.Create(eec.rootCanvas.transform, Vector2.zero); if (s[1].StartsWith("md5=")) eep.Show(new RemoteSongFile { md5 = s[1].Substring(4), url = "https://cdn.makeawesomeapps.com/x" }, false); else eep.ShowShipped(s[1], false); Log(n + " eeplay " + s[1]); break; }
                        case "audit": step = Audit(s); break;
                        case "unsafe": allowRisky = s.Length > 1 && s[1].ToLowerInvariant() == "on"; Log("unsafe=" + allowRisky); break;
                        case "key": case "type": Log(n + " '" + cmd + "' ignorado (sin inyección de teclado)"); break;
                        default: Log(n + " comando desconocido '" + cmd + "'"); break;
                    }
                }
                catch (Exception e) { Log(n + " '" + cmd + "' argumentos inválidos: " + e.Message); }
                if (step != null)
                {
                    // MoveNext in a loop so one failing step cannot kill the whole script.
                    while (true)
                    {
                        bool more; try { more = step.MoveNext(); } catch (Exception e) { Log(n + " '" + cmd + "' falló: " + e); break; }
                        if (!more) break; yield return step.Current;
                    }
                }
            }
            Log("fin"); Status("DONE");
        }

        private IEnumerator Wait(float seconds) { yield return new WaitForSecondsRealtime(seconds); }

        // role RID URL MD5 [BF|GF]: RecoveredDynamicRoles.PrepareRole (download -> convert -> sprites), instantiate + idle, height fit, and an idempotent second call.
        private IEnumerator RoleTest(string[] s)
        {
            string rid = s[1], url = s[2], md5 = s[3], type = s.Length > 4 ? s[4] : null;
            var watch = System.Diagnostics.Stopwatch.StartNew(); float last = -1; string err = null; bool failed = false;
            yield return RecoveredDynamicRoles.PrepareRole(rid, url, md5, x => { if (x - last >= .1f || x >= 1f) { last = x; Log("role progreso " + (x * 100).ToString("0") + "% a los " + watch.Elapsed.TotalSeconds.ToString("0.0") + " s"); } }, e => { err = e; failed = true; }, () => false, type);
            if (failed) { Log("role ERROR: " + err); yield break; }
            Log("role listo=" + RecoveredDynamicRoles.IsRoleReady(md5) + " en " + watch.Elapsed.TotalSeconds.ToString("0.0") + " s; prefabs: " + string.Join(",", RecoveredDynamicRoles.RolePrefabNames(md5)));
            var root = new GameObject("RoleTest");
            foreach (var name in RecoveredDynamicRoles.RolePrefabNames(md5))
            {
                var go = RecoveredDynamicRoles.InstantiateRole(md5, name, root.transform); var player = RecoveredRolePlayer.Attach(go);
                yield return null; yield return null;
                float h = player.SpriteHeight(); bool fit = player.FitHeight(2f);
                Log("role instancia " + name + ": altura " + h.ToString("0.00") + " -> " + player.SpriteHeight().ToString("0.00") + " (ajustada=" + fit + ")");
            }
            watch.Restart(); bool again = false; yield return RecoveredDynamicRoles.PrepareRole(rid, url, md5, null, e => again = true, () => false, type);
            Log("role segunda llamada " + (again ? "FALLÓ" : "ok") + " en " + watch.Elapsed.TotalMilliseconds.ToString("0") + " ms");
            { string hold = Environment.GetEnvironmentVariable("BBPC_ROLE_HOLD"); float hs; if (!string.IsNullOrEmpty(hold) && float.TryParse(hold, out hs)) yield return new WaitForSecondsRealtime(hs); } // test: mantener el rol vivo para los logs BBPC_ROLE_TRACE
            if (Environment.GetEnvironmentVariable("BBPC_ROLE_KEEP") == "1")
            {   // test: oculta los Canvas del frontend y centra la camara en el rol para verlo (particulas)
                foreach (var cv in FindObjectsOfType<Canvas>()) cv.enabled = false;
                var cam = Camera.main; if (cam == null) { var cg = new GameObject("RoleTestCamera"); cam = cg.AddComponent<Camera>(); cam.depth = 100; cam.cullingMask = ~0; } if (cam != null) { cam.orthographic = true; cam.orthographicSize = 5f; var rb = new Bounds(root.transform.position, Vector3.zero); foreach (var rr in root.GetComponentsInChildren<SpriteRenderer>()) rb.Encapsulate(rr.bounds); cam.transform.position = new Vector3(rb.center.x, rb.center.y, -10f);
                foreach (var pss in root.GetComponentsInChildren<ParticleSystem>(true)) { var pr2 = pss.GetComponent<ParticleSystemRenderer>(); Log("role particulas " + pss.name + " playing=" + pss.isPlaying + " n=" + pss.particleCount + " activeInH=" + pss.gameObject.activeInHierarchy + " mat=" + (pr2.sharedMaterial != null ? pr2.sharedMaterial.shader.name : "null") + " enabled=" + pr2.enabled + " pos=" + pss.transform.position); } cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.1f, 0.1f, 0.15f); Log("role: camara " + cam.name); } else Log("role: sin Camera.main");
            }
            if (Environment.GetEnvironmentVariable("BBPC_ROLE_KEEP") != "1") Destroy(root); // BBPC_ROLE_KEEP=1: deja el rol en escena para los pasos siguientes (shot)
        }

        // botplay on|off: RecoveredPlayRoom.BotplayEnabled for the NEXT match (same switch as the P2 diagnostic panel). Server reports stay blocked
        // (ServerReportsRequested=false is the default; nothing here enables it), so a bot run never reports a result.
        // gamepad <arr_id|default|list>: fuerza una skin del gamepad/list (solo pruebas) o abre GamePadListDialog.
        // Inyecta un WS 939 sintetico {gamepad_bundle_tid} (solo -bbpc-driver): carga gamepad/list (GET), fuerza MatchUserTs y llama al mismo manejador que el WS. gpunlock [tid]
        private IEnumerator GpUnlockStep(string[] s)
        {
            var fe = FindObjectOfType<RecoveredFrontend>(); if (fe == null) yield break;
            if (RecoveredGamePad.LastList == null) yield return RecoveredGamePad.FetchList(fe, e => { });
            string tid = s.Length > 1 ? s[1] : null;
            if (tid == null && RecoveredGamePad.LastList != null) foreach (var b in RecoveredGamePad.LastList.data.bundles) if (b != null && b.type == 1 && b.task != null && b.task.tid != "default" && b.preview != null) { tid = b.task.tid; break; }
            RecoveredGamePadUnlocked.ForceMatchUserTs = true;
            Log("gpunlock tid=" + tid); RecoveredGamePadUnlocked.OnAppHint(tid);
            yield return new WaitForSeconds(1f);
        }

        private IEnumerator GamePadStep(string[] s)
        {
            var fe = FindObjectOfType<RecoveredFrontend>(); if (fe == null) yield break;
            if (s.Length > 1 && s[1] == "list") { RecoveredGamePadDialog.Open(fe); yield return new WaitForSeconds(2f); yield break; }
            yield return RecoveredGamePad.ForceById(fe, s.Length > 1 ? s[1] : "default");
            Log("gamepad arrow=" + RecoveredGamePad.CurrentArrowId + " click_effect=" + RecoveredGamePad.CurrentClickEffectId);
        }
        private IEnumerator Botplay(bool on)
        {
            var fe = FindObjectOfType<RecoveredFrontend>();
            if (fe == null || fe.PlayRoom == null) { Log("botplay: sin PlayRoom"); yield break; }
            fe.PlayRoom.BotplayEnabled = on;
            Log("botplay " + (on ? "ON" : "OFF") + " (reportes al servidor: " + (fe.ServerReportsRequested ? "SOLICITADOS" : "bloqueados") + ", reporte local: " + (fe.LocalReportsEnabled ? "ON" : "OFF") + ")");
        }

        // play SID [AID] [timeout=SECONDS] [start]
        // Does what JUGAR does: RecoveredCatalogView.SelectStage(song, prepare:true) -> stage/info (read-only) -> stage/unlock ONLY when the live stage/info says
        // unlock_status=false and the restriction is ad-gated (RecoveredServiceClient.EnsureStageAccess; one unlock is permanent for the account)
        // -> converter/assets -> PlayRoom Prepared. With `start` it then calls PlayRoom.StartPreparedPlayback (countdown + play; combine with `botplay on`).
        // Must be run on the Home/Freeplay page (Phase MainRoom). The phase log of the load goes to BBPC.Logs/songload.
        // playjob FILE: SongItem JSON (job.json["item"]) -> PrepareRemoteStageFlow directo (stages fuera del catalogo propio: boss/VS).
        private IEnumerator PlayJob(string[] s)
        {
            var fe = FindObjectOfType<RecoveredFrontend>(); if (fe == null) yield break;
            SongItem item = null; try { item = SongCatalog.Read<SongItem>(System.IO.File.ReadAllText(s[1])); } catch (Exception e) { Log("playjob: " + e.Message); yield break; }
            if (item == null || item.stage == null) { Log("playjob: JSON sin stage"); yield break; }
            item.restriction = new SongRestriction { unlock_status = true };
            Log("playjob: " + item.stage.sid + "/" + item.stage.aid);
            fe.StartCoroutine(fe.PrepareRemoteStageFlow(item, true));
            float t0 = Time.realtimeSinceStartup; bool prep = false;
            while (Time.realtimeSinceStartup - t0 < 200f)
            {
                if (fe.Phase == FrontendPhase.SongPreparation) prep = true;
                if (fe.Phase == FrontendPhase.PlayRoom && fe.PlayRoom.State == RecoveredPlayState.Prepared) { Log("playjob: PlayRoom listo"); yield break; }
                if (prep && fe.Phase == FrontendPhase.MainRoom) { Log("playjob: fallo: " + (fe.TutorialPreparationError ?? "?")); yield break; }
                yield return null;
            }
            Log("playjob: timeout");
        }
        private IEnumerator PlaySong(string[] s)
        {
            var fe = FindObjectOfType<RecoveredFrontend>();
            if (fe == null || fe.Services == null) { Log("play: sin RecoveredFrontend/Services"); yield break; }
            string sid = s[1], aid = ""; float timeout = 90f; bool start = false, nowait = false;
            for (int i = 2; i < s.Length; i++)
            {
                if (s[i].Equals("nowait", StringComparison.OrdinalIgnoreCase)) nowait = true;
                else if (s[i].Equals("start", StringComparison.OrdinalIgnoreCase)) start = true;
                else if (s[i].StartsWith("timeout=", StringComparison.OrdinalIgnoreCase)) timeout = Mathf.Clamp(F(s[i].Substring(8)), 5f, 600f);
                else if (aid.Length == 0) aid = s[i];
            }
            var catalog = fe.Services.Catalog;
            if (catalog == null) { Log("play: catálogo propio aún no recibido"); yield break; }
            SongItem found = null;
            foreach (var item in SongCatalog.Enumerate(catalog.items))
                if (item?.stage != null && item.stage.sid == sid && (aid.Length == 0 || item.stage.aid == aid)) { found = item; break; }
            if (found == null) { Log("play: " + sid + "/" + aid + " no está en el catálogo propio"); yield break; }
            var r = found.restriction;
            Log("play: " + found.stage.title + " (" + found.stage.artist + ") " + sid + "/" + found.stage.aid + " catálogo: unlock_type=" + (r != null ? r.unlock_type.ToString() : "?") + " unlock_status=" + (r != null ? r.unlock_status.ToString() : "?")
                + " (EnsureStageAccess lo confirma con stage/info y solo hace unlock si hace falta)");
            if (fe.Phase != FrontendPhase.MainRoom) { Log("play: la fase actual es " + fe.Phase + "; hace falta MainRoom"); yield break; }
            if (fe.FullCatalog == null) { Log("play: el catálogo completo no está abierto (ve a Home antes)"); yield break; }
            fe.FullCatalog.SelectStage(found.stage, true);
            if (nowait) { Log("play: nowait, seleccion hecha"); yield break; }
            float t0 = Time.realtimeSinceStartup; var last = fe.Phase; bool seenPreparing = false;
            while (Time.realtimeSinceStartup - t0 < timeout)
            {
                if (fe.Phase != last) { Log("play: fase " + last + " -> " + fe.Phase + " (" + (Time.realtimeSinceStartup - t0).ToString("0.0", CultureInfo.InvariantCulture) + " s)"); last = fe.Phase; }
                if (fe.Phase == FrontendPhase.SongPreparation) seenPreparing = true;
                if (fe.Phase == FrontendPhase.PlayRoom && fe.PlayRoom.State == RecoveredPlayState.Prepared) break;
                if (seenPreparing && fe.Phase == FrontendPhase.MainRoom) { Log("play: la preparación terminó sin PlayRoom: " + (fe.TutorialPreparationError ?? "(sin error registrado; mira BBPC.Logs/songload)")); yield break; }
                yield return null;
            }
            if (!(fe.Phase == FrontendPhase.PlayRoom && fe.PlayRoom.State == RecoveredPlayState.Prepared)) { Log("play: tiempo agotado en fase " + fe.Phase + (fe.PlayRoom != null ? "/" + fe.PlayRoom.State : "") + " tras " + timeout + " s"); yield break; }
            Log("play: PlayRoom listo (Prepared)");
            if (start)
            {
                fe.PlayRoom.StartPreparedPlayback();
                Log("play: StartPreparedPlayback (botplay=" + fe.PlayRoom.BotplayEnabled + ")");
            }
        }

        // audit START COUNT [pause=S] [timeout=S] [unlock]
        // Loads COUNT songs of the own catalog (stable order, starting at index START) exactly like `play` (no match is started), checks what the decoded
        // chart/audio/log say against the catalog (bpm, duration, key range, ordering, audio length, converter warnings/errors) and returns to Home between songs.
        // Songs the live catalog marks locked are SKIPPED unless `unlock` is given (then EnsureStageAccess does the unlock, one per song, no gems).
        // Output: one JSON line per song in <persistent>/BBPC.Audit/audit-<time>.jsonl and a PASS/FAIL line per song in driver.log. Run it in batches of 10.
        private IEnumerator Audit(string[] s)
        {
            var fe = FindObjectOfType<RecoveredFrontend>();
            if (fe == null || fe.Services == null || fe.Services.Catalog == null) { Log("audit: sin catálogo propio"); yield break; }
            int start = s.Length > 1 ? (int)F(s[1]) : 0, count = s.Length > 2 ? (int)F(s[2]) : 10; float pause = 3f, timeout = 120f; bool unlock = false; string outName = null; HashSet<int> only = null;
            for (int i = 3; i < s.Length; i++)
            {
                if (s[i].StartsWith("out=", StringComparison.OrdinalIgnoreCase)) outName = Regex.Replace(s[i].Substring(4), "[^A-Za-z0-9_-]", "_");
                else if (s[i].StartsWith("pause=", StringComparison.OrdinalIgnoreCase)) pause = F(s[i].Substring(6));
                else if (s[i].StartsWith("timeout=", StringComparison.OrdinalIgnoreCase)) timeout = F(s[i].Substring(8));
                else if (s[i].Equals("unlock", StringComparison.OrdinalIgnoreCase)) unlock = true;
                else if (s[i].StartsWith("idx=", StringComparison.OrdinalIgnoreCase)) { only = new HashSet<int>(); foreach (var t in s[i].Substring(4).Split(',')) { int v; if (int.TryParse(t, out v)) only.Add(v); } }
            }
            var all = new System.Collections.Generic.List<SongItem>();
            foreach (var item in SongCatalog.Enumerate(fe.Services.Catalog.items)) if (item?.stage != null) all.Add(item);
            string dir = System.IO.Path.Combine(Application.persistentDataPath, "BBPC.Audit"); System.IO.Directory.CreateDirectory(dir);
            // out=NAME -> fixed file <persistent>/BBPC.Audit/NAME.jsonl; indices already present in it are SKIPPED (resume after a crash/restart), and NAME.done is written at the end.
            string file = System.IO.Path.Combine(dir, (outName != null ? outName : "audit-" + DateTime.Now.ToString("yyyyMMdd_HHmmss")) + ".jsonl");
            var already = new HashSet<int>();
            if (outName != null && File.Exists(file))
                foreach (var l in File.ReadAllLines(file)) { var m = Regex.Match(l, "^\\{\"i\":(\\d+),"); if (m.Success) already.Add(int.Parse(m.Groups[1].Value)); }
            Log("audit: " + all.Count + " canciones en el catálogo; índices " + start + ".." + (start + count - 1) + " -> " + file + (already.Count > 0 ? " (reanuda: " + already.Count + " ya hechas)" : ""));
            int pass = 0, fail = 0, skipped = 0, sinceClean = 0;
            for (int n = start; n < start + count && n < all.Count; n++)
            {
                if (already.Contains(n) || (only != null && !only.Contains(n))) continue;
                if (++sinceClean >= 25) { sinceClean = 0; GC.Collect(); yield return Resources.UnloadUnusedAssets(); }
                if (File.Exists(Path.Combine(dir, "STOP"))) { Log("audit: detenido por el archivo STOP"); break; }
                var item = all[n]; var st = item.stage; var res = new System.Collections.Generic.List<string>(); string status;
                string key = st.sid + "/" + st.aid;
                if (fe.Phase != FrontendPhase.MainRoom || fe.FullCatalog == null) { fe.OpenCapturedFlow(); yield return new WaitForSeconds(1f); }
                var rs = item.restriction;
                if (rs != null && rs.unlock_status == false && !unlock) { status = "SKIP-locked"; skipped++; AuditLine(file, n, st, status, res, 0, 0, 0); Log("AUDIT " + n + " " + key + " " + st.title + " -> " + status); continue; }
                fe.FullCatalog.SelectStage(st, true);
                float t0 = Time.realtimeSinceStartup; bool prepared = false, seen = false;
                while (Time.realtimeSinceStartup - t0 < timeout)
                {
                    if (fe.Phase == FrontendPhase.SongPreparation) seen = true;
                    if (fe.Phase == FrontendPhase.PlayRoom && fe.PlayRoom.State == RecoveredPlayState.Prepared) { prepared = true; break; }
                    if (seen && fe.Phase == FrontendPhase.MainRoom) break;
                    yield return null;
                }
                if (!prepared) { res.Add("load: " + (RecoveredSongLog.LastError.Length > 0 ? RecoveredSongLog.LastError : (seen ? "terminó sin PlayRoom" + (string.IsNullOrEmpty(fe.TutorialPreparationError) ? " (sin error registrado; restriction unlock_type=" + (item.restriction != null ? item.restriction.unlock_type.ToString() : "?") + " status=" + (item.restriction != null ? item.restriction.unlock_status.ToString() : "?") + ")" : ": " + fe.TutorialPreparationError) : "tiempo agotado en fase " + fe.Phase))); foreach (var smp in RecoveredSongLog.Samples) res.Add(smp); }
                else
                {
                    var c = fe.PlayRoom.Content; var ch = c.Chart; var a = ch.actions;
                    if (st.bpm > 0 && Mathf.Abs(ch.bpm - st.bpm) > 0.01f) res.Add("aviso: bpm chart=" + ch.bpm + " catálogo=" + st.bpm);
                    int last = ch.LastEndMs; float audioMs = c.Audio != null ? c.Audio.length * 1000f : 0;
                    // total_time is absent (0) in many charts: only compare it when present; the catalog duration is checked against the real audio length.
                    if (ch.total_time > 0 && st.duration > 0 && Mathf.Abs(ch.total_time - st.duration) > 1500) res.Add("aviso: total_time chart=" + ch.total_time + " catálogo.duration=" + st.duration);
                    if (audioMs > 0 && st.duration > 0 && Mathf.Abs(audioMs - st.duration) > 4500) res.Add("aviso: audio " + (int)audioMs + " ms vs catálogo.duration " + st.duration);
                    if (audioMs > 0 && last > audioMs + 500) res.Add("aviso: última nota termina en " + last + " ms > audio " + (int)audioMs);
                    int unordered = 0, badType = 0, badHit = 0, holdNoDur = 0;
                    for (int i = 0; i < a.Length; i++)
                    {
                        if (i > 0 && a[i].ts < a[i - 1].ts) unordered++;
                        if (a[i].action_type < 0 || a[i].action_type > 3) badType++;
                        if (a[i].action_type == 2 && a[i].duration <= 0) holdNoDur++;
                        if (a[i].hit_type < 0 || a[i].hit_type > 3) badHit++;
                    }
                    if (unordered > 0) res.Add("acciones fuera de orden: " + unordered);
                    if (badType > 0) res.Add("action_type inesperado: " + badType);
                    if (badHit > 0) res.Add("hit_type inesperado: " + badHit);
                    if (holdNoDur > 0) res.Add("aviso: holds sin duración: " + holdNoDur);
                    if (RecoveredSongLog.LastWarnings + RecoveredSongLog.LastErrors > 0) { res.Add("log: " + RecoveredSongLog.LastWarnings + " warnings, " + RecoveredSongLog.LastErrors + " errors (ver songload)"); foreach (var smp in RecoveredSongLog.Samples) res.Add(smp); }
                    int mx = 0; foreach (var am in ch.ambients) mx = Mathf.Max(mx, am.bf_index, am.gf_index, am.boss_index, am.background_index);
                    AuditLine(file, n, st, res.TrueForAll(s => s.StartsWith("aviso")) ? "PASS" : "FAIL", res, a.Length, ch.ambients.Length, mx);
                    fe.PlayRoom.Close();
                }
                status = res.TrueForAll(s => s.StartsWith("aviso")) ? "PASS" : "FAIL"; if (status == "PASS") pass++; else fail++;
                if (!prepared) AuditLine(file, n, st, "FAIL", res, 0, 0, 0);
                Log("AUDIT " + n + " " + key + " " + st.title + " (" + (RecoveredSongLog.LastMs / 1000f).ToString("0.0", CultureInfo.InvariantCulture) + " s) -> " + status + (res.Count > 0 ? ": " + string.Join(" | ", res) : ""));
                fe.OpenCapturedFlow();
                yield return new WaitForSeconds(pause);
            }
            Log("audit: resumen " + pass + " ok, " + fail + " con diferencias, " + skipped + " saltadas (bloqueadas)");
            if (outName != null && !File.Exists(Path.Combine(dir, "STOP"))) { try { File.WriteAllText(Path.Combine(dir, outName + ".done"), DateTime.Now.ToString("s")); } catch { } }
        }

        private static void AuditLine(string file, int n, SongMetadata st, string status, System.Collections.Generic.List<string> notes, int actions, int ambients, int maxIdx)
        {
            try
            {
                var sb = new System.Text.StringBuilder();
                sb.Append("{\"i\":").Append(n).Append(",\"sid\":\"").Append(st.sid).Append("\",\"aid\":\"").Append(st.aid).Append("\",\"status\":\"").Append(status).Append("\",\"actions\":").Append(actions)
                  .Append(",\"ambients\":").Append(ambients).Append(",\"maxIndex\":").Append(maxIdx).Append(",\"notes\":[");
                for (int i = 0; i < notes.Count; i++) sb.Append(i > 0 ? "," : "").Append('"').Append(notes[i].Replace("\\", "\\\\").Replace("\"", "'")).Append('"');
                sb.Append("]}\n"); System.IO.File.AppendAllText(file, sb.ToString());
            }
            catch { }
        }

        // waitsong MS [timeout=SECONDS]: espera a que Session.TimeMs >= MS (tiempo de cancion).
        private IEnumerator WaitSong(string[] s)
        {
            var fe = FindObjectOfType<RecoveredFrontend>();
            if (fe == null || fe.PlayRoom == null || fe.PlayRoom.Session == null || s.Length < 2) { Log("waitsong: sin sesion"); yield break; }
            float target = F(s[1]), timeout = 120f; for (int i = 2; i < s.Length; i++) if (s[i].StartsWith("timeout=", StringComparison.OrdinalIgnoreCase)) timeout = Mathf.Clamp(F(s[i].Substring(8)), 1f, 1800f);
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < timeout) { if (fe.PlayRoom.Session != null && fe.PlayRoom.Session.TimeMs >= target) { Log("waitsong: alcanzado " + fe.PlayRoom.Session.TimeMs); yield break; } yield return null; }
            Log("waitsong: tiempo agotado");
        }

        // waitstate NAME [timeout=SECONDS]: waits until RecoveredPlayRoom.State == NAME (Closed|Prepared|Countdown|Playing|Paused|Dead|Results), logging each change.
        private readonly List<string> logBuf = new List<string>(); private int logMark; private bool logHooked;
        private void OnLogLine(string cond, string stack, LogType type) { if (cond.StartsWith("[BBPC.Driver]", StringComparison.Ordinal)) return; lock (logBuf) { logBuf.Add(cond); if (logBuf.Count > 4000) { logBuf.RemoveRange(0, 2000); logMark = Math.Max(0, logMark - 2000); } } }
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);
        [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);
        private IEnumerator MinRestore()
        {
            var h = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle; Log("minrestore: minimizo hwnd=" + h);
            if (h == IntPtr.Zero) yield break; ShowWindow(h, 6); yield return new WaitForSecondsRealtime(2f); ShowWindow(h, 9); SetForegroundWindow(h); yield return new WaitForSecondsRealtime(1f); Log("minrestore: restaurada");
        }

        private IEnumerator WaitLog(string[] s)
        {
            if (!logHooked) { Application.logMessageReceived += OnLogLine; logHooked = true; }
            if (s.Length < 2) { Log("waitlog: falta el patron"); yield break; }
            float timeout = 120f; int skip = 0; for (int i = 2; i < s.Length; i++) { if (s[i].StartsWith("timeout=", StringComparison.OrdinalIgnoreCase)) timeout = Mathf.Clamp(F(s[i].Substring(8)), 1f, 1800f); else if (s[i].StartsWith("skip=", StringComparison.OrdinalIgnoreCase)) skip = (int)F(s[i].Substring(5)); }
            var rx = new Regex(s[1].Replace('~', ' '), RegexOptions.IgnoreCase); float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < timeout)
            {
                string hit = null;
                lock (logBuf) { while (logMark < logBuf.Count) { string l = logBuf[logMark++]; if (rx.IsMatch(l)) { if (skip-- > 0) continue; hit = l; break; } } }
                if (hit != null) { Log("waitlog: " + (hit.Length > 120 ? hit.Substring(0, 120) : hit)); yield break; }
                yield return null;
            }
            Log("waitlog: tiempo agotado " + s[1]);
        }
        private IEnumerator WaitState(string[] s)
        {
            var fe = FindObjectOfType<RecoveredFrontend>();
            if (fe == null || fe.PlayRoom == null || s.Length < 2) { Log("waitstate: sin PlayRoom o falta el estado"); yield break; }
            float timeout = 300f; for (int i = 2; i < s.Length; i++) if (s[i].StartsWith("timeout=", StringComparison.OrdinalIgnoreCase)) timeout = Mathf.Clamp(F(s[i].Substring(8)), 1f, 1800f);
            float t0 = Time.realtimeSinceStartup; var last = fe.PlayRoom.State;
            while (Time.realtimeSinceStartup - t0 < timeout)
            {
                var now = fe.PlayRoom.State;
                if (now != last) { Log("waitstate: " + last + " -> " + now + " (" + (Time.realtimeSinceStartup - t0).ToString("0.0", CultureInfo.InvariantCulture) + " s)"); last = now; }
                if (now.ToString().Equals(s[1], StringComparison.OrdinalIgnoreCase)) { Log("waitstate: alcanzado " + now); yield break; }
                yield return null;
            }
            Log("waitstate: tiempo agotado; estado actual " + fe.PlayRoom.State);
        }

        // window W H: windowed resize (the game forces a portrait 414x896 window; captures are 854x480 so a 16:9 window avoids distortion).
        private IEnumerator Resize(int w, int h)
        {
            Screen.SetResolution(Mathf.Max(320, w), Mathf.Max(240, h), FullScreenMode.Windowed);
            yield return null; yield return null; yield return new WaitForSecondsRealtime(.5f);
            Log("window " + Screen.width + "x" + Screen.height);
        }

        // Inventario de botones activos sin ningun listener (UnityEventBase.m_Calls.Count==0): candidatos a "boton que no hace nada".
                private static string FirstHandler(object calls, System.Reflection.BindingFlags bf)
        {
            try
            {
                var lf = calls.GetType().GetField("m_RuntimeCalls", bf); var lst = lf.GetValue(calls) as System.Collections.IList; if (lst == null || lst.Count == 0) return "none";
                var ic = lst[0]; var df = ic.GetType().GetField("Delegate", bf); var del = df != null ? df.GetValue(ic) as System.Delegate : null;
                if (del == null) return ic.GetType().Name; var m = del.Method; return (m.DeclaringType != null ? m.DeclaringType.Name : "?") + "." + m.Name;
            }
            catch (System.Exception e) { return "err:" + e.GetType().Name; }
        }
        private void DeadButtons(string tag)
        {
            var bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var f = typeof(UnityEngine.Events.UnityEventBase).GetField("m_Calls", bf); int total = 0, dead = 0;
            foreach (var b in FindObjectsOfType<UnityEngine.UI.Button>())
            {
                if (!b.gameObject.activeInHierarchy) continue; total++;
                object calls = f != null ? f.GetValue(b.onClick) : null; int cnt = -1;
                if (calls != null) { cnt = 0; foreach (var fn in new[] { "m_PersistentCalls", "m_RuntimeCalls" }) { var lf = calls.GetType().GetField(fn, bf); var lst = lf != null ? lf.GetValue(calls) as System.Collections.ICollection : null; if (lst == null) { cnt = -1; break; } cnt += lst.Count; } }
                if (cnt < 0) { Debug.Log("[BBPC.Dead] reflexion fallida " + b.name); continue; }
                if (cnt > 0 && b.interactable) continue;
                dead++;
                var path = b.name; var t = b.transform.parent; int d = 0; while (t != null && d++ < 6) { path = t.name + "/" + path; t = t.parent; }
                Debug.Log("[BBPC.Dead] " + tag + " " + path + " n=" + cnt + " h=" + FirstHandler(calls, bf) + " interactable=" + b.interactable);
            }
            Debug.Log("[BBPC.Dead] " + tag + " total=" + total + " dead=" + dead);
        }

        // burst <ms> <ms>...: un fotograma por instante de cancion; codifica al final para no frenar la partida entre capturas
        private IEnumerator Burst(string[] s, int n)
        {
            var fe = FindObjectOfType<RecoveredFrontend>(); if (fe == null || fe.PlayRoom == null || fe.PlayRoom.Session == null) { Log("burst: sin sesion"); yield break; }
            var tex = new List<Texture2D>(); var at = new List<int>(); float t0 = Time.realtimeSinceStartup;
            for (int i = 1; i < s.Length; i++)
            {
                float target = F(s[i]); while (Time.realtimeSinceStartup - t0 < 300f && fe.PlayRoom.Session != null && fe.PlayRoom.Session.TimeMs < target) yield return null;
                yield return new WaitForEndOfFrame(); if (fe.PlayRoom.Session == null) break; at.Add((int)fe.PlayRoom.Session.TimeMs);
                var x = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false); x.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0); tex.Add(x); yield return null;
            }
            for (int i = 0; i < tex.Count; i++) { File.WriteAllBytes(Path.Combine(folder, "burst" + n + "_" + i + ".png"), ImageConversion.EncodeToPNG(tex[i])); Destroy(tex[i]); }
            Log("burst: cancion " + string.Join(",", at));
        }
        private IEnumerator Shot(string label)
        {
            yield return new WaitForEndOfFrame();
            // screencapture module is not in Packages/manifest.json: read the frame buffer instead.
            var tex = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0); tex.Apply();
            try { File.WriteAllBytes(Path.Combine(folder, Regex.Replace(label, "[^A-Za-z0-9_-]", "_") + ".png"), ImageConversion.EncodeToPNG(tex)); Log("shot " + label); }
            finally { Destroy(tex); }
        }

        // ---- object lookup / screen rects (Unity screen pixels, origin bottom-left) ----
        private static List<Transform> Find(string pattern)
        {
            var rx = new Regex(pattern, RegexOptions.IgnoreCase); var list = new List<Transform>();
            foreach (var t in Resources.FindObjectsOfTypeAll<Transform>())
            {
                if (!t.gameObject.scene.IsValid() || !t.gameObject.activeInHierarchy) continue;
                if (rx.IsMatch(PathOf(t.gameObject))) list.Add(t);
            }
            list.Sort((a, b) => PathOf(a.gameObject).Length.CompareTo(PathOf(b.gameObject).Length));
            return list;
        }

        private static Camera CameraFor(int layer)
        {
            foreach (var c in Camera.allCameras) if (c.enabled && (c.cullingMask & (1 << layer)) != 0) return c;
            return Camera.main;
        }

        private static void Expand(ref Vector2 min, ref Vector2 max, Vector2 p)
        {
            min = Vector2.Min(min, p); max = Vector2.Max(max, p);
        }

        private static bool TryScreenRect(Transform t, out Rect r)
        {
            r = default(Rect); var min = new Vector2(float.MaxValue, float.MaxValue); var max = new Vector2(float.MinValue, float.MinValue); bool any = false;
            var rt = t as RectTransform;
            if (rt != null)
            {
                Camera cam = null; var canvas = t.GetComponentInParent<Canvas>();
                if (canvas != null) { canvas = canvas.rootCanvas; if (canvas.renderMode != RenderMode.ScreenSpaceOverlay) cam = canvas.worldCamera != null ? canvas.worldCamera : Camera.main; }
                var c = new Vector3[4]; rt.GetWorldCorners(c);
                foreach (var w in c) { Expand(ref min, ref max, RectTransformUtility.WorldToScreenPoint(cam, w)); any = true; }
            }
            else
            {
                foreach (var rd in t.GetComponentsInChildren<Renderer>())
                {
                    var cam = CameraFor(rd.gameObject.layer); if (cam == null) continue;
                    var b = rd.bounds;
                    for (int i = 0; i < 8; i++)
                    {
                        var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                        Expand(ref min, ref max, cam.WorldToScreenPoint(corner)); any = true;
                    }
                }
            }
            if (!any || max.x <= min.x || max.y <= min.y) return false;
            r = Rect.MinMaxRect(min.x, min.y, max.x, max.y); return true;
        }

        private string RefRect(Rect r)
            => "(" + Mathf.RoundToInt(r.xMin * refW / Screen.width) + "," + Mathf.RoundToInt((Screen.height - r.yMax) * refH / Screen.height) + " "
               + Mathf.RoundToInt(r.width * refW / Screen.width) + "x" + Mathf.RoundToInt(r.height * refH / Screen.height) + ")";

        private IEnumerator Inspect(string pattern, int max)
        {
            var found = Find(pattern);
            Log("inspect '" + pattern + "': " + found.Count + " coincidencias (se muestran " + Math.Min(max, found.Count) + ")");
            for (int i = 0; i < found.Count && i < max; i++)
            {
                var t = found[i]; var sb = new System.Text.StringBuilder(PathOf(t.gameObject));
                Rect r; if (TryScreenRect(t, out r)) sb.Append(" rect=" + RefRect(r));
                try
                {
                    sb.Append(" active=" + t.gameObject.activeInHierarchy + " self=" + t.gameObject.activeSelf + " lossy=" + t.lossyScale.ToString("0.##") + " local=" + t.localScale.ToString("0.##"));
                    var cvi = t.GetComponentInParent<Canvas>(); if (cvi != null) sb.Append(" canvas=" + cvi.name + "/" + cvi.renderMode + "/order=" + cvi.sortingOrder + "/override=" + cvi.overrideSorting + "/enabled=" + cvi.enabled + "/cam=" + (cvi.worldCamera != null ? cvi.worldCamera.name : "null") + "/root=" + cvi.rootCanvas.name);
                    var rtI = t as RectTransform; if (rtI != null) sb.Append(" sd=" + rtI.sizeDelta + " ap=" + rtI.anchoredPosition + " am=" + rtI.anchorMin + " aM=" + rtI.anchorMax);
                    var imI = t.GetComponent<Graphic>(); if (imI != null) sb.Append(" graphic=" + imI.GetType().Name + " en=" + imI.enabled + " a=" + imI.color.a.ToString("0.##"));
                    var an = t.GetComponent<Animator>();
                    if (an != null && an.runtimeAnimatorController != null)
                    {
                        var ci = an.GetCurrentAnimatorClipInfo(0);
                        sb.Append(" anim=" + (ci.Length > 0 ? ci[0].clip.name : "-") + "@" + an.GetCurrentAnimatorStateInfo(0).normalizedTime.ToString("0.00", CultureInfo.InvariantCulture));
                    }
                    var img = t.GetComponent<Image>(); if (img != null && img.sprite != null) sb.Append(" sprite=" + img.sprite.name);
                    var sr = t.GetComponent<SpriteRenderer>(); if (sr != null && sr.sprite != null) sb.Append(" sprite=" + sr.sprite.name);
                    var tx = t.GetComponent<Text>(); if (tx != null && !string.IsNullOrEmpty(tx.text)) sb.Append(" text=\"" + tx.text.Replace("\n", " ") + "\"");
                }
                catch (Exception e) { sb.Append(" (error leyendo componentes: " + e.GetType().Name + ")"); }
                Log(sb.Length > 700 ? sb.ToString(0, 700) + "…" : sb.ToString());
            }
            yield break;
        }

        // clip LABEL SECONDS FPS [target=REGEX] [pad=PX] [max=N]
        private IEnumerator Clip(string[] s)
        {
            string label = Regex.Replace(s.Length > 1 ? s[1] : "clip", "[^A-Za-z0-9_-]", "_");
            float seconds = Mathf.Clamp(s.Length > 2 ? F(s[2]) : 3f, .2f, 20f), fps = Mathf.Clamp(s.Length > 3 ? F(s[3]) : 5f, .5f, 20f), pad = 8f;
            string target = null; int max = 40;
            for (int i = 4; i < s.Length; i++)
            {
                var kv = s[i].Split(new[] { '=' }, 2); if (kv.Length < 2) continue;
                switch (kv[0].ToLowerInvariant())
                {
                    case "target": target = kv[1]; break;
                    case "pad": pad = F(kv[1]); break;
                    case "max": max = Mathf.Clamp((int)F(kv[1]), 1, 120); break;
                }
            }
            string dir = Path.Combine(folder, label); Directory.CreateDirectory(dir);
            float t0 = Time.realtimeSinceStartup; int count = 0; bool warned = false; Transform follow = null;
            while (count < max)
            {
                float elapsed = Time.realtimeSinceStartup - t0; if (elapsed > seconds) break;
                if (elapsed < count / fps) { yield return null; continue; }
                yield return new WaitForEndOfFrame();
                var full = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
                full.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0); full.Apply();
                Texture2D shot = full;
                if (target != null)
                {
                    if (follow == null || !follow.gameObject.activeInHierarchy) { var f = Find(target); follow = f.Count > 0 ? f[0] : null; }
                    Rect r;
                    if (follow != null && TryScreenRect(follow, out r))
                    {
                        int x = Mathf.Clamp(Mathf.FloorToInt(r.xMin - pad), 0, Screen.width - 1), y = Mathf.Clamp(Mathf.FloorToInt(r.yMin - pad), 0, Screen.height - 1);
                        int w = Mathf.Clamp(Mathf.CeilToInt(r.width + 2 * pad), 1, Screen.width - x), h = Mathf.Clamp(Mathf.CeilToInt(r.height + 2 * pad), 1, Screen.height - y);
                        shot = new Texture2D(w, h, TextureFormat.RGB24, false); shot.SetPixels(full.GetPixels(x, y, w, h)); shot.Apply();
                    }
                    else if (!warned) { Log("clip '" + label + "': target '" + target + "' no encontrado o sin rect visible; se guardan cuadros completos"); warned = true; }
                }
                try { File.WriteAllBytes(Path.Combine(dir, "f" + count.ToString("000") + ".png"), ImageConversion.EncodeToPNG(shot)); }
                finally { if (shot != full) Destroy(shot); Destroy(full); }
                count++;
            }
            Log("clip " + label + ": " + count + " cuadros en " + seconds.ToString("0.0", CultureInfo.InvariantCulture) + " s" + (target != null ? ", target=" + target : ""));
        }

        private PointerEventData NewPointer(Vector2 pos, bool right)
            => new PointerEventData(EventSystem.current) { position = pos, pressPosition = pos, button = right ? PointerEventData.InputButton.Right : PointerEventData.InputButton.Left };

        private bool Hit(PointerEventData data, out GameObject target)
        {
            target = null; var hits = new List<RaycastResult>(); EventSystem.current.RaycastAll(data, hits);
            if (hits.Count == 0) return false;
            data.pointerCurrentRaycast = data.pointerPressRaycast = hits[0]; target = hits[0].gameObject; return true;
        }

        private static string PathOf(GameObject go)
        {
            var parts = new List<string>(); for (var t = go.transform; t != null && parts.Count < 8; t = t.parent) parts.Add(t.name);
            parts.Reverse(); return string.Join("/", parts);
        }

        private IEnumerator Click(Vector2 pos, bool right)
        {
            pointer = pos;
            if (EventSystem.current == null) { Log("click: no hay EventSystem"); yield break; }
            var data = NewPointer(pos, right); GameObject target;
            if (!Hit(data, out target)) { Log("click (" + (int)pos.x + "," + (int)pos.y + ") sin objetivo"); yield break; }
            string where = PathOf(target);
            if (!allowRisky && Risky.IsMatch(where)) { Log("click BLOQUEADO (regla sin giros/compras): " + where); yield break; }
            Log("click (" + (int)pos.x + "," + (int)pos.y + ") -> " + where);
            ExecuteEvents.ExecuteHierarchy(target, data, ExecuteEvents.pointerEnterHandler);
            var press = ExecuteEvents.ExecuteHierarchy(target, data, ExecuteEvents.pointerDownHandler);
            if (press == null) press = ExecuteEvents.GetEventHandler<IPointerClickHandler>(target);
            { var dbtn = target.GetComponentInParent<UnityEngine.UI.Button>(); Log("click press=" + (press != null ? press.name : "null") + " clickHandler=" + (ExecuteEvents.GetEventHandler<IPointerClickHandler>(target) != null ? ExecuteEvents.GetEventHandler<IPointerClickHandler>(target).name : "null") + " btn=" + (dbtn != null ? dbtn.name + " interactable=" + dbtn.IsInteractable() + " listeners=" + dbtn.onClick.GetPersistentEventCount() : "none")); }
            data.pointerPress = press; data.rawPointerPress = target; data.eligibleForClick = true; data.clickCount = 1;
            yield return null;
            ExecuteEvents.ExecuteHierarchy(target, data, ExecuteEvents.pointerUpHandler);
            if (press != null && ExecuteEvents.GetEventHandler<IPointerClickHandler>(target) == press)
                ExecuteEvents.Execute(press, data, ExecuteEvents.pointerClickHandler);
            ExecuteEvents.ExecuteHierarchy(target, data, ExecuteEvents.pointerExitHandler);
            yield return null;
        }

        private IEnumerator Scroll(float notches)
        {
            if (EventSystem.current == null) yield break;
            int count = Mathf.Max(1, Mathf.RoundToInt(Mathf.Abs(notches))); float sign = Mathf.Sign(notches);
            for (int i = 0; i < count; i++)
            {
                var data = NewPointer(pointer, false); data.scrollDelta = new Vector2(0, sign); GameObject target;
                if (Hit(data, out target)) ExecuteEvents.ExecuteHierarchy(target, data, ExecuteEvents.scrollHandler);
                yield return null;
            }
            Log("scroll " + notches);
        }

        private IEnumerator Drag(Vector2 from, Vector2 to)
        {
            if (EventSystem.current == null) yield break;
            var data = NewPointer(from, false); GameObject target;
            if (!Hit(data, out target)) { Log("drag sin objetivo"); yield break; }
            if (!allowRisky && Risky.IsMatch(PathOf(target))) { Log("drag BLOQUEADO: " + PathOf(target)); yield break; }
            Log("drag -> " + PathOf(target));
            var press = ExecuteEvents.ExecuteHierarchy(target, data, ExecuteEvents.pointerDownHandler);
            data.pointerPress = press; data.rawPointerPress = target;
            var dragger = ExecuteEvents.GetEventHandler<IDragHandler>(target);
            data.pointerDrag = dragger;
            ExecuteEvents.Execute(dragger, data, ExecuteEvents.initializePotentialDrag);
            ExecuteEvents.Execute(dragger, data, ExecuteEvents.beginDragHandler); data.dragging = true;
            const int frames = 12;
            for (int i = 1; i <= frames; i++)
            {
                var next = Vector2.Lerp(from, to, i / (float)frames); data.delta = next - data.position; data.position = next;
                ExecuteEvents.Execute(dragger, data, ExecuteEvents.dragHandler); yield return null;
            }
            ExecuteEvents.Execute(dragger, data, ExecuteEvents.endDragHandler); data.dragging = false;
            ExecuteEvents.ExecuteHierarchy(target, data, ExecuteEvents.pointerUpHandler);
            pointer = to;
        }
    
        // Barrido de botones: registra cada Button activo con su numero de listeners (runtime via reflexion de UnityEventBase.m_Calls + persistentes). No pulsa nada.
        static void SweepButtons(string label)
        {
            var calls = typeof(UnityEngine.Events.UnityEventBase).GetField("m_Calls", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            int total = 0, dead = 0;
            foreach (var b in FindObjectsOfType<UnityEngine.UI.Button>())
            {
                if (b == null || !b.gameObject.activeInHierarchy) continue; total++;
                int rt = -1, pc = b.onClick.GetPersistentEventCount();
                try { object cl = calls != null ? calls.GetValue(b.onClick) : null; if (cl != null) { var rf = cl.GetType().GetField("m_RuntimeCalls", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance); var lst = rf != null ? rf.GetValue(cl) as System.Collections.IList : null; if (lst != null) rt = lst.Count; } } catch { }
                bool extra = b.GetComponent<UnityEngine.EventSystems.EventTrigger>() != null;
                var path = b.name; for (var t = b.transform.parent; t != null; t = t.parent) path = t.name + "/" + path;
                bool vis = b.targetGraphic != null && b.targetGraphic.raycastTarget && b.targetGraphic.canvasRenderer.GetAlpha() > 0.01f;
                bool isDead = rt <= 0 && pc == 0 && !extra; if (isDead) dead++;
                Debug.Log("[BBPC.Sweep] " + label + (isDead ? " DEAD " : " ok ") + path + " rt=" + rt + " pc=" + pc + " trig=" + extra + " inter=" + b.interactable + " ray=" + vis);
            }
            Debug.Log("[BBPC.Sweep] " + label + " total=" + total + " dead=" + dead);
        }
}
}
