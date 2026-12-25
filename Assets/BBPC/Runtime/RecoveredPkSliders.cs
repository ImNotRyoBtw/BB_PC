using System;
using System.Collections.Generic;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // SliderUIInfoConfig (bundle CDN descargado y convertido en runtime, ver EnsureBar; antes: offline "pk_bar" de pk_phases_v2[].pk_bar; ScriptableObject slider_config) convertido por tools\freeplay\pk_bar_convert.py a StreamingAssets\Recovered606\PkBars\<md5>\config.json + PNG.
    [Serializable] public sealed class PkSpr { public string file, name; public float ppu; public float[] pivot, border; }
    [Serializable] public sealed class PkSliderInfo { public Vector2 bgPos, bgSize; public PkSpr bgSprite; public int isBgLastIndex; public Vector2 sliderPos1, sliderSize1; public PkSpr bgSliderSprite1, fgSliderSprite1; public Vector2 sliderSize2; public PkSpr bgSliderSprite2, fgSliderSprite2; }
    [Serializable] public sealed class PkTitleInfo { public Vector2 size, pos; public PkSpr bgSprite, fgSprite; }
    [Serializable] public sealed class PkBarConfig { public PkSliderInfo sliderUIInfo; public PkTitleInfo titleUIInfo; }

    // PkSliders (PlayRoom.S14Effect, Ghidra PkSliders.c) + maquina de estados de PkPhase/PlayRoomPkPresenter (UpdatePkType 0x2812BF8: Prepare en [start-5000,start), Start en [start,end], Finish en (end,end+2000], Execute despues).
    // Prefab: UI/Stage/PKSliders del pack del HUD (level11). El original ejecuta PrepareSlider/ShowSlider/UpdateProgress/RefreshScore/RefreshAnim/FinishSlider; aqui lo dispara RecoveredRoomBattle (VS 1v1 simulado con pk_phases_v2 del 1210).
    // Escala x1,3 del que va delante: confirmada en Ghidra PkSliders.RefreshScore 0x28153C4 (fVar*1.3; BOSS=players[0] si self<rival).
    // PkSliders.Init (rColor/sColor/playType/UIShadow/flip) y el SetHeadIcon(IconInfo) solo los llama TeamPkPresenter (TeamPkPresenter._Init_d__12); PlayRoomPkPresenter (1v1) no los usa -> no aplican aqui.
    // NO portado: SendPkScore/SyncPkScore (red). Efectos de fase: S28 es theme 2 (RunSeason): sin settlement/coin (solo S20/21/23/24/25) y sin NPC (las fases no traen npc); S22 si aplica IntenseChasingEffectController (RecoveredIntenseChasing: StartPk en Show, FinishPk al pasar end, ExecutePk en Finish). VSRacePresenter.LockedPkRace/RefreshPkRace (0x280E1FC/0x280E208) NO portado: solo congela/ejecuta el cambio de lado de los RoleDecorContainer (RaceComponent.PrepareSwitch/DOLocalMoveX +-3,08), sin efecto en HUD (zona MCP: roles). Lo otro que muestra es win_animation (S12MidEffectConfig sobre el rol perdedor, requiere RoleDecor/OffenseAndDefense, zona MCP). Evidencia: analysisgent-reportss-pk-effects.md
    public sealed class RecoveredPkSliders : MonoBehaviour
    {
        private const int AdvancePrepareMs = 5000, FinishWaitMs = 2000; // PlayRoomPkPresenter (prefab: advancePrepareMsTime 5000, finishWaitMsTime 2000)
        private sealed class Phase { public int type, start, end, selfScore, rivalScore, selfMax, rivalMax; public string barMd5, barUrl; public RecoveredVs1210PkResolution res; public RecoveredVs1210Pk raw; public RecoveredEntryEffectPlayer.Pack pack; public bool loading; public List<int[]> rivalHits = new List<int[]>(), allyHits = new List<int[]>(); public int allyScore; }
        private readonly List<Phase> phases = new List<Phase>();
        private RecoveredFrontend fe; private Transform root;
        private Image progress, titleBg, titleFg, conFg, selfFg, rivalFg; private Slider conSlider, selfSlider, rivalSlider;
        private GameObject concurrentObj, sequentialObj; private Text rivalText, selfText;
        private readonly List<RawImage> bossImages = new List<RawImage>(), bfImages = new List<RawImage>();
        private readonly List<RecoveredUiClipPlayer> bossAnims = new List<RecoveredUiClipPlayer>(), bfAnims = new List<RecoveredUiClipPlayer>();
        private RecoveredUiClipPlayer concurrentAnim; private Transform[] players = new Transform[2]; // [0] = BOSS, [1] = BF
        private List<Image> s15Images = new List<Image>(); private List<RectTransform> conS15Trans = new List<RectTransform>(); private RectTransform titleBgRect, titleFgRect;
        private RecoveredVsRace race; private bool selfBoss; private RecoveredIntenseChasing chasing; private int idx = -1, cur, phaseType; private bool executing, isDown; private int lastRivalSeen = -1; private float selfAnimTimer, rivalAnimTimer; private long startMs, endMs;

        public static RecoveredPkSliders Attach(RecoveredFrontend fe, RecoveredVsHud hud, RecoveredVs1210Pk[] pk, string selfName, string rivalName, IList<WbAct> rivalActions, IList<RecoveredStageNote> notes)
        {
            if (hud == null || hud.PkRoot == null || pk == null || pk.Length == 0) return null;
            var c = hud.PkRoot.gameObject.AddComponent<RecoveredPkSliders>(); c.chasing = RecoveredIntenseChasing.Create(fe); c.legacy = RecoveredLegacyPresentation.Attach(c.gameObject, fe, hud.PkRoot); // S22 (RunSeason): IntenseChasingEffectController; S29 (theme 6): VSLegacyController.StopLegacySettlement
            try { c.Build(fe, hud.PkRoot, hud.Tree, hud.PackData, hud.AnimData, pk, selfName, rivalName, rivalActions, notes); } catch (Exception e) { Debug.LogWarning("[BBPC.PkSliders] " + e); }
            return c;
        }

        // 3v3 (TeamPkPresenter, level22 MainCanvas/UI/Stage/PKSliders). TeamPkPresenter._Init_d__12: PkSliders.Init(playType, rival=nombre de faccion rival, self=nombre de faccion propia, rColor, sColor) +
        // SetHeadIcon(IconInfo rival, IconInfo self). playType = 2 si la faccion propia es par (Boss) / 1 si impar (BF) (hash &1). Sin red: puntos de aliados/rivales = registros (SetTeamHits).
        // Resolucion de la fase: theme 6 -> TeamLegacyController.StopLegacySettlement (RecoveredLegacyPresentation.LaunchTeam); resto -> GeneralKillEffect (ExecuteRoutine) y TeamRacePresenter (TvRoles).
        public static RecoveredPkSliders AttachTeam(RecoveredFrontend fe, Transform pkRoot, RecoveredUiTree tree, RecoveredUiData pack, UcData anim, RecoveredVs1210Pk[] pk, IList<RecoveredStageNote> notes, string selfName, string rivalName, Color selfColor, Color rivalColor, int playType, Texture selfIcon, Texture rivalIcon)
        {
            if (pkRoot == null || tree == null || pk == null || pk.Length == 0) return null;
            var c = pkRoot.gameObject.AddComponent<RecoveredPkSliders>(); c.team = true; c.selfBoss = playType == 2; c.legacy = RecoveredLegacyPresentation.Attach(c.gameObject, fe, pkRoot); /* antes de Build: theme 6 no precarga el GeneralKillEffect */ c.chasing = RecoveredIntenseChasing.Create(fe); // TeamPkPresenter.StartPk/ExecutePk: IntenseChasingEffectController si IsSeason22
            try { c.Build(fe, pkRoot, tree, pack, anim, pk, selfName, rivalName, null, notes); c.TeamStyle(selfColor, rivalColor, playType, selfIcon, rivalIcon); } catch (Exception e) { Debug.LogWarning("[BBPC.PkSliders] " + e); Destroy(c); return null; }
            return c;
        }
        private RecoveredLegacyPresentation legacy; // solo en theme 6 (1v1 y 3v3); null en el resto
        public void SetLegacySeats(IList<RecoveredLegacyPresentation.Seat> seats) { if (legacy != null) legacy.SetTeam(seats); }
        private bool team, teamRight; private RecoveredPkTossing tossing; // caja/moneda del PK (PkDisplayConfig del pk_bar)
        private void TeamStyle(Color selfColor, Color rivalColor, int playType, Texture selfIcon, Texture rivalIcon)
        {
            if (rivalText != null) rivalText.color = rivalColor; if (selfText != null) selfText.color = selfColor; // Init: Graphic.set_color(rColor/sColor) de cada Text de nombre
            // PkSliders.Init (0x2814A40, desensamblado ARM64): playType 2 -> Concurrent.localScale = (-1,1,1) (fmov #-1,#1,#1); playType 1 -> Vector3.one; otro: sin cambio
            teamRight = playType == 1; if (playType == 2) concurrentObj.transform.localScale = new Vector3(-1f, 1f, 1f); else if (playType == 1) concurrentObj.transform.localScale = Vector3.one;
            Action<List<RawImage>, Texture> set = (l, t) => { if (t == null) return; foreach (var ri in l) { ri.texture = t; ri.enabled = true; } }; set(bfImages, selfIcon); set(bossImages, rivalIcon); // SetHeadIcon(IconInfo rival, IconInfo self)
            if (Debug.isDebugBuild) Debug.Log("[BBPC.PkSliders] team playType=" + playType + " nombres=" + (selfText != null ? selfText.text : "?") + "/" + (rivalText != null ? rivalText.text : "?"));
        }
        // PkData por jugador/fase: puntos (ts, GetScore) de aliados (ally=true) y rivales; sustituyen a SyncPkScore/RefreshRivalPkScore (red) mientras no hay UDP/WS en vivo.
        // TeamVSPlayRoom: actores de rol del equipo propio (ally) o rival con su lado izquierdo; lo da TvRoles
        public System.Func<bool, IList<KeyValuePair<GameObject, bool>>> TeamActors; public System.Action<int> TeamRacePk; public System.Action TeamRaceLock; // TeamRacePresenter.LeadingEffect(result) / LockedPkRace
        // golpe = (tiempo, puntos, ts de la NOTA): la fase la decide la nota (cell+0x5F, PreparePkAction 0x2B1E0FC.. / b__93_0), no el instante del golpe.
        public void SetTeamHits(IList<int[]> ally, IList<int[]> enemy)
        {
            foreach (var p in phases)
            {
                p.allyHits.Clear(); p.rivalHits.Clear();
                if (ally != null) foreach (var h in ally) if (h[2] >= p.start && h[2] <= p.end) p.allyHits.Add(h);
                if (enemy != null) foreach (var h in enemy) if (h[2] >= p.start && h[2] <= p.end) p.rivalHits.Add(h);
                p.allyHits.Sort((x, y) => x[0].CompareTo(y[0])); p.rivalHits.Sort((x, y) => x[0].CompareTo(y[0]));
            }
        }
        private static int Total(Phase p) { return p.selfScore + p.allyScore; }

        public void SetRace(RecoveredVsRace r, bool selfIsBoss) { race = r; selfBoss = selfIsBoss; }

        private T Find<T>(string path) where T : Component { var t = root.Find(path); return t != null ? t.GetComponent<T>() : null; }

        private void OnDestroy() { if (chasing != null) Destroy(chasing.gameObject); ReleaseSprites(); }
        // Cache estatica de sprites de pk_bar (acotada a las barras de la partida): se libera al terminar la partida; la proxima los recarga del PNG.
        private static void ReleaseSprites() { foreach (var sp in sprites.Values) if (sp != null) { var tx = sp.texture; Destroy(sp); if (tx != null) Destroy(tx); } sprites.Clear(); }

        private void Build(RecoveredFrontend frontend, Transform pkRoot, RecoveredUiTree uiTree, RecoveredUiData pack, UcData anim, RecoveredVs1210Pk[] pk, string selfName, string rivalName, IList<WbAct> rivalActions, IList<RecoveredStageNote> notes)
        {
            fe = frontend; root = pkRoot; tossing = RecoveredPkTossing.Attach(gameObject, frontend);
            progress = Find<Image>("PlayTimeImage"); titleBg = progress; titleBgRect = progress != null ? (RectTransform)progress.transform : null;
            titleFg = Find<Image>("PlayTimeImage/PlayTimeImage2"); titleFgRect = titleFg != null ? (RectTransform)titleFg.transform : null;
            concurrentObj = root.Find("Concurrent").gameObject; sequentialObj = root.Find("Sequential").gameObject;
            var s15 = root.Find("Concurrent/S15Slider"); // s15Images / conS15Trans (prefab PkSliderUIPresenter, orden serializado): ver typetree level11
            conSlider = Find<Slider>("Concurrent/ConcurrentSlider"); conFg = Find<Image>("Concurrent/S15Slider/FgImage");
            var bgs = new List<Transform>(); foreach (Transform t in s15) if (t.name == "BgImage") bgs.Add(t);
            var rivalBg = root.Find("Sequential/Rival/RivalBgImage"); var selfBg = root.Find("Sequential/Self/SelfBgImage");
            rivalFg = Find<Image>("Sequential/Rival/RivalBgImage/RivalFgImage"); selfFg = Find<Image>("Sequential/Self/SelfBgImage/SelfFgImage");
            rivalSlider = Find<Slider>("Sequential/Rival/RivalBgImage/RivalIconSlider"); selfSlider = Find<Slider>("Sequential/Self/SelfBgImage/SelfIconSlider");
            Func<Transform, Image> im = t => t != null ? t.GetComponent<Image>() : null;
            s15Images.Add(im(bgs[0])); s15Images.Add(im(rivalBg)); s15Images.Add(im(selfBg)); s15Images.Add(conFg); s15Images.Add(rivalFg); s15Images.Add(selfFg); s15Images.Add(im(bgs[1]));
            conS15Trans.Add((RectTransform)s15); conS15Trans.Add((RectTransform)conSlider.transform); conS15Trans.Add((RectTransform)rivalBg); conS15Trans.Add((RectTransform)selfBg); conS15Trans.Add((RectTransform)bgs[1]);
            players[0] = root.Find("Concurrent/ConcurrentSlider/Handle Slide Area/Handle/BOSS"); players[1] = root.Find("Concurrent/ConcurrentSlider/Handle Slide Area/Handle/BF");
            rivalText = Find<Text>("Sequential/Rival/BattlerName/Text"); selfText = Find<Text>("Sequential/Self/BattlerName/Text");
            foreach (var ri in root.GetComponentsInChildren<RawImage>(true)) { if (ri.name == "BossHeadIcon") bossImages.Add(ri); else if (ri.name == "BFHeadIcon") bfImages.Add(ri); }
            // Animators (AC_VS_HeadIcon Play/Play_Reverse, AC_VS_Slider Play, AC_VS_Slider_ud Up/Down): el port los reproduce por nombre de estado (RecoveredUiClipPlayer)
                        if (anim != null && anim.animators != null)
                foreach (var a in anim.animators)
                {
                    GameObject go; if (!uiTree.Objects.TryGetValue(a.owner, out go) || go == null || !go.transform.IsChildOf(root)) continue;
                    var p = RecoveredUiClipPlayer.Attach(go, anim, a, pack);
                    if (go.transform == root.Find("Concurrent")) concurrentAnim = p;
                    else if (go.name == "BossHeadIcon" && go.transform.IsChildOf(root.Find("Concurrent"))) bossAnims.Insert(0, p);
                    else if (go.name == "BFHeadIcon" && go.transform.IsChildOf(root.Find("Concurrent"))) bfAnims.Insert(0, p);
                    else if (go == rivalBg.gameObject) bossAnims.Add(p);
                    else if (go == selfBg.gameObject) bfAnims.Add(p);
                }
            // PkSliders.Init: textos de nombre
            if (rivalText != null && !string.IsNullOrEmpty(rivalName)) rivalText.text = rivalName; if (selfText != null && !string.IsNullOrEmpty(selfName)) selfText.text = selfName;
            // PkPhase.AddPhaseModel por cada fase; PrepareAction (sCount, rCount) = notas de la fase (ambos jugadores juegan la misma carta; los holds puntuan tambien en cada checkpoint)
            foreach (var ph in pk)
            {
                if (ph == null || ph.phase == null) continue;
                var p = new Phase { type = ph.phase.type, start = ph.phase.start, end = ph.phase.end, barMd5 = ph.pk_bar != null ? ph.pk_bar.md5 : null, barUrl = ph.pk_bar != null ? ph.pk_bar.url : null, res = ph.resolutions != null && ph.resolutions.Length > 0 ? ph.resolutions[0] : null, raw = ph };
                if (legacy == null && p.res != null && p.res.action_type == 3 && p.res.win_animation != null && !string.IsNullOrEmpty(p.res.win_animation.md5)) { p.loading = true; var pp = p; fe.StartCoroutine(RecoveredEntryEffectPlayer.Prepare(new RemoteSongFile { url = pp.res.win_animation.url, md5 = pp.res.win_animation.md5 }, pk0 => { pp.pack = pk0; pp.loading = false; }, err => { pp.loading = false; Debug.LogWarning("[BBPC.PkSliders] win_animation " + pp.res.win_animation.md5 + ": " + err); })); } // GetMidConfig (S12MidEffectConfig) del win_animation de la resolucion: precarga como los efectos de entrada
                // VSPlayRoomPresenter.PreparePkAction 0x2D4AA48 y TeamVSPlayRoomPresenter.PreparePkAction (en 3v3, por las 3 copias de cada nota): celdas de Get[Team]PkNodeList (ts en [start,end]); Hit +1, Hold +NeedJudgeCount+1; CellType<2 (jugador) -> sCount, >=2 (CPU) -> rCount; PrepareSlider: max = cuenta*3
                if (notes != null) { int sC = 0, rC = 0; foreach (var n in notes) if (n.Action.ts >= p.start && n.Action.ts <= p.end) { int c = 1 + (n.CheckpointTimes != null ? n.CheckpointTimes.Length : 0); if (n.Human) sC += c; else rC += c; } int copies = team ? 3 : 1; /* 3v3: TeamVSBeatmapNoteSplitter.SplitNotes 0x2B71A64 deja una copia de cada nota por jugador del equipo y GetTeamPkNodeList 0x2D046A8 las cuenta todas */ p.selfMax = sC * 3 * copies; p.rivalMax = rC * 3 * copies; }
                if (rivalActions != null) foreach (var a in rivalActions) if (a.ts >= p.start && a.ts <= p.end && a.hit_result >= 3 && a.hit_result <= 5) p.rivalHits.Add(new[] { a.ts_hit_offset, (a.hit_result - 2) * (1 + Math.Max(a.hit_check_count, 0)) });
                if (!string.IsNullOrEmpty(p.barMd5) && !string.IsNullOrEmpty(p.barUrl) && !barTried.Contains(p.barMd5.ToLowerInvariant())) fe.StartCoroutine(EnsureBar(p.barUrl, p.barMd5));
                p.rivalHits.Sort((x, y) => x[0].CompareTo(y[0])); phases.Add(p);
            }
            if (Debug.isDebugBuild) Debug.Log("[BBPC.PkSliders] montado: " + phases.Count + " fases, iconos boss=" + bossImages.Count + " bf=" + bfImages.Count + " anims boss=" + bossAnims.Count + " bf=" + bfAnims.Count + " seesaw=" + (concurrentAnim != null));
        }

        // VSLifeBar.SetHeadIcon equivalente (PkSliders.SetHeadIcon(Texture, isBf) pone la misma textura en las dos RawImage de cada lado)
        public void SetHeadIcons(RecoveredCoverCache covers, RecoveredServerRole self, RecoveredServerRole rival)
        {
            Action<List<RawImage>, RecoveredServerRole> bind = (list, role) => { if (role == null || role.head_icon == null) return; foreach (var ri in list) { var b = ri.GetComponent<RecoveredCoverBinding>() ?? ri.gameObject.AddComponent<RecoveredCoverBinding>(); b.NativeScale = 0.9f; b.Bind(covers, role.head_icon, ri, null, true); ri.enabled = true; ri.gameObject.SetActive(true); } };
            bind(bfImages, self); bind(bossImages, rival); if (legacy != null) legacy.SetRoles(self, rival);
        }

        // PkPhase.Update/UpdatePkType con el tiempo de la cancion (AudioPlayer.PlayingTimestamp = Session.TimeMs en el port)
        public void Tick(float t)
        {
            if (selfAnimTimer > 0) selfAnimTimer -= Time.deltaTime; if (rivalAnimTimer > 0) rivalAnimTimer -= Time.deltaTime; // PkSliders.UpdateHitAni / InPk
            if (cur == 0) { idx = -1; for (int i = 0; i < phases.Count; i++) if (phases[i].start > t) { idx = i; break; } } // FindUsefulPhase: primera fase que aun no empezo
            if (idx < 0) return;
            var ph = phases[idx]; int s = ph.start, e = ph.end;
            if (t >= s - AdvancePrepareMs && t < s && cur != 1) { Prepare(ph); cur = 1; synced = false; }
            if (t >= s && t <= e && cur != 2) { Show(); cur = 2; }
            if (t > e && t <= e + FinishWaitMs && cur != 3) { cur = 3; if (tossing != null) tossing.Show(); if (chasing != null) chasing.FinishPk(); if (race != null) race.LockedPkRace(); if (TeamRaceLock != null) TeamRaceLock(); } // FinishPk (_FinishPk_d__17): S22 -> IntenseChasing.FinishPk + VSRacePresenter.LockedPkRace (sin settlement/coin en theme 2)
            if (cur == 3 && !synced && t >= e + SyncDelayMs) { synced = true; if (SendScore != null) SendScore(idx, ph.selfScore, live != null ? live[idx] : ph.rivalScore); } // _FinishPk_d__17: Delay(300) + SendPkScore 0x2817950
            if (t <= e + FinishWaitMs) { if (cur == 2) InPk(t, ph); return; }
            if (!executing) { executing = true; Settle(ph); Finish(ph); fe.StartCoroutine(ExecuteRoutine(ph)); }
            cur = 0;
        }

        // PlayRoomPkPresenter.ExecutePk (_ExecutePk_d__18 0x2918108): FinishSlider; resultado propio por puntos de la fase (rival<propio -> Win 2, propio<rival -> Fail 0, igual -> Draw 1);
        // VSLegacyController.ShowEffectByWorldFaction (solo Fail/Win; action_type 3 = DealS21MidEffect -> MidEffectController.GeneralKillEffectByMidConfig(config, selfWin = result==2)):
        // en el PERDEDOR (OffenseAndDefenseComponent.ShowUnderAttackEffectWithDuration) instancia el prefab del config y aplica el roleAnimatorController; espera animDurationMs. S22: despues
        // VSRacePresenter.RefreshPkRace(result) + IntenseChasing.ExecutePk (+ Delay 1000).
        private IEnumerator ExecuteRoutine(Phase ph)
        {
            int result = Total(ph) > ph.rivalScore ? 2 : Total(ph) < ph.rivalScore ? 0 : 1;
            if (Debug.isDebugBuild) Debug.Log("[BBPC.PkSliders] ExecutePk fase " + idx + " resultado=" + result + " (" + Total(ph) + " vs " + ph.rivalScore + ")");
            if (team && TeamRacePk != null) TeamRacePk(result); // ExecutePk: FinishPkRace + LeadingEffect (Forget) antes del efecto de victoria
            if (tossing != null && tossing.Active) yield return tossing.Dismiss(result, team ? teamRight : !selfBoss); // Stop*Settlement -> DismissTossing: el efecto va detras; sin caja no hay espera
            if (legacy != null) { legacy.Launch(ph.raw, result, selfBoss); yield return new WaitForSeconds(0.5f); executing = false; yield break; } // StopLegacySettlement 0x282E840: lanza sin esperar, 500 ms y termina (sin GeneralKillEffect, carrera ni persecucion)
            if (team && result != 1 && ph.res != null && ph.res.action_type == 3)
            {
                // TeamLegacyController._ShowEffectByWorldFaction_d__21 (solo Fail/Win, action_type 3) -> DealS21MidEffect -> TeamMidEffectController.GeneralKillEffectByMidConfig(config, selfWin = result==2):
                // perdedores = jugadores del equipo contrario al ganador (PlayerInfo.Ally); para cada uno el ganador con la misma Position (Find) y d__29: ShowUnderAttackEffectWithDuration(config) en el perdedor + Delay(animDurationMs); todos en WhenAll.
                float w = 0f; while (ph.loading && w < 15f) { w += Time.deltaTime; yield return null; }
                var actors = TeamActors != null ? TeamActors(result == 0) : null; // perdedor propio si result==0 (Fail)
                if (ph.pack == null) Debug.LogWarning("[BBPC.PkSliders] win_animation sin pack: sin efecto de victoria");
                else if (actors == null || actors.Count == 0) Debug.LogWarning("[BBPC.PkSliders] roles perdedores no disponibles");
                else
                {
                    int pend = 0; foreach (var kv in actors) { var go = kv.Key; if (go == null) continue; pend++; var parent = go.transform.parent != null ? go.transform.parent : go.transform;
                        var pl = RecoveredEntryEffectPlayer.Play(ph.pack, parent, kv.Value, () => pend--, go.layer); pl.transform.localPosition = Vector3.zero; pl.AttachRole(go); }
                    if (Debug.isDebugBuild) Debug.Log("[BBPC.PkSliders] kill effect 3v3 sobre " + pend + " roles " + (result == 0 ? "propios" : "rivales") + " dur=" + ph.pack.DurationSec + " s");
                    float lim = ph.pack.DurationSec + 5f; while (pend > 0 && lim > 0f) { lim -= Time.deltaTime; yield return null; }
                }
            }
            if (!team && result != 1 && ph.res != null && ph.res.action_type == 3)
            {
                float w = 0f; while (ph.loading && w < 15f) { w += Time.deltaTime; yield return null; }
                var roles = fe != null && fe.PlayRoom != null ? fe.PlayRoom.Roles : null;
                bool loserBoss = result == 2 ? !selfBoss : selfBoss; // perdedor = rival si gano el propio; el lado boss es el del play_type 2
                var go = roles != null ? (loserBoss ? roles.BossRoot : roles.BfRoot) : null;
                if (ph.pack == null) Debug.LogWarning("[BBPC.PkSliders] win_animation sin pack: sin efecto de victoria");
                else if (go == null) Debug.LogWarning("[BBPC.PkSliders] rol perdedor no disponible");
                else
                {
                    bool fin = false; var slot = roles.Slot(loserBoss); var parent = slot != null ? slot.effects : go.transform.parent != null ? go.transform.parent : go.transform; bool left = race != null ? race.OnLeft(loserBoss) : loserBoss;
                    var pl = RecoveredEntryEffectPlayer.Play(ph.pack, parent, left, () => fin = true, go.layer); pl.transform.localPosition = Vector3.zero; pl.AttachRole(go); // ShowUnderAttackEffectWithDuration 0x282FC6C: Instantiate(prefab, eTransform) y SetObjPosition solo mueve con BasedOnRolePosition (0): eTransform=UnderAttack local 0 bajo BF/Boss (origen del contenedor + desplazamiento de carrera), no la posicion del rol
                    if (Debug.isDebugBuild) Debug.Log("[BBPC.PkSliders] kill effect sobre " + (loserBoss ? "boss" : "bf") + " dur=" + ph.pack.DurationSec + " s");
                    float lim = ph.pack.DurationSec + 5f; while (!fin && lim > 0f) { lim -= Time.deltaTime; yield return null; }
                }
            }
            if (race != null) race.RefreshPkRace(result);
            if (chasing != null) chasing.ExecutePk();
            yield return new WaitForSeconds(1f);
            executing = false;
        }

        // PkSliders.PrepareSlider: tipo, tiempos, maximos (count*3) y RefreshSliderUI(config); el objeto queda inactivo hasta ShowSlider
        private void Prepare(Phase ph)
        {
            phaseType = ph.type; startMs = ph.start; endMs = ph.end;
            var cfg = LoadConfig(ph.barMd5); if (cfg != null) RefreshSliderUI(cfg); else Debug.LogWarning("[BBPC.PkSliders] pk_bar " + ph.barMd5 + " sin config (descarga/conversion pendiente o fallida): prefab por defecto");
            root.gameObject.SetActive(false); ResetSlider(); if (tossing != null) tossing.Prepare(string.IsNullOrEmpty(ph.barMd5) ? null : Path.Combine(BarDir(ph.barMd5), "display"), ph.barMd5); // InitSettlementConfig 0x282BD20
            if (Debug.isDebugBuild) Debug.Log("[BBPC.PkSliders] PrepareSlider fase " + idx + " tipo=" + ph.type + " [" + ph.start + "," + ph.end + "] max propio=" + ph.selfMax + " rival=" + ph.rivalMax);
        }
        // PkSliders.ShowSlider
        private void Show()
        {
            concurrentObj.SetActive(phaseType == 1); sequentialObj.SetActive(phaseType == 2); root.gameObject.SetActive(true);
            var ph = phases[idx]; Refresh(Total(ph), ph.rivalScore, ph);
            if (chasing != null) chasing.StartPk(); // PlayRoomPkPresenter.StartPk: ShowSlider -> (NPC no-op S28) -> IsSeason22 -> IntenseChasing.StartPk
            if (Debug.isDebugBuild) Debug.Log("[BBPC.PkSliders] ShowSlider fase " + idx);
        }
        // PkSliders.FinishSlider (llamado desde ExecutePk tras la ventana de 2 s)
        private void Finish(Phase ph) { root.gameObject.SetActive(false); ResetSlider(); lastRivalSeen = -1; if (Debug.isDebugBuild) Debug.Log("[BBPC.PkSliders] FinishSlider fase " + idx + " propio=" + Total(ph) + " rival=" + ph.rivalScore); }

        // Cierre de la fase: el lado CPU suma por nota marcada hasta ExecutePk, asi que entran todos sus golpes aunque el ultimo caiga en el mismo fotograma en que acaba InPk.
        private void Settle(Phase ph)
        {
            if (live != null) { int k = phases.IndexOf(ph); if (k >= 0) ph.rivalScore = live[k]; return; }
            if (ph.rivalHits.Count > 0) { ph.rivalScore = 0; foreach (var h in ph.rivalHits) ph.rivalScore += h[1]; }
            if (ph.allyHits.Count > 0) { ph.allyScore = 0; foreach (var h in ph.allyHits) ph.allyScore += h[1]; }
        }
        // Rival en vivo (sala / 1040): phase_score acumulado de sus hit actions (PlayRoomPkPresenter.RefreshRivalPkScore 0x281782C), en vez de los golpes de un registro.
        private int[] live;
        private const int SyncDelayMs = 300; private bool synced; public Action<int, int, int> SendScore; // (fase, propio, rival)
        // PlayRoomPkPresenter.SyncPkScore 0x2817CCC: el GLOBAL_MESSAGE del servidor sobrescribe los dos lados de la fase; si llega antes de fin+2000 ms decide ExecutePk.
        public void SyncScores(int phase, int? self, int? rival)
        {
            if (phase < 0 || phase >= phases.Count) return; var ph = phases[phase]; if (self.HasValue) ph.selfScore = self.Value; if (rival.HasValue) { ph.rivalScore = rival.Value; if (live != null) live[phase] = rival.Value; }
            if (phase == idx && (cur == 2 || cur == 3)) Refresh(Total(ph), ph.rivalScore, ph);
        }
        public void SetRivalScores(int[] byPhase) { if (byPhase != null && byPhase.Length == phases.Count) live = byPhase; }
        private void InPk(float t, Phase ph)
        {
            // PkSliders.UpdateProgress: fillAmount del PlayTimeImage = (t-start)/(end-start)
            if (progress != null && startMs > 0 && endMs > 0 && t >= startMs && endMs >= startMs) progress.fillAmount = Mathf.Clamp01((t - startMs) / (float)(endMs - startMs));
            int rs = 0, hits = 0, ally = 0, ah = 0; foreach (var h in ph.rivalHits) if (h[0] <= t) { rs += h[1]; hits++; } foreach (var h in ph.allyHits) if (h[0] <= t) { ally += h[1]; ah++; }
            if (live != null && idx < live.Length) hits = rs = live[idx];
            if (hits + ah != lastRivalSeen) { bool grew = lastRivalSeen >= 0 && hits + ah > lastRivalSeen; lastRivalSeen = hits + ah; ph.rivalScore = rs; ph.allyScore = ally; Refresh(Total(ph), rs, ph); if (grew) RefreshAnim(false, true); }
        }

        // PlayRoomPkPresenter.CalculatePkScore (InnerHitResult 3/4/5 -> 1/2/3) + RefreshSliderScore + RefreshSliderAnim
        // t = ts de la nota. El original suma mientras phaseIndex siga en la fase (tambien los 2 s de FinishPk: finales de hold que cruzan el limite) y solo refresca la barra en InPk (RefreshSliderScore 0x2817728: currentPkType == 2).
        public void SelfHit(float t, int quality)
        {
            if (idx < 0) return; var ph = phases[idx]; if (t < ph.start || t > ph.end) return;
            int pts = quality >= 3 && quality <= 5 ? quality - 2 : 0; if (pts == 0) return;
            ph.selfScore += pts; if (cur == 2) Refresh(Total(ph), ph.rivalScore, ph); RefreshAnim(true, false);
        }

        // PkSliders.RefreshScore
        private void Refresh(int self, int rival, Phase ph)
        {
            if (phaseType == 1)
            {
                int max = ph.rivalMax + ph.selfMax; conSlider.maxValue = max; conSlider.value = (rival - self) + (max >> 1);
                conFg.fillAmount = conSlider.value / conSlider.maxValue;
                // el que va por delante se agranda x1,3 (BOSS = players[0], BF = players[1])
                if (players[0] != null) players[0].localScale = Vector3.one * (self < rival ? 1.3f : 1f);
                if (players[1] != null) players[1].localScale = Vector3.one * (rival < self ? 1.3f : 1f);
            }
            else
            {
                float f = ph.selfMax > 0 ? (float)self / ph.selfMax : 0f; if (selfFg != null) selfFg.fillAmount = f; if (selfSlider != null) selfSlider.value = f;
                f = ph.rivalMax > 0 ? (float)rival / ph.rivalMax : 0f; if (rivalFg != null) rivalFg.fillAmount = f; if (rivalSlider != null) rivalSlider.value = f;
            }
        }

        private void ResetSlider()
        {
            if (selfFg != null) selfFg.fillAmount = 0; if (rivalFg != null) rivalFg.fillAmount = 0; if (selfSlider != null) selfSlider.value = 0; if (rivalSlider != null) rivalSlider.value = 0;
            conSlider.maxValue = 1; conSlider.value = 0.5f; conFg.fillAmount = 0.5f; if (progress != null) progress.fillAmount = 0;
        }

        // PkSliders.RefreshAnim: triggers Play (Play_Reverse en concurrente para el BF 0) + PlaySeesawAni (Up/Down alternos); throttle 0,1 s
        private void RefreshAnim(bool self, bool rival)
        {
            if (self && selfAnimTimer <= 0)
            {
                if (bfAnims.Count > 0 && bfAnims[0] != null && bfAnims[0].isActiveAndEnabled) bfAnims[0].PlayState(phaseType == 1 ? "Play_Reverse" : "Play");
                if (bfAnims.Count > 1 && bfAnims[1] != null && bfAnims[1].isActiveAndEnabled) bfAnims[1].PlayState("Play");
                Seesaw(); selfAnimTimer = 0.1f;
            }
            if (rival && rivalAnimTimer <= 0)
            {
                foreach (var a in bossAnims) if (a != null && a.isActiveAndEnabled) a.PlayState("Play");
                Seesaw(); rivalAnimTimer = 0.1f;
            }
        }
        private void Seesaw() { if (concurrentAnim != null && concurrentAnim.isActiveAndEnabled) concurrentAnim.PlayState(isDown ? "Down" : "Up"); isDown = !isDown; }

        // ---- PkSliderUIPresenter.RefreshSliderUI (0x28109F8) / RefreshTitle / RefreshSlider con el SliderUIInfoConfig convertido ----
        private static readonly Dictionary<string, PkBarConfig> cache = new Dictionary<string, PkBarConfig>();
        private static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
        private static string BarDir(string md5) { string shipped = Path.Combine(Application.streamingAssetsPath, "Recovered606/PkBars/" + md5.ToLowerInvariant()); if (File.Exists(Path.Combine(shipped, "result.json"))) return shipped; /* barras de S29 de la cache del movil, ya convertidas */ return Path.Combine(RecoveredStorage.Root, "BBPC.Content606/pk-bars/" + md5.ToLowerInvariant() + "-v2"); }
        private static readonly HashSet<string> barPending = new HashSet<string>();
        private static readonly HashSet<string> barTried = new HashSet<string>();
        // VSRoleAssets.<TryLoadCommonModeAssets>d__31 (_global l.1614): await LoadEffectConfigAsync (0x2813E40) de cada pk_bar DENTRO de la carga de la partida (la pantalla de carga espera). Fallo: log + prefab por defecto (sin reintento posterior).
        public static IEnumerator PreloadBars(RecoveredVs1210Pk[] phases)
        {
            if (phases == null) yield break;
            foreach (var ph in phases) { if (ph == null || ph.pk_bar == null || string.IsNullOrEmpty(ph.pk_bar.md5) || string.IsNullOrEmpty(ph.pk_bar.url)) continue; yield return EnsureBar(ph.pk_bar.url, ph.pk_bar.md5); }
            yield return RecoveredLegacyPresentation.Preload(phases); // theme 6: win_animation (LegacyResolutionConfig) en la misma carga
        }
        // PKSliderResourceManager.LoadEffectConfigAsync (0x2813E40): RemoteBundleRequest(model url/md5) + GetItem<SliderUIInfoConfig>("slider_config") + Cache(MemoryCacher<string,...>, clave = URL).
        // Fallo: ExceptionHelper.Handle (solo log) y el prefab queda con su config por defecto. Aqui: descarga GET -> transport/<md5> (md5 verificado) -> EntryEffectWorker.exe (job mode=pkbar) -> pk-bars/<md5>-v2/config.json + PNG (+ display/ si trae PkConfig).
        private static IEnumerator EnsureBar(string url, string md5)
        {
            md5 = md5.ToLowerInvariant(); barTried.Add(md5); string dir = BarDir(md5);
            if (File.Exists(Path.Combine(dir, "result.json")) || !barPending.Add(md5)) { yield break; }
            string converter = Path.Combine(Application.streamingAssetsPath, "Recovered606/StageConverter"), exe = Path.Combine(converter, "EntryEffectWorker.exe");
            string transport = Path.Combine(RecoveredStorage.Root, "BBPC.Content606/transport"), bundle = Path.Combine(transport, md5);
            bool valid = File.Exists(bundle) && RecoveredContentBytes.Hash(File.ReadAllBytes(bundle), true) == md5;
            if (!valid)
            {
                Debug.Log("[BBPC.PkSliders] pk_bar descarga " + url);
                using (var req = UnityEngine.Networking.UnityWebRequest.Get(url))
                {
                    req.timeout = 30; var op = req.SendWebRequest(); while (!op.isDone) yield return null;
                    if (req.result != UnityEngine.Networking.UnityWebRequest.Result.Success || req.responseCode != 200) { Debug.LogWarning("[BBPC.PkSliders] pk_bar " + md5 + " descarga fallida " + req.responseCode + " " + req.error); barPending.Remove(md5); barTried.Remove(md5); yield break; }
                    var bytes = req.downloadHandler.data;
                    if (RecoveredContentBytes.Hash(bytes, true) != md5) { Debug.LogWarning("[BBPC.PkSliders] pk_bar " + md5 + " md5 del bundle no coincide"); barPending.Remove(md5); barTried.Remove(md5); yield break; }
                    Directory.CreateDirectory(transport); string tmp = bundle + ".part"; File.WriteAllBytes(tmp, bytes); if (File.Exists(bundle)) File.Delete(bundle); File.Move(tmp, bundle);
                }
            }
            string err = null;
            var task = System.Threading.Tasks.Task.Run(() => { try { RunBarWorker(converter, exe, bundle, md5, dir); } catch (Exception e) { err = e.GetType().Name + ": " + e.Message; } });
            while (!task.IsCompleted) yield return null;
            barPending.Remove(md5);
            if (err != null) { Debug.LogWarning("[BBPC.PkSliders] pk_bar " + md5 + " conversion fallida: " + err); barTried.Remove(md5); yield break; }
            Debug.Log("[BBPC.PkSliders] pk_bar " + md5 + " convertido -> " + dir);
            // Original: PreparePk (0x281718C) solo consulta VSRoleAssets.<IReadOnlyDictionary<string,SliderUIInfoConfig>>.TryGetValue; la config se carga (await) en VSRoleAssets.TryLoadCommonModeAssets al montar. Sin refresco tardio si llega despues de PreparePk.
        }
        private static void RunBarWorker(string converter, string exe, string bundle, string md5, string dir)
        {
            if (!File.Exists(exe)) throw new FileNotFoundException("EntryEffectWorker.exe no incluido");
            Directory.CreateDirectory(dir); string job = Path.Combine(dir, "job.json");
            File.WriteAllText(job, "{\"bundle\":\"" + bundle.Replace("\\", "/") + "\",\"md5\":\"" + md5 + "\",\"mode\":\"pkbar\"}");
            var start = new System.Diagnostics.ProcessStartInfo(exe, "\"" + job + "\" \"" + dir + "\" \"" + Path.Combine(converter, "schema.bundle") + "\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = converter, RedirectStandardError = true, RedirectStandardOutput = true };
            using (var p = System.Diagnostics.Process.Start(start))
            {
                var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(120000)) { p.Kill(); throw new TimeoutException("EntryEffectWorker pkbar > 120 s"); }
                System.Threading.Tasks.Task.WaitAll(o, e);
                if (p.ExitCode != 0) { string r = Path.Combine(dir, "result.json"); throw new NotSupportedException(File.Exists(r) ? File.ReadAllText(r) : e.Result); }
            }
        }
        private static PkBarConfig LoadConfig(string md5)
        {
            if (string.IsNullOrEmpty(md5)) return null; PkBarConfig c; if (cache.TryGetValue(md5, out c)) return c;
            string p = Path.Combine(BarDir(md5), "config.json"); if (!File.Exists(p)) return null; // no cachear el fallo: la descarga puede terminar despues
            c = JsonUtility.FromJson<PkBarConfig>(File.ReadAllText(p)); cache[md5] = c; return c;
        }
        private static Sprite Spr(string md5, PkSpr s)
        {
            if (s == null || string.IsNullOrEmpty(s.file)) return null; string key = md5 + "/" + s.file; Sprite sp; if (sprites.TryGetValue(key, out sp)) return sp;
            string p = Path.Combine(BarDir(md5), s.file); if (!File.Exists(p)) return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false); tex.LoadImage(File.ReadAllBytes(p));
            var b = s.border != null && s.border.Length == 4 ? new Vector4(s.border[0], s.border[1], s.border[2], s.border[3]) : Vector4.zero;
            sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(s.pivot[0], s.pivot[1]), s.ppu, 0, SpriteMeshType.FullRect, b); sp.name = s.name; sprites[key] = sp; return sp;
        }
        private void RefreshSliderUI(PkBarConfig cfg)
        {
            string md5 = null; foreach (var kv in cache) if (kv.Value == cfg) md5 = kv.Key;
            var t = cfg.titleUIInfo; // RefreshTitle: ambos sprites no nulos -> sprite + sizeDelta; anchoredPosition del titleBgRect
            if (t != null) { var bg = Spr(md5, t.bgSprite); var fg = Spr(md5, t.fgSprite); if (bg != null && fg != null && titleBg != null && titleFg != null) { titleBg.sprite = bg; titleBgRect.sizeDelta = t.size; titleFg.sprite = fg; titleFgRect.sizeDelta = t.size; titleBgRect.anchoredPosition = t.pos; } }
            var i = cfg.sliderUIInfo; if (i == null) return; // RefreshSlider: los cuatro sprites no nulos
            Sprite b1 = Spr(md5, i.bgSliderSprite1), f1 = Spr(md5, i.fgSliderSprite1), b2 = Spr(md5, i.bgSliderSprite2), f2 = Spr(md5, i.fgSliderSprite2), bgs = Spr(md5, i.bgSprite);
            if (b1 == null || f1 == null || b2 == null || f2 == null) return;
            s15Images[0].sprite = b1; s15Images[1].sprite = b2; s15Images[2].sprite = b2; s15Images[3].sprite = f1; s15Images[4].sprite = f2; s15Images[5].sprite = f2; s15Images[6].sprite = bgs;
            for (int k = 0; k < 2; k++) { conS15Trans[k].sizeDelta = i.sliderSize1; conS15Trans[k].anchoredPosition = i.sliderPos1; }
            conS15Trans[2].sizeDelta = i.sliderSize2; conS15Trans[3].sizeDelta = i.sliderSize2;
            conS15Trans[4].sizeDelta = i.bgSize; conS15Trans[4].anchoredPosition = i.bgPos; if (i.isBgLastIndex != 0) conS15Trans[4].SetAsLastSibling(); else conS15Trans[4].SetAsFirstSibling();
        }
    }
}
