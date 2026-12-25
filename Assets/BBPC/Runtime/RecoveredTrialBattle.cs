using System;
using System.Collections;
using System.Collections.Generic;
using BBPC.Gameplay;
using UnityEngine;

namespace BBPC.UnityRuntime
{
    // Partida de Trial contra el ghost: GET battle/trial/process/resource?process_id (data.process{actions[ts_hit_offset,hit_result], miss_events}) = grabacion del maker.
    // Se juega con la tuberia normal (PrepareRemoteStageFlow con el stage del level). El HUD VS (score propio / ghost, barra de vida, tiempo) sustituye al del port:
    // el ghost suma HitVs(hit_result) en su ts_hit_offset (como los registros CPU de WorldBoss), los miss_events restan. Score propio = suma HitVs de los golpes juzgados (VSScoreHelper, full = dificultad*1000).
    // HUD = MainCanvas de la escena TrialChallengeRoom (level36; pack HudPack) via RecoveredVsHud (mismos VSScoreGroup/VSLifeBar/VSPlayTimeBar) + TrialConditionPresenter (umbrales record_info.scores).
    public sealed class RecoveredTrialBattle : MonoBehaviour
    {
        public static string SimProcessFile; // Development: process grabado (LOG_NET_v3 #212)
        public static double LiveScore = -1; public static int LiveFull;
        private RecoveredFrontend fe; private RecoveredTrialList.Level lv; private RecoveredVsHud hud; private WbProc proc; private List<KeyValuePair<int, float>> ghost; private int cursor; private double ghostScore, ownScore; private int comboTotal = 1, full = 3000; private bool attached, ended; private RecoveredTrialLoading loading;
        // Rol(es) propios. TrialGameManager.SetAsset (6.0.6 0x2AA933C): VSTeamRolesManager (equipo de VS del perfil, battle_bfs) o, si esta vacio, el BF equipado; TrialRoleAsset.LoadBfPrefabs quita los huecos. Mas de uno -> notas SwitchBF con icono propio.
        public static RecoveredServerRole[] SimOwnRoles; // solo Development (paso trialown): equipo simulado
        private readonly List<RecoveredServerRole> ownRoles = new List<RecoveredServerRole>(); private readonly List<string> ownMd5 = new List<string>(); private readonly List<List<RecoveredRoleDecors.Part>> ownDecors = new List<List<RecoveredRoleDecors.Part>>(); private int bfCur; private readonly HashSet<RecoveredStageNote> switched = new HashSet<RecoveredStageNote>(); private static Sprite switchSprite;
        private string[] makerMd5; private readonly List<RecoveredServerRole> makerRoles = new List<RecoveredServerRole>(); private int bossCur; private int fmCur; private bool[] fmDone, geDone; private readonly Dictionary<string, RecoveredEntryEffectPlayer.Pack> godPacks = new Dictionary<string, RecoveredEntryEffectPlayer.Pack>(); private bool godBusy; private bool[] emDone; private string makerAuid; private RecoveredBattleEmoji emoji; private RectTransform emoAnchor; // rol(es) del maker (record_info.battle_bfs) + replay: free_moves (BossAnimator) y god_effects type 2 (cambio de rol)
        public class Env { public int status; public WbProcWrap data; }

        public static void Begin(RecoveredFrontend f, RecoveredTrialList.Level level)
        {
            var go = new GameObject("BBPC.TrialBattle"); go.transform.SetParent(f.transform, false); var b = go.AddComponent<RecoveredTrialBattle>(); b.fe = f; b.lv = level; b.StartCoroutine(b.Run());
        }

