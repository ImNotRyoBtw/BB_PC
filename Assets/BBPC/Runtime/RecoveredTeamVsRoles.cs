using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using TvRoom = BBPC.UnityRuntime.RecoveredTeamVsMatch.TvRoom;
using TvPlayer = BBPC.UnityRuntime.RecoveredTeamVsMatch.TvPlayer;

namespace BBPC.UnityRuntime
{
    // Roles + NameRankInfoTeam de la partida 3v3 (TeamActingComponent, level22 Roles/BFs|Boss/*TeamActingComponent + MainCanvas/UI/Stage/BattlerInfo/Bosses|BFs/NameRankInfoTeam1..3).
    // Ghidra TeamActingComponent: Init(...) recorre CurrentPlayers (clave = 2*position + faccion; par = Boss, impar = BF) -> RefreshData(GetRanking(clave)): tabla 0x12A6054 (clave 0,1 -> First(4), 2,3 -> Second(5), 4,5 -> Third(3));
    // First -> playerInfos[0], Second -> [1], Third -> [2] (container N + NameRankInfoTeamN), UpdateSpriteGroupOrderWithOrder(container, ranking), SetName(nombre,isSelf,guild), RefreshTeamRank, SetPosition.
    // InitPosition (Ghidra 0x2AEC738; los vectores son readonly del ctor 0x2AEF648): IsSeason22 (S28 = theme 2) -> escala 0,58 y flightFirst (0,05;-0,45) / flightSecond (0,6;-1,35) / flightThird (0,95;0,3); no-S22 -> 0,55 y normal (0,05;-0,45)/(0,6;-1,05)/(0,95;0). Boss (asBoss) = x negada.
    // LADO: hay 2 TeamActingComponent (asBoss true = pares/Boss, false = BF); Boss va a la IZQUIERDA y BF a la DERECHA por defecto (status false, sin swap), sea cual sea el equipo propio. TeamRacePresenter.Init: isRight = CurrentSelfFaction==1;
    // el equipo propio solo cambia de lado por SwitchPosition (CheckLead: el que va por delante queda a la derecha), asi que la foto 05:46:51 (Sonic = BF a la izquierda) se explica por ir perdiendo.
    // Portados: efecto de entrada (PlayEntryEffects), NPC lv1-3, TeamRace/ShowLeading, kill effect del PK, RefreshScore/CheckPosition y RefreshTeamRank/SetOpposite. NO portado: ConnectUI, emoticonos por red, rol "god", DefaultTransformation, PerformSongAndExit/NPCS14 (solo Season20; no corre en S28).
    [DefaultExecutionOrder(100)] // LateUpdate tras el movimiento de camara de RecoveredPlayRoom
    public sealed class TvRoles : MonoBehaviour
    {
        private static readonly Vector2[] PosNormal = { new Vector2(0.05f, -0.45f), new Vector2(0.6f, -1.05f), new Vector2(0.95f, 0f) }, PosFlight = { new Vector2(0.05f, -0.45f), new Vector2(0.6f, -1.35f), new Vector2(0.95f, 0.3f) }; // First, Second, Third (container 1, 2, 3)
        private bool s22, selfRight; private Vector2[] Pos { get { return s22 ? PosFlight : PosNormal; } } private float RoleScale { get { return s22 ? 0.58f : 0.55f; } }
        private static readonly int[] Rank = { 4, 5, 3 }; // NameRankInfo.Ranking de First/Second/Third

        private sealed class Slot
        {
            public int idx, pos; public bool left, self, ally; public TvPlayer p; public Transform container, info; public GameObject actor; public bool prepared, nameplateFixed, tried, entryHide; public string md5; public RecoveredServerRole role; public Vector3 fix; public List<RecoveredEntryEffectPlayer.Pack> entry;
            public int rank; public bool moving; public Vector2 basePos; public float shift; public GameObject bubble; public Vector2 emojiPos; public bool emojiMirror; public float emojiScale = 0.9f; public readonly RecoveredRoleSing sing = new RecoveredRoleSing(); /* BgImage en level22; SetEmojiPos la pone a 1 */ // currentRank {Ranking, en movimiento}; basePos = localPosition del contenedor dentro del TeamActingComponent; shift = desplazamiento de carrera (alli lo lleva el padre)
            public void Apply() { if (container != null) container.localPosition = new Vector3(basePos.x * (left ? -1f : 1f) + shift, basePos.y, 0f); }
        }

        private sealed class Npc { public int faction; public bool left, ally; public string id, md5; public Transform container; public GameObject actor; public int level; public bool prepared; }
        private RecoveredTeamVsMatch.TvSwitch[] models; private RecoveredVsTour tour; private bool tourReady;
        private List<Npc> npcs = new List<Npc>(); private int[] upgrade = new int[0]; private int allyLv, enemyLv; public Func<bool, float, int> ComboProvider;
        private RecoveredFrontend fe; private List<Slot> slots = new List<Slot>(); private Transform root; private Camera stageCam; private int stageLayer; private bool alive = true, hudReady;

        public static TvRoles Begin(RecoveredFrontend frontend, TvRoom room, int selfIdx)
        {
            var go = new GameObject("BBPC_TeamVsRoles"); var w = go.AddComponent<TvRoles>(); w.fe = frontend; w.raceOn = w.s22 = RecoveredIntenseChasing.IsSeason22(frontend);
            int selfFaction = selfIdx >= 0 && room.players[selfIdx].team_vs != null ? room.players[selfIdx].team_vs.faction : 0; w.selfRight = selfFaction == 1; // TeamRacePresenter.Init: isRight
            for (int i = 0; i < room.players.Length; i++)
            {
                var p = room.players[i]; if (p == null || p.team_vs == null || p.player == null || p.player.user == null) continue;
                int pos = Mathf.Clamp(p.team_vs.position, 0, 2);
                var s = new Slot { idx = i, pos = pos, p = p, self = i == selfIdx, left = p.team_vs.faction == 0, ally = p.team_vs.faction == selfFaction, emojiMirror = p.team_vs.faction == 0 }; EmojiRank(s, pos); w.slots.Add(s);
                var roles = RecoveredVsLoading.RolesOf(new RecoveredBattlePlayer { user = p.player.user, rank_info = p.player.rank_info }); s.role = roles.Count > 0 ? roles[0] : null; // LoadFirstPrefabs
                w.StartCoroutine(w.Prepare(s));
            }
            // IN 1040 npcs[] (orden = faccion 0 Metal Sonic, faccion 1 Sonic); upgrade_combos de npc_behavior.
            if (room.npc_behavior != null && room.npc_behavior.upgrade_combos != null) w.upgrade = room.npc_behavior.upgrade_combos;
            for (int i = 0; room.npcs != null && i < room.npcs.Length; i++)
            {
                var n = room.npcs[i]; if (n == null || n.animation == null || string.IsNullOrEmpty(n.animation.md5)) continue;
                var q = new Npc { faction = i, id = n.npc_id, ally = i == selfFaction, left = i == 0 }; w.npcs.Add(q); w.StartCoroutine(w.PrepareNpc(q, n.animation));
            }
            w.StartCoroutine(w.PrepareEntry()); w.models = room.switches; w.StartCoroutine(w.PrepareTour()); // IN 1040 switches[]: TeamTourPresenter, misma base que el 1v1
            return w;
        }

        private IEnumerator PrepareTour() { yield return RecoveredVsTour.Preload(fe, models, () => this == null || !alive); tourReady = alive; }

        private IEnumerator PrepareNpc(Npc q, RemoteSongFile f)
        {
            string err = null;
            yield return RecoveredDynamicRoles.PrepareRole(q.id, f.url, f.md5, null, e => err = e, () => this == null || !alive, "NPC");
            if (!alive) yield break;
            if (err != null) Debug.LogWarning("[BBPC.TeamVsRoles] NPC " + q.id + " no cargado: " + err); else q.md5 = f.md5.ToLowerInvariant();
            q.prepared = true;
            while (alive && !hudReady) yield return null;
            if (alive) SetNpcLevel(q, 1);
        }

        // TeamNpcPresenter.InitNpc/DealLevelUp: prefab lv{N}; NPC en (0;-0,07), "move" escala 0,9 con anchors {-1,4;0,3} (izq., sin flip) y {1,4;0,3} (der., flip) segun typetree level22 / _Init_d__9.
        private void SetNpcLevel(Npc q, int level)
        {
            if (q.container == null || string.IsNullOrEmpty(q.md5)) return;
            if (q.actor != null) { Destroy(q.actor); q.actor = null; }
            q.level = level; var actor = RecoveredDynamicRoles.InstantiateRole(q.md5, "lv" + level, q.container);
            if (actor == null) { Debug.LogWarning("[BBPC.TeamVsRoles] NPC " + q.id + " sin prefab lv" + level); return; }
            SetLayer(actor, q.container.gameObject.layer); var rp = RecoveredRolePlayer.Attach(actor); RecoveredIdleReplay.Attach(actor, rp); q.actor = actor;
            Debug.Log("[BBPC.TeamVsRoles] NPC " + q.id + (q.left ? " izq" : " der") + " lv" + level);
        }