        private IEnumerator Run()
        {
            LiveScore = -1; string body = null; string pid = lv.record_info != null ? lv.record_info.process_id : null;
            if (!string.IsNullOrEmpty(SimProcessFile)) body = System.IO.File.ReadAllText(SimProcessFile);
            else if (!string.IsNullOrEmpty(pid)) yield return fe.Services.FetchObserved(RecoveredReadContracts.TrialProcessResource, v => body = v, new Dictionary<string, string> { { "season_id", (fe.Services.Season != null ? fe.Services.Season.season_id : 0).ToString() }, { "process_id", pid } });
            try { var env = body != null ? SongCatalog.Read<Env>(body) : null; proc = env != null && env.data != null ? env.data.process : null; } catch (Exception e) { Debug.LogWarning("[BBPC.TrialBattle] process ilegible: " + e.Message); }
            if (proc != null && proc.god_effects != null) { int g1 = 0, g2 = 0; foreach (var g in proc.god_effects) { if (g.type == 1) g1++; else if (g.type == 2) g2++; } Debug.Log("[BBPC.TrialBattle] god_effects type1=" + g1 + " type2=" + g2 + " skill_effects=" + (lv.skill_effects != null ? lv.skill_effects.Length : 0)); }
            Debug.Log("[BBPC.TrialBattle] process " + pid + " acciones=" + (proc != null && proc.actions != null ? proc.actions.Length : 0) + " miss=" + (proc != null && proc.miss_events != null ? proc.miss_events.Length : 0));
            RecoveredTrial.Pending = lv; loading = RecoveredTrialLoading.Show(fe, lv); // escena TrialLoading (level34)
            if (lv.record_info != null && lv.record_info.battle_bfs != null) foreach (var r in lv.record_info.battle_bfs) if (r != null && !string.IsNullOrEmpty(r.rid)) makerRoles.Add(r); makerMd5 = new string[makerRoles.Count]; // LoadBfPrefabs/LoadAllHeadIcons: sin huecos
            for (int i = 0; i < makerMd5.Length; i++) // TrialLoadingPresenter._LoadAssets: roles del maker (battle_bfs) antes de la partida
            {
                var r = makerRoles[i]; if (r.animation == null || string.IsNullOrEmpty(r.animation.md5)) continue; string err = null;
                yield return RecoveredDynamicRoles.PrepareRole(r.rid, r.animation.url, r.animation.md5, null, e => err = e, () => this == null, "BF");
                if (err != null) Debug.LogWarning("[BBPC.TrialBattle] rol del maker " + r.rid + " no cargado: " + err); else makerMd5[i] = r.animation.md5;
            }
            var su = fe.Account != null && fe.Account.ServerProfile != null ? fe.Account.ServerProfile.user : null;
            var team = SimOwnRoles ?? (su != null ? su.battle_bfs : null); if (team != null) foreach (var r in team) if (r != null && !string.IsNullOrEmpty(r.rid)) ownRoles.Add(r);
            if (ownRoles.Count == 0 && su != null && su.bf != null && !string.IsNullOrEmpty(su.bf.rid)) ownRoles.Add(su.bf);
            RecoveredRoleDecors.SimEquip(ownRoles);
            foreach (var r in ownRoles)
            {
                ownMd5.Add(null); ownDecors.Add(new List<RecoveredRoleDecors.Part>()); yield return RecoveredRoleDecors.Prepare(fe, r, ownDecors[ownDecors.Count - 1], () => this == null); /* TrialRoleAsset.LoadBfDecorAsset; el rol del maker va sin decoraciones: UpdateDecorAsset 0x2A98664 sale si playType != 1 */ if (r.animation == null || string.IsNullOrEmpty(r.animation.md5) || r.rid == "__DEFAULT_BF__") continue; string err = null;
                yield return RecoveredDynamicRoles.PrepareRole(r.rid, r.animation.url, r.animation.md5, null, e => err = e, () => this == null, "BF");
                if (err != null) Debug.LogWarning("[BBPC.TrialBattle] rol propio " + r.rid + " no cargado: " + err); else ownMd5[ownMd5.Count - 1] = r.animation.md5;
            }
            // TrialRoleAsset.LoadWinAsset: por cada skill_effect (eff_id -> animation) descarga el bundle del kill-effect (WinAssetsModel con HugeKillConfigs); falla = sin efecto (TrialGameManager.winAssets sin esa clave, DealSkill no hace nada).
            StartCoroutine(LoadGodPacks()); // en paralelo con la preparacion del stage (el primer kill divino llega mucho despues del inicio)
            fe.StartCoroutine(fe.PrepareRemoteStageFlow(new SongItem { stage = lv.stage, restriction = new SongRestriction { unlock_status = true } }, true));
            float t0 = Time.realtimeSinceStartup;
            while (!ended)
            {
                var pr = fe.PlayRoom;
                if (!attached && fe.Phase == FrontendPhase.PlayRoom && pr != null && pr.Session != null && (pr.State == RecoveredPlayState.Prepared || pr.State == RecoveredPlayState.Countdown || pr.State == RecoveredPlayState.Playing)) Attach();
                if (!attached && Time.realtimeSinceStartup - t0 > 240f) break;
                if (attached) { if (pr == null || pr.State == RecoveredPlayState.Closed || pr.State == RecoveredPlayState.Results) break; Tick(); }
                yield return null;
            }
            if (loading != null) { loading.Dispose(); loading = null; }
            if (hud != null) { hud.Dispose(); hud = null; }
            if (fe.PlayRoom != null) { fe.PlayRoom.NoteSpawned -= OnSwitchNote; fe.PlayRoom.SetVsMode(false); }
            Destroy(gameObject);
        }