        // TeamMidEffectController.PlayerInfo (Ally/Container): actores de rol del equipo propio (ally) o rival, con su lado izquierdo (los del equipo propio van a la izquierda)
        // RoleDecorContainer del jugador (emoticonos): placa NameRankInfo del slot con ese auid.
        public Transform InfoOf(string auid) { foreach (var s in slots) if (s.p != null && s.p.player != null && s.p.player.user != null && s.p.player.user.auid == auid) return s.info != null ? s.info : s.container; return null; }
        // ShowEmoticonComponent de cada RoleDecorContainer: canvas de pantalla con la burbuja en TeamActingComponent.firstPos/secondPos/thirdPos (.ctor: normal y flight iguales; x negada en el bando Boss).
        // SetPosition (0x2AED854) la recoloca al ocupar un puesto; al empezar a moverse (CheckPosition) y en el cruce (PrepareSwitch 0x2AEEBE0) se apaga, y el cruce la deja en SetEmojiPos: (-140;40) espejada o (140;40).
        private static readonly Vector2[] EmojiRankPos = { new Vector2(80f, -75f), new Vector2(120f, -260f), new Vector2(210f, 40f) };
        public GameObject BubbleOf(string auid, Transform canvas)
        {
            var s = slots.Find(x => x.p != null && x.p.player != null && x.p.player.user != null && x.p.player.user.auid == auid); if (s == null || s.container == null) return null;
            if (s.bubble == null && (s.bubble = RecoveredVsEmoji.MakeBubble(fe, canvas, canvas)) != null) PlaceEmoji(s); return s.bubble;
        }
        private static void PlaceEmoji(Slot s) { if (s.bubble != null) RecoveredVsEmoji.PlaceBubble(s.bubble, s.emojiPos, s.emojiMirror, s.emojiScale); }
        private static void EmojiRank(Slot s, int k) { var p = EmojiRankPos[Mathf.Clamp(k, 0, 2)]; s.emojiPos = new Vector2(s.left ? -p.x : p.x, p.y); PlaceEmoji(s); }
        private static void EmojiOff(Slot s) { if (s.bubble != null) s.bubble.SetActive(false); } // SetEmojiEnable(false)
        public IList<KeyValuePair<GameObject, bool>> Actors(bool ally)
        {
            var l = new List<KeyValuePair<GameObject, bool>>(); foreach (var s in slots) if (s.actor != null && s.ally == ally) l.Add(new KeyValuePair<GameObject, bool>(s.actor, s.left != raceSwapped)); return l;
        }

        // TeamMidEffectController.AddContainerData (Legacy II, S29): contenedor, placa, Ally y Position de cada jugador. role = primer rol (GetEffectConfig, indice 0).
        // Nadie sale de la lista al desconectarse: TeamActingComponent.SetNetWorkIcon solo cambia el icono de red.
        public IList<RecoveredLegacyPresentation.Seat> LegacySeats()
        {
            var l = new List<RecoveredLegacyPresentation.Seat>();
            foreach (var s in slots)
            {
                if (s.container == null) continue; var sl = s;
                l.Add(new RecoveredLegacyPresentation.Seat { label = (s.left ? "boss" : "bf") + (s.pos + 1) + (s.self ? " (propio)" : s.ally ? " (aliado)" : " (rival)"), position = s.pos, ally = s.ally, role = s.role, actor = () => sl.actor, effects = s.container, timer = () => F(sl.info, "GuildPart/Layout/SkillTimer") });
            }
            return l;
        }

        // TeamRacePresenter (PlayRoom.S16Effect, solo isRacing = IsSeason22): SetScore(boss, bf) -> CheckLead (0x2807F50): sin lock/showingLeadEffect; el equipo que va por delante queda a la DERECHA
        // (propio por delante -> status = !isRight; rival -> isRight; empate nada). SwitchPosition (_SwitchPosition_d__22): si currentStatue==status o isChanging nada;
        // PrepareSwitch (oculta los NameRankInfo) + Sequence 0,5 s: bf/bossActingComponent y NPC DOLocalMoveX (status ? BF -2,9 / Boss +2,9 : 0); al acabar currentStatue = status y se muestran los nombres.
        // LeadingEffect(type) (fin de fase PK): 0 (Fail) -> status isRight, 2 (Win) -> !isRight; FinishPk -> LockedPkRace (lockPkRace = true) y ExecutePk -> FinishPkRace (lo libera). ShowLeading portado (solo el movimiento; SetSpeedUpActive = vehiculo del skin, no existe en el port).
        // SetDecorMirrorWithEffect de los RoleDecorContainer (el port no tiene decor de skin en la sala).
        private const float RaceShift = 2.9f, RaceSec = 0.5f; private bool raceSwapped, raceBusy, raceLocked, raceOn; private int raceP = 0, raceR = 0;
        public void RaceScore(int own, int rival)
        {
            if (!raceOn || own == raceP && rival == raceR) return; raceP = own; raceR = rival;
            if (raceLocked || raceShowing) return; if (rival < own) RaceSwitch(!selfRight); else if (own < rival) RaceSwitch(selfRight); // CheckLead: status = propio por delante ? !isRight : isRight
        }
        public void RaceLock() { raceLocked = true; }
        // ExecutePk (0x27D...): FinishPkRace (lockPkRace=0) y luego LeadingEffect(type) sin esperar: 0 (Fail) -> DealLeadingEffect(isRight), 2 (Win) -> DealLeadingEffect(!isRight); ignora si showingLeadEffect.
        public void RacePk(int result)
        {
            if (!raceOn) return; raceLocked = false; if (raceShowing || result != 0 && result != 2) return;
            StartCoroutine(RaceDeal(result == 2 ? !selfRight : selfRight));
        }
        private bool raceShowing;
        private IEnumerator RaceDeal(bool status)
        {
            raceShowing = true; // showingLeadEffect
            if (raceSwapped != status && !raceBusy) yield return StartCoroutine(RaceRoutine(status)); while (raceBusy && alive) yield return null; // SwitchPosition
            if (!alive) yield break;
            // ShowLeading: el lider (status ? Boss : BF) hace SetSpeedUpActive(true) (vehiculo del skin; el port no tiene decor en la sala -> no aplica) y DOLocalMoveX(+0,5, 0,3 s); 3,5 s despues vuelve.
            var mv = new List<Slot>(); foreach (var s in slots) if (s.container != null && (s.p.team_vs.faction == 0) == status) mv.Add(s);
            Debug.Log("[BBPC.TeamVsRace] ShowLeading status=" + status + " lider=" + (status ? "Boss" : "BF") + " roles=" + mv.Count);
            yield return StartCoroutine(MoveLead(mv, 0.5f, 0.3f)); yield return new WaitForSeconds(3.5f); if (!alive) yield break; yield return StartCoroutine(MoveLead(mv, -0.5f, 0.3f));
            raceShowing = false;
        }
        private IEnumerator MoveLead(List<Slot> mv, float dx, float sec)
        {
            float done = 0f;
            for (float t = 0f; t < sec && alive; t += Time.deltaTime)
            {
                float k = Mathf.Clamp01((t + Time.deltaTime) / sec), e = 1f - (1f - k) * (1f - k), step = dx * e - done; done += step; // OutQuad
                foreach (var s in mv) { if (s.container != null) ShiftX(s, step); }
                yield return null;
            }
            float rest = dx - done; foreach (var s in mv) { if (s.container != null) ShiftX(s, rest); }
        }
        private static void ShiftX(Slot s, float dx) { var was = s.container.position; s.shift += dx; s.Apply(); if (s.nameplateFixed) s.fix += s.container.position - was; } // solo el paso del adelanto: si ademas cambia de puesto, FixPlate recalcula al llegar
        // TeamActingComponent.SetDecorMirrorWithEffect -> IAnimator.SwitchSpriteRender (tras Delay(250 ms), a mitad del cruce): se voltea el pivote del rol, no su contenedor (la secuencia solo invierte OffenseAndDefenseComponent), asi que el x propio del rol no se refleja (foto 05:46:51).
        private static void Mirror(GameObject actor) { var p = RecoveredRolePresentation.Pivot(actor); var v = p.localScale; v.x = -v.x; p.localScale = v; }
        public void RaceDisable() { raceOn = false; }
        private void RaceSwitch(bool status) { if (raceSwapped == status || raceBusy || !hudReady) return; StartCoroutine(RaceRoutine(status)); }
        private IEnumerator RaceRoutine(bool status)
        {
            raceBusy = true; var items = new List<KeyValuePair<Transform, float>>(); var own = new List<Slot>(); // los primeros own.Count de items son jugadores: se mueve su shift, no su sitio (CheckPosition puede estar moviendolo)
            foreach (var s in slots) if (s.container != null) { items.Add(new KeyValuePair<Transform, float>(s.container, s.left ? 1f : -1f)); own.Add(s); if (s.info != null && s.nameplateFixed) s.info.gameObject.SetActive(false); EmojiOff(s); s.emojiMirror = s.left != status; s.emojiPos = new Vector2(s.emojiMirror ? -140f : 140f, 40f); s.emojiScale = 1f; PlaceEmoji(s); } // PrepareSwitch: oculta el texto
            foreach (var q in npcs) if (q.container != null) items.Add(new KeyValuePair<Transform, float>(q.container, q.left ? 1f : -1f));
            var from = new List<Vector3>(); var fromS = new List<float>(); for (int i = 0; i < items.Count; i++) { from.Add(i < own.Count ? new Vector3(own[i].shift, 0f, 0f) : items[i].Key.localPosition); fromS.Add(items[i].Key.localScale.x); }
            Debug.Log("[BBPC.TeamVsRace] SwitchPosition status=" + status + " p=" + raceP + " r=" + raceR);
            float dx = status ? RaceShift : -RaceShift; bool flipped = false;
            Action flip = () => { flipped = true; raceSwapped = status; foreach (var s in own) if (s.actor != null) Mirror(s.actor); for (int i = own.Count; i < items.Count; i++) if (items[i].Key != null) { var sc = items[i].Key.localScale; sc.x = -fromS[i]; items[i].Key.localScale = sc; } }; // Delay(250 ms): SetDecorMirrorWithEffect y NPCComponent.SetFacing, de golpe
            for (float t = 0f; t < RaceSec; t += Time.deltaTime)
            {
                if (!alive) yield break; if (!flipped && t >= 0.25f) flip(); float k = Mathf.Clamp01(t / RaceSec), e = 1f - (1f - k) * (1f - k); // OutQuad (ease por defecto de DOTween)
                for (int i = 0; i < items.Count; i++) { var tr = items[i].Key; if (tr == null) continue; var p = from[i]; p.x += items[i].Value * dx * e; if (i < own.Count) { own[i].shift = p.x; own[i].Apply(); continue; } tr.localPosition = p; }
                yield return null;
            }
            for (int i = 0; i < items.Count; i++) { var tr = items[i].Key; if (tr == null) continue; var p = from[i]; p.x += items[i].Value * dx; if (i < own.Count) { own[i].shift = p.x; own[i].Apply(); continue; } tr.localPosition = p; }
            if (!flipped) flip();
            raceBusy = false; foreach (var s in own) if (s.container != null && s.nameplateFixed && !s.moving) Refix(s); // ResetPosition: el texto vuelve sobre su rol
        }