        private IEnumerator LoadGodPacks()
        {
            if (lv.skill_effects != null) foreach (var se in lv.skill_effects)
            {
                if (se == null || se.type != 1 || string.IsNullOrEmpty(se.eff_id) || se.animation == null || godPacks.ContainsKey(se.eff_id)) continue; string eid = se.eff_id, gerr = null; RecoveredEntryEffectPlayer.Pack gp = null;
                yield return RecoveredEntryEffectPlayer.Prepare(se.animation, p => gp = p, e => gerr = e, () => this == null);
                if (gp != null) godPacks[eid] = gp; else Debug.LogWarning("[BBPC.TrialBattle] kill divino " + eid + " no cargado: " + gerr);
            }
        }

        private double Hit(HitQuality q) { double one = (double)full / comboTotal; switch (q) { case HitQuality.Perfect: return one; case HitQuality.Great: return one * 0.75; case HitQuality.Good: return one * 0.5; case HitQuality.Miss: return -one; default: return 0; } }

        private void Attach()
        {
            attached = true; if (loading != null) { loading.Dispose(); loading = null; } var pr = fe.PlayRoom; var s = pr.Session;
            comboTotal = Math.Max(1, s.Summary().nodeCount); full = lv.stage.CurrentDifficulty * 1000; ownScore = 0;
            var prevJ = s.Judged; s.Judged = (n, q) => { if (prevJ != null) prevJ(n, q); if (n.Human) { ownScore = Math.Min(full, Math.Max(0.0, ownScore + Hit(q))); /* suelo 0 y tope por golpe: TrialPlayRoomPresenter -> VSDealRecord -> VSAddPlayerScore 0x2CF8D3C */ LiveScore = ownScore; LiveFull = full; if (q != HitQuality.Miss && hud != null) hud.HitHead(true); if (n.Action.action_flag == 1 && switched.Add(n) && q != HitQuality.Miss) SwitchBf(n.Action.key); } };
            ghost = new List<KeyValuePair<int, float>>(); double one = (double)full / comboTotal;
            if (proc != null && proc.actions != null) foreach (var a in proc.actions) ghost.Add(new KeyValuePair<int, float>(a.ts_hit_offset, (float)Hit((HitQuality)a.hit_result)));
            if (proc != null && proc.miss_events != null) foreach (var m in proc.miss_events) ghost.Add(new KeyValuePair<int, float>(m.ts, (float)-one));
            ghost.Sort((x, y) => x.Key.CompareTo(y.Key));
            pr.SetVsMode(true);
            fmDone = new bool[proc != null && proc.free_moves != null ? proc.free_moves.Length : 0]; geDone = new bool[proc != null && proc.god_effects != null ? proc.god_effects.Length : 0]; emDone = new bool[proc != null && proc.emoticon_send_actions != null ? proc.emoticon_send_actions.Length : 0];
            if (pr.Roles != null) { pr.Roles.BossManual = true; pr.Roles.BeginVsRoles(); pr.Roles.IgnoreAmbients(); ApplyBf(0); ApplyBoss(0); StartCoroutine(RecoveredRoleDecors.ShowOnStart(pr)); pr.NoteSpawned += OnSwitchNote; } // InstantiateGameEnv: InstantiateBfByIndex(0) + InstantiateBossByIndex(0)
            s.NoDeath = true; // TrialPlayRoomPresenter: currentBlood<1 solo incrementa un contador de PlayRoomCenter (+0x78); sin Revive/GameOver por vida (Ghidra TrialScene, grep Revive vacio)
            string rival = lv.player != null && lv.player.user != null ? System.Text.RegularExpressions.Regex.Replace(lv.player.user.screen_name ?? "", "<[^>]+>", "") : "";
            hud = RecoveredVsHud.Create(fe, pr, 1, rival, "", "", lv.stage.CurrentDifficulty, s.FinishDuration, RecoveredTrial.HudPack, lv.record_info != null ? lv.record_info.scores : null, lv.stars); // pack level36 MainCanvas (TrialChallengeRoom) con TrialCondition
            if (hud != null) { HeadIcons(ownRoles.Count > 0 ? ownRoles[0] : null, makerRoles.Count > 0 ? makerRoles[0] : null); if (ownRoles.Count == 0) hud.DefaultHeadIcon("BFHeadIcon"); if (makerRoles.Count == 0) hud.DefaultHeadIcon("BossHeadIcon"); hud.PlaceInfos(pr.Roles); } // TrialChallengePresenter.Start: VSLifeBar.SetHeadIcon(bfHeadIcons[0], godHeadIcons[0])
            if (hud != null && hud.Mc != null && emDone.Length > 0) // el emoticono del maker cuelga del rol boss (RoleDecorContainer.ShowEmoji); aqui un ancla UI que sigue al boss en pantalla
            {
                var ag = new GameObject("BBPC.MakerEmoAnchor", typeof(RectTransform)); emoAnchor = (RectTransform)ag.transform; emoAnchor.SetParent(hud.Mc, false); emoAnchor.anchorMin = emoAnchor.anchorMax = new Vector2(.5f, .5f); emoAnchor.sizeDelta = Vector2.zero;
                string maker = lv.player != null && lv.player.user != null ? lv.player.user.auid : "maker"; var an = emoAnchor;
                emoji = RecoveredBattleEmoji.AttachReceiver(fe, hud.Mc, a => an, fe.Services.Identity.Auid, 1, "BBPC.TrialBattle"); makerAuid = maker;
            }
            if (proc != null && proc.actions != null) // celdas CPU = registro del maker; TrialChallengePresenter b__1 0x2AA06E8: efecto de tecla en cada golpe que no sea Miss. El rol del maker no se anima por notas (BossManual)
            {
                var cells = new RecoveredRivalRecord();
                foreach (var a in proc.actions) { int q = RecoveredLegacyRules.RecordedHitResult(a.hit_result == 0 ? -1 : a.hit_result, a.ts, a.ts_hit_offset, a.ts_hit_end); cells.Add(a.ts, a.key, a.ts_hit_offset, a.ts_hit_end, q, a.hit_result == 0 || a.hit_check_count < 0 ? RecoveredRivalRecord.ByEnd : a.hit_check_count); }
                cells.Attach(s); s.CpuPoint = (n, q, check) => { if (q != HitQuality.Miss && hud != null) hud.RivalKey(n.Action.key, false); };
            }
            Debug.Log("[BBPC.TrialBattle] emoticonos del maker: acciones=" + emDone.Length + " info=" + (proc != null && proc.emoticon_info != null ? proc.emoticon_info.Count : -1) + " receptor=" + (emoji != null) + " hud.Mc=" + (hud != null && hud.Mc != null));
            if (pr.State == RecoveredPlayState.Prepared) pr.StartPreparedPlayback(); // TrialChallengePresenter.StartGame: cuenta atras automatica (CountDownContainer) al terminar la carga
            Debug.Log("[BBPC.TrialBattle] HUD adjunto; nodos=" + comboTotal + " full=" + full + " ghost eventos=" + ghost.Count);
        }

        // TrialAnimationPresenter.InstantiateBossByIndex: prefab bf_play del rol del maker -> RoleDecorContainer boss en espejo (0x2ACD618: UpdateRoleFromPrefab + SetRoleMirror(true)), igual que en VS 1v1; SetLeftHeadIcon = icono de cabeza del rol.
        private void ApplyBoss(int i)
        {
            var rr = fe.PlayRoom != null ? fe.PlayRoom.Roles : null; if (rr == null) return; if (makerRoles.Count == 0) { rr.SetVsRole(true, null); return; } if (i < 0 || i >= makerMd5.Length || i > 0 && makerMd5[i] == null) return;
            if (!rr.SetVsRole(true, makerMd5[i])) Debug.LogWarning("[BBPC.TrialBattle] rol " + makerRoles[i].rid + " sin cargar: BF_Default");
            bossCur = i; Debug.Log("[BBPC.TrialBattle] boss = rol del maker " + i + " " + makerRoles[i].rid);
            if (Debug.isDebugBuild && rr.BossRoot != null && rr.BfRoot != null) Debug.Log("[BBPC.TrialBattle] x boss=" + RecoveredRolePresentation.Pivot(rr.BossRoot).position.x.ToString("0.00") + " bf=" + RecoveredRolePresentation.Pivot(rr.BfRoot).position.x.ToString("0.00"));
            if (hud != null) { HeadIcons(null, makerRoles[i]); hud.PlaceInfos(rr, 1); }
        }
        private void HeadIcons(RecoveredServerRole self, RecoveredServerRole maker) { var cv = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>(); cv.AllowRemote = Application.isPlaying; hud.SetHeadIcons(cv, self, maker); }