        // TeamVSPlayRoomPresenter.LateUpdate -> UpdateScoreComponents (6.1 0x2B56DE8), cada frame: GetPlayerUIScores (los seis, de mayor a menor) -> RefreshScore de cada TeamActingComponent (0x2B3D9D8): puesto 0,1,2 de los suyos en ese orden; un marcador negativo corta la lista.
        // CheckPosition (0x2B3DD90): puesto 0 -> First, 1 -> Second, 2 -> Third; si no esta ya ahi ni moviendose, DoLocalMove (0x2B3E508): placa apagada, DOLocalMove 0,5 s al sitio del puesto y, al llegar (0x2B3FC3C), ResetPosition(encima salvo Second),
        // RefreshTeamRank, placa encendida, orden de dibujo = Ranking y otra vez CheckPosition. Efecto de Legacy en curso y rol cuelgan del contenedor y el anillo de la placa: los arrastra.
        public void RefreshScore(IList<KeyValuePair<int, int>> sorted)
        {
            if (!hudReady) return;
            for (int side = 0; side < 2; side++)
            {
                int n = 0; foreach (var kv in sorted)
                {
                    if (kv.Value < 0) break; Slot s = null; foreach (var q in slots) if (q.idx == kv.Key && q.left == (side == 0)) { s = q; break; }
                    if (s == null) continue; int k = Mathf.Min(n++, 2); if (s.container != null && !s.moving && s.rank != Rank[k]) { s.moving = true; StartCoroutine(MoveToRank(s, k)); }
                }
            }
        }
        private IEnumerator MoveToRank(Slot s, int k)
        {
            if (Debug.isDebugBuild) Debug.Log("[BBPC.TeamVsRoles] puesto de " + s.idx + (s.left ? " izq " : " der ") + s.rank + " -> " + Rank[k]);
            if (s.info != null) s.info.gameObject.SetActive(false); EmojiOff(s); Vector2 from = s.basePos, to = Pos[k];
            for (float t = 0f; t < 0.5f; t += Time.deltaTime) { if (!alive || s.container == null) yield break; float e = 1f - t / 0.5f; s.basePos = Vector2.LerpUnclamped(from, to, 1f - e * e); s.Apply(); yield return null; } // OutQuad, ease por defecto de DOTween
            if (!alive || s.container == null) yield break; s.basePos = to; s.Apply(); s.rank = Rank[k]; SetOpposite(s); EmojiRank(s, k);
            var sg = s.container.GetComponent<SortingGroup>(); if (sg != null) sg.sortingOrder = WorldBossRoles.RoleOrderBase + s.rank; s.moving = false; if (s.nameplateFixed) Refix(s);
        }
        // ViewModelNeedRecord 0x2B250D8 -> TeamVSAnimationPresenter.VSRefreshWith 0x2B113A0: cada golpe, propio o grabado, lo canta el rol de su jugador; el que esta en espejo lleva izquierda/derecha cambiadas.
        public void Hit(int player, int ts, int key, bool miss, bool hold) { if (alive) foreach (var s in slots) if (s.idx == player) { s.sing.Hit(s.actor, s.left != raceSwapped, ts, key, miss, hold); return; } }
        public void Tap(int player, int key) { if (alive) foreach (var s in slots) if (s.idx == player) { s.sing.Tap(s.actor, s.left != raceSwapped, key); return; } } // cada pulsacion propia: PlayRoleAnim en ReceivedTouchesStatusChangedHandler
        private void ShowPlate(Slot s) { if (s.info != null) s.info.gameObject.SetActive(s.nameplateFixed && !s.moving && !raceBusy && !s.entryHide); }
        private void Refix(Slot s) { s.nameplateFixed = FixPlate(s); ShowPlate(s); } // sin sprite en este frame: LateUpdate lo reintenta
        // NameRankInfoTeam.RefreshTeamRank 0x2B3BF40 -> NameRankInfo.SetOpposite 0x2B30B94: en Second, escala y -1 en SelfPart, su texto, GuildPart, Horizontal y SkillTimer (la flecha y el gremio pasan al otro lado y los textos quedan derechos).
        private static void SetOpposite(Slot s)
        {
            foreach (var p in new[] { "SelfPart", "SelfPart/Text", "GuildPart", "GuildPart/Layout/Horizontal", "GuildPart/Layout/SkillTimer" }) { var t = F(s.info, p); if (t != null) t.localScale = new Vector3(1f, s.rank == 5 ? -1f : 1f, 1f); }
        }
        // NameRankInfo.ResetPosition 0x2B311AC + RoleDecorBasePart.GetVSInfoPosition 0x264EB1C: x del pivote del rol; borde superior del sprite + ortho/5*0,3, o borde inferior sin margen en Second (selfTop false).
        private bool FixPlate(Slot s)
        {
            if (s.actor == null) { if (!s.tried) return false; var c = s.container.position; s.fix = new Vector3(c.x, c.y + (s.rank == 5 ? 0f : stageCam.orthographicSize / 5f * 0.3f), c.z); return true; }
            var p = RecoveredRolePresentation.Pivot(s.actor); var sr = p.GetComponentInChildren<SpriteRenderer>(); if (sr == null || sr.sprite == null || sr.bounds.size.y <= 0.01f) return false;
            var b = sr.bounds; s.fix = new Vector3(p.position.x, s.rank == 5 ? b.min.y : b.max.y + stageCam.orthographicSize / 5f * 0.3f, p.position.z); return true;
        }