        // TrialAnimationPresenter.InstantiateBfByIndex 0x2ACD1A4: prefab del rol propio en bfContainer (sin prefab, BF_Default) y etiqueta recolocada.
        private void ApplyBf(int i)
        {
            var rr = fe.PlayRoom != null ? fe.PlayRoom.Roles : null; if (rr == null) return; bfCur = i; var r = i < ownRoles.Count ? ownRoles[i] : null; bool own = rr.SetVsRole(false, r != null ? ownMd5[i] : null); rr.SetVsDecors(false, r != null ? ownDecors[i] : null);
            Debug.Log("[BBPC.TrialBattle] bf = rol propio " + (i + 1) + "/" + ownRoles.Count + " " + (own ? r.rid : "BF_Default") + " t=" + (int)fe.PlayRoom.Session.TimeMs);
            if (hud != null) { HeadIcons(r, null); hud.PlaceInfos(rr, 0); }
        }
        // ViewModelNeedRecord 0x2AD3248 -> TrySwitchRole 0x2ACE188: nota propia con action_flag 1 acertada (en un hold, su cabeza) -> TryInstantiateNextBf 0x2ACD0A4 (siguiente, con vuelta al primero) y VSRefreshWith anima el nuevo. Sin efecto ni sonido propios del cambio.
        private void SwitchBf(int key)
        {
            if (ownRoles.Count < 2) return; ApplyBf((bfCur + 1) % ownRoles.Count); fe.PlayRoom.Roles.PlayVsHit(false, key);
        }
        // SingleHit/SingleHoldBeatmapCell.RefreshHeadSpriteIfInVersusPlayRoom, rama TrialGameManager.IsChallengeMode: solo celdas propias y con mas de un rol (IsSinglePrefabAsset false): switchLight, 156x156.
        private void OnSwitchNote(RecoveredStageNote n, RecoveredUiTree tree)
        {
            if (n.Action.action_flag != 1 || !n.Human || ownRoles.Count < 2) return; var head = tree.Find("HeadNode"); var im = head != null ? head.GetComponent<UnityEngine.UI.Image>() : null; if (im == null) return;
            if (switchSprite == null) { var t = new Texture2D(2, 2, TextureFormat.RGBA32, false); t.LoadImage(System.IO.File.ReadAllBytes(System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/VsSwitch/note_switch.png"))); switchSprite = Sprite.Create(t, new Rect(0, 0, t.width, t.height), new Vector2(0.5f, 0.5f)); }
            im.sprite = switchSprite; ((RectTransform)head.transform).sizeDelta = new Vector2(156f, 156f);
        }

        // TrialChallengePresenter.Update: RestoreEmptyHit (1 free_move por frame: primero no hecho con ts < playingTs -> boss key success), RestoreRoleSwitch (god_effects type 2: siguiente rol del maker).
        // CheckEmoticonSimSend (0x2A9B8AC): 1o de emoticon_send_actions sin enviar con ts < playingTs -> emoticon_info[eid] -> notificacion 0xe (modelo, auid del maker) -> EmoticonPresenters: ajeno + mute = ignorar; si no RoleDecorContainer.ShowEmoji (2 s, autohide).
        private void Replay(float ts)
        {
            var es = proc != null ? proc.emoticon_send_actions : null;
            if (es != null && emoji != null) for (int k = 0; k < es.Length; k++) if (!emDone[k] && es[k].ts < ts)
            {
                emDone[k] = true; WbEmoInfo inf; if (proc.emoticon_info == null || es[k].eid == null || !proc.emoticon_info.TryGetValue(es[k].eid, out inf) || inf == null || inf.asset == null || inf.asset.android == null) { Debug.LogWarning("[BBPC.TrialBattle] emoticono " + es[k].eid + " sin emoticon_info/asset.android"); break; }
                Debug.Log("[BBPC.TrialBattle] emoticono del maker " + es[k].eid + " ts=" + es[k].ts); emoji.Receive(makerAuid, "{\"eid\":\"" + es[k].eid + "\",\"asset\":{\"android\":{\"url\":\"" + inf.asset.android.url + "\",\"md5\":\"" + inf.asset.android.md5 + "\"}}}"); break;
            }
            if (emoAnchor != null && fe.PlayRoom.Roles != null && fe.PlayRoom.Roles.BossRoot != null && fe.PlayRoom.Roles.SceneCamera != null)
            {
                var vp = fe.PlayRoom.Roles.SceneCamera.WorldToViewportPoint(RecoveredRolePresentation.Pivot(fe.PlayRoom.Roles.BossRoot).position); var mr = ((RectTransform)emoAnchor.parent).rect;
                emoAnchor.anchoredPosition = new Vector2((vp.x - .5f) * mr.width, (vp.y - .5f) * mr.height);
            }
            var fm = proc != null ? proc.free_moves : null;
            if (fm != null) for (int k = 0; k < fm.Length; k++) if (!fmDone[k] && fm[k].ts < ts) { fmDone[k] = true; fe.PlayRoom.Roles.PlayBossKey(fm[k].key, ts); break; }
            var ge = proc != null ? proc.god_effects : null;
            if (ge != null) for (int k = 0; k < ge.Length; k++) if (!geDone[k] && ge[k].type == 1 && ts > ge[k].ts) // RestoreGodSkill: primer god_effect type 1 sin hacer -> DealSkill(eff_id): solo si hay WinAsset de ese id
            {
                geDone[k] = true; RecoveredEntryEffectPlayer.Pack gp; if (!string.IsNullOrEmpty(ge[k].eff_id) && godPacks.TryGetValue(ge[k].eff_id, out gp)) fe.StartCoroutine(GodKill(gp, ge[k].eff_id)); break;
            }
            if (ge != null) for (int k = 0; k < ge.Length; k++) if (!geDone[k] && ge[k].type == 2 && ts > ge[k].ts) { geDone[k] = true; if (bossCur + 1 < makerMd5.Length) ApplyBoss(bossCur + 1); break; }
        }

        // RestoreSkills.GodKillEffect (0x2A97204, selfWin=false): killer = rol del maker (boss), victima = rol propio (BF). config = HugeKillConfigs.GetKillConfig(killerGod=false, victimGod=false) = smallEvenConfig (IsGod no se fija en Trial).
        // 1) killer.RoleGodMode.DivineAttackState(true): sube localY a 2 en 0.5 s (DOLocalMoveY, OutQuad); 2) Delay 700 ms; 3) DismissUnderAttackEffect + ShowUnderAttackEffectWithDuration(config) sobre la victima y Delay(animDurationMs);
        // 4) killer.DivineAttackState(false): vuelve a 0. NO portado: GodFly (flyAnimator), godMaterial, particulas lizi/quan del RoleGodMode y reposicion de VSBattlerInfoText (no hay RoleGodMode en los roles del port).
        private IEnumerator GodKill(RecoveredEntryEffectPlayer.Pack pack, string id)
        {
            var rr = fe.PlayRoom != null ? fe.PlayRoom.Roles : null; if (rr == null || rr.BossRoot == null || rr.BfRoot == null) yield break;
            if (godBusy) yield break; godBusy = true; var killer = rr.Slot(true).container; var victim = rr.BfRoot; Debug.Log("[BBPC.TrialBattle] kill divino " + id + " dur=" + pack.DurationSec + " s");
            float y0 = killer.localPosition.y; yield return Move(killer, y0, y0 + 2f);
            yield return new WaitForSeconds(0.7f);
            if (victim != null)
            {
                bool fin = false; var par = victim.transform.parent != null ? victim.transform.parent : victim.transform;
                var pl = RecoveredEntryEffectPlayer.Play(pack, par, true, () => fin = true, victim.layer); pl.transform.localPosition = Vector3.zero; pl.AttachRole(victim);
                float lim = pack.DurationSec + 5f; while (!fin && lim > 0f) { lim -= Time.deltaTime; yield return null; }
            }
            if (killer != null) yield return Move(killer, killer.localPosition.y, y0);
            godBusy = false;
        }
        private static IEnumerator Move(Transform t, float from, float to)
        {
            for (float e = 0f; e < 0.5f && t != null; e += Time.deltaTime) { float k = e / 0.5f; k = 1f - (1f - k) * (1f - k); var p = t.localPosition; p.y = Mathf.Lerp(from, to, k); t.localPosition = p; yield return null; }
            if (t != null) { var p = t.localPosition; p.y = to; t.localPosition = p; }
        }

        private void Tick()
        {
            var s = fe.PlayRoom.Session; if (hud == null || s == null) return;
            while (cursor < ghost.Count && ghost[cursor].Key <= s.TimeMs) ghostScore = Math.Min(full, Math.Max(0.0, ghostScore + ghost[cursor++].Value)); // VSAddRivalScore 0x2CF90BC
            Replay(s.TimeMs); hud.SetScores(RecoveredVsRound.I(ownScore), RecoveredVsRound.I(ghostScore)); hud.SetTime(s.TimeMs);
        }
    }
}