        private void Update()
        {
            if (!hudReady || fe.PlayRoom == null || fe.PlayRoom.Session == null) return;
            float t = fe.PlayRoom.Session.TimeMs;
            // BaseNpcPresenter.OnComboChanged -> RefreshAllCombo (suma de combos de todos los jugadores del lado) + RefreshLevelIfNeed: el nivel solo sube (allyNpcLevel/enemyNpcLevel) cuando la suma >= npcIntsUpgradeCombos[nivel]
            int ownCombo = fe.PlayRoom.Session.Score.CurrentCombo; int allySum = ownCombo + (ComboProvider != null ? ComboProvider(true, t) : 0), enemySum = ComboProvider != null ? ComboProvider(false, t) : 0;
            while (allyLv < upgrade.Length && allySum >= upgrade[allyLv]) allyLv++;
            while (enemyLv < upgrade.Length && enemySum >= upgrade[enemyLv]) enemyLv++;
            if (tourReady && tour == null) { tourReady = false; tour = RecoveredVsTour.Attach(fe, models); }
            foreach (var q in npcs) { int lv = (q.ally ? allyLv : enemyLv) + 1; if (q.actor != null && q.level != lv) SetNpcLevel(q, lv); }
        }

        private IEnumerator Prepare(Slot s)
        {
            var r = s.role;
            if (r != null && r.animation != null && !string.IsNullOrEmpty(r.animation.md5) && r.rid != "__DEFAULT_BF__")
            {
                string err = null;
                yield return RecoveredDynamicRoles.PrepareRole(r.rid, r.animation.url, r.animation.md5, null, e => err = e, () => this == null || !alive, "BF");
                if (!alive) yield break;
                if (err != null) { Debug.LogWarning("[BBPC.TeamVsRoles] rol " + r.rid + " no cargado: " + err); s.role = null; } else s.md5 = r.animation.md5;
            }
            s.prepared = true;
            while (alive && !hudReady) yield return null;
            if (alive) Place(s);
        }

        // Al montar el HUD (TeamVSPlayRoomPresenter.InitializeViewModel -> TeamActingComponent.Init): contenedores en sus puestos y NameRankInfoTeam de cada jugador.
        public void AttachHud(Transform mainCanvas)
        {
            stageCam = fe.PortraitCamera; stageLayer = fe.PlayRoom.gameObject.layer;
            foreach (var c in Resources.FindObjectsOfTypeAll<Camera>()) if (c.name == "Original PlayRoom camera" && c.orthographic && c.gameObject.scene.IsValid() && (c.cullingMask & (1 << 30)) != 0) { stageCam = c; stageLayer = 30; break; }
            bool own = stageCam != fe.PortraitCamera; float k = own ? 1f : stageCam.orthographicSize / 5f; // typetree level22: camara ortho 5 en (0,0,-10)
            root = new GameObject("BBPC_TeamVsActors").transform; if (own) root.SetParent(stageCam.transform.parent, false); root.localScale = Vector3.one * k; root.gameObject.layer = stageLayer;
            foreach (var s in slots)
            {
                var c = new GameObject("RoleDecorContainer" + (s.pos + 1) + (s.left ? "L" : "R")).transform; c.SetParent(root, false); c.gameObject.layer = stageLayer;
                float sx = s.left ? -1f : 1f; s.container = c; s.basePos = Pos[s.pos]; s.rank = Rank[s.pos]; s.Apply(); c.localScale = new Vector3(RoleScale * sx, RoleScale, RoleScale);
                var sg = c.gameObject.AddComponent<SortingGroup>(); sg.sortingOrder = WorldBossRoles.RoleOrderBase + Rank[s.pos]; // UpdateSpriteGroupOrderWithOrder(container, ranking)
                s.info = mainCanvas.Find("UI/Stage/BattlerInfo/" + (s.left ? "Bosses" : "BFs") + "/NameRankInfoTeam" + (s.pos + 1));
                if (s.info != null) BindInfo(s, mainCanvas);
            }
            foreach (var q in npcs)
            {
                var c = new GameObject("NpcContainer" + (q.left ? "L" : "R")).transform; c.SetParent(root, false); c.gameObject.layer = stageLayer;
                c.localPosition = new Vector3(q.left ? -1.4f : 1.4f, 0.3f - 0.07f, 0f); c.localScale = new Vector3(0.9f * (q.left ? 1f : -1f), 0.9f, 0.9f);
                var sg = c.gameObject.AddComponent<SortingGroup>(); sg.sortingOrder = WorldBossRoles.RoleOrderBase; q.container = c;
            }
            if (s22 && own) { stageCam.orthographicSize = 6.5f; if (fe.PlayRoom.Roles != null) fe.PlayRoom.Roles.SetCameraSize(6.5f); } // TeamRacePresenter.Init (0x2807A5C, IsSeason22): cameras serializado = [Main Camera, UICamera] (typetree level22) -> ortho 6,5 (UICamera no afecta: el HUD es Canvas)
            hudReady = true; Debug.Log("[BBPC.TeamVsRoles] camara=" + stageCam.name + " ortho=" + stageCam.orthographicSize + " contenedores=" + slots.Count + " (Boss izq, BF der; propio=" + (selfRight ? "BF der" : "Boss izq") + ")");
        }

        private static Transform F(Transform t, string path) { return t != null ? t.Find(path) : null; }

        // RefreshData: SetName(playerName, isSelf, guild) + NameRankInfoTeam.Init (icono de faccion en Number)
        private void BindInfo(Slot s, Transform mc)
        {
            var t = s.info; var u = s.p.player.user;
            var nt = F(t, "CompanionPart/NameText"); if (nt != null) nt.GetComponent<Text>().text = u.screen_name ?? "";
            var sp = F(t, "SelfPart"); if (sp != null) sp.gameObject.SetActive(s.self); var cp = F(t, "CompanionPart"); if (cp != null) cp.gameObject.SetActive(!s.self);
            string guild = u.guild != null ? u.guild.guild_name : null; var gh = F(t, "GuildPart/Layout/Horizontal"); var gt = F(t, "GuildPart/Layout/Horizontal/GuildText");
            if (gh != null) { bool g = !string.IsNullOrEmpty(guild); gh.gameObject.SetActive(g); if (g && gt != null) gt.GetComponent<Text>().text = guild; }
            var st = F(t, "GuildPart/Layout/SkillTimer"); if (st != null) st.gameObject.SetActive(false);
            var num = F(t, "Number"); var img = num != null ? num.GetComponent<Image>() : null;
            if (img != null) { var spr = TvHud.FactionIcon(RecoveredTeamVsSeason.Icon(s.p.team_vs.faction == 0 ? 0 : 1)); if (spr != null) { img.sprite = spr; img.enabled = true; } else img.enabled = false; }
            var nm = F(t, "Number/Num"); if (nm != null) nm.gameObject.SetActive(false);
            SetOpposite(s); t.gameObject.SetActive(false); // oculto hasta que el rol exista
        }

        private void Place(Slot s)
        {
            if (s.container == null || s.actor != null) return; GameObject actor = null;
            if (!string.IsNullOrEmpty(s.md5))
            {
                actor = RecoveredDynamicRoles.InstantiateRole(s.md5, "bf_play", s.container);
                if (actor == null) Debug.LogWarning("[BBPC.TeamVsRoles] rol " + s.role.rid + " sin prefab bf_play");
                else { SetLayer(actor, s.container.gameObject.layer); var rp = RecoveredRolePlayer.Attach(actor); RecoveredIdleReplay.Attach(actor, rp); }
            }
            if (actor == null && string.IsNullOrEmpty(s.md5))
            {
                var prefab = Resources.Load<GameObject>(RecoveredRoleAssets.PrefabResource(RecoveredSkinPreview.DefaultBfBundle, "BF_Default"));
                if (prefab != null) { actor = Instantiate(prefab, s.container, false); SetLayer(actor, s.container.gameObject.layer); actor.AddComponent<RecoveredVsHome.IdleKeeper>(); }
            }
            s.actor = actor; if (actor != null && raceSwapped) Mirror(actor); s.tried = true; Debug.Log("[BBPC.TeamVsRoles] rol " + s.idx + " pos=" + s.pos + (s.left ? " izq " : " der ") + (s.role != null ? s.role.rid : "def") + " " + (actor != null ? "ok" : "sin actor"));
        }

        // MainCanvas usa UICamera (level22), hija de Main Camera: la sigue al moverse, con ortho fijo 5 (6,5 en la temporada de carrera, TeamRacePresenter.cameras).
        private Vector3 ToUi(Vector3 world, Transform info)
        {
            var ui = fe.PortraitCamera; if (stageCam == ui) return new Vector3(world.x, world.y, info.position.z);
            var c = stageCam.transform.position; float size = s22 ? 6.5f : 5f;
            return ui.ViewportToWorldPoint(new Vector3(.5f + (world.x - c.x) / (2f * size * stageCam.aspect), .5f + (world.y - c.y) / (2f * size), ui.WorldToViewportPoint(info.position).z));
        }

        private static void SetLayer(GameObject go, int layer) { go.layer = layer; foreach (Transform t in go.transform) SetLayer(t.gameObject, layer); }

        // NameRankInfo.LateUpdate 0x2B082DC mantiene rootContainer.position = fixPosition, en mundo (sin dividir por el ortho, a diferencia del 1v1) (techo del primer SpriteRenderer + ortho/5*0,3).
        private void LateUpdate()
        {
            if (!hudReady) return;
            foreach (var s in slots)
            {
                if (s.info == null || s.container == null) continue;
                if (!s.nameplateFixed && !s.moving && !raceBusy) Refix(s);
                if (s.nameplateFixed) s.info.position = ToUi(s.fix, s.info);
            }
        }


        // TeamEntryEffectPresenter.Init + BaseEntryEffectPresenter.ShowAllPlayerEntryEffect (0x2C316EC / _ShowAllPlayerEntryEffect_d__12): rol y nombre ocultos hasta el efecto; Delay 1000,
        // DOOrthoSize(effectSize = normal * max cameraScale, 0,3 s), efectos de los NO god en paralelo, luego los god, DOOrthoSize(normal, 0,3 s). El rol toma el material del efecto (silueta) via AttachRole.
        public bool EntryActive { get; private set; }
        private IEnumerator PrepareEntry()
        {
            foreach (var s in slots)
            {
                if (s.p == null || s.p.player == null || s.p.player.user == null) continue;
                var l = new List<RecoveredEntryEffectPlayer.Pack>(); int rank = s.p.player.rank_info != null ? s.p.player.rank_info.rank : 0;
                yield return RecoveredEntryEffectVs.Resolve(s.p.player.user.entry_effects, "slot" + s.idx, l, rank);
                if (l.Count > 0) s.entry = l;
            }
        }
        // Lo que se retrasan la cuenta atras y la cancion con efectos de entrada (BaseMultiplayerRoleAssets.CalculateOffsetTs 0x2A492C0).
        public long EntryShift() { var all = new List<List<RecoveredEntryEffectPlayer.Pack>>(); foreach (var s in slots) all.Add(s.entry); return RecoveredRaidEntry.OffsetMs(all); }
        public IEnumerator PlayEntryEffects()
        {
            var plan = new List<Slot>(); var packs = new Dictionary<Slot, List<RecoveredEntryEffectPlayer.Pack>>(); foreach (var s in slots) if (s.entry != null && s.container != null) { plan.Add(s); packs[s] = s.entry; }
            if (plan.Count == 0) yield break; EntryActive = true;
            foreach (var s in plan) { s.entryHide = true; if (s.actor != null) s.actor.SetActive(false); if (s.info != null) s.info.gameObject.SetActive(false); }
            float normal = stageCam.orthographicSize, scale = 1f; { var all = new List<RecoveredEntryEffectPlayer.Pack>(); foreach (var s in plan) all.AddRange(packs[s]); scale = RecoveredEntryEffectVs.MaxCameraScale(all, new List<RecoveredEntryEffectPlayer.Pack>()); }
            Debug.Log("[BBPC.TeamVsRoles] entrada: " + plan.Count + " jugadores con efecto, normalSize=" + normal + " effectSize=" + normal * scale);
            yield return new WaitForSecondsRealtime(2f); // EntryEffectStartTs = 1042 + 1000 ms, y Delay(1000)
            StartCoroutine(Ortho(normal * scale, 0.3f));
            for (int pass = 0; pass < 2; pass++)
            {
                int pend = 0;
                foreach (var s in plan)
                {
                    long ms; bool god = RecoveredEntryEffectVs.Meta(packs[s], out ms); if (god != (pass == 1)) continue;
                    pend++; var sl = s; StartCoroutine(PlayOne(sl, packs[sl], () => pend--));
                }
                while (pend > 0) yield return null;
            }
            yield return Ortho(normal, 0.3f); EntryActive = false;
        }
        private IEnumerator Ortho(float to, float sec)
        {
            float from = stageCam.orthographicSize; for (float t = 0f; t < sec; t += Time.unscaledDeltaTime) { float k = t / sec; stageCam.orthographicSize = Mathf.LerpUnclamped(from, to, 1f - (1f - k) * (1f - k)); yield return null; }
            stageCam.orthographicSize = to;
        }
        private IEnumerator PlayOne(Slot s, List<RecoveredEntryEffectPlayer.Pack> l, Action done)
        {
            if (s.actor != null) s.actor.SetActive(true);
            foreach (var pack in l)
            {
                bool fin = false; var pl = RecoveredEntryEffectPlayer.Play(pack, s.container, false, () => fin = true, s.container.gameObject.layer); pl.transform.localPosition = Vector3.zero; if (s.actor != null) pl.AttachRole(s.actor);
                Debug.Log("[BBPC.TeamVsRoles] entrada slot " + s.idx + " reproduce"); while (!fin) yield return null;
            }
            s.entryHide = false; ShowPlate(s); done();
        }

        public void Dispose() { alive = false; if (tour != null) Destroy(tour.gameObject); if (root != null) Destroy(root.gameObject); Destroy(gameObject); }
    }
}
