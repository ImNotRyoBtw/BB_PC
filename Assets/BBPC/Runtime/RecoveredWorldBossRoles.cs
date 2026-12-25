using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // WorldBossContainerPresenter (level19 Roles/BFs/WorldBossContainerPresenter) + NameRankInfoWorldBoss0..8 (MainCanvas/UI/Stage/BattlerInfo).
    // Ghidra: Init -> RefreshData(ranking = clave de CurrentPlayers = indice del jugador en la lista del servidor, modelo) por jugador: LoadPlayerFirstAssetPrefab (SOLO el primer rol del jugador),
    // playersInfo[ranking] = (RoleDecorContainer, NameRankInfo), UpdateRoleFromPrefab, UpdateSpriteGroupOrderWithOrder(11 - ranking), NameRankInfo.SetName(nombre, isSelf, guild), Init(false),
    // NameRankInfoWorldBoss.RefreshRank(ranking), ResetPosition(container, top = true). RefreshScore(lista ordenada por puntuacion): RefreshRank(contador) de cada jugador valido.
    // Typetree level19: 9 RoleDecorContainer (Layer9: 0..2 y=-1,4; Layer6: 3..5 y=-0,7; Layer3: 6..8 y=0; x segun tabla; escala 0,45; padres en el origen, camara ortho 5 en (0,0,-10)).
    [DefaultExecutionOrder(100)] // LateUpdate tras el movimiento de camara de RecoveredPlayRoom
    public sealed class WorldBossRoles : MonoBehaviour
    {
        // El Canvas del escenario del port (order 99) tapa a los SpriteRenderer de orden bajo: el original usa 11-ranking entre los sprites del escenario; aqui se desplaza por encima del escenario (99) y por debajo del HUD (200).
        public const int RoleOrderBase = 100;
        private static readonly Vector2[] Pos = { new Vector2(-0.3f, -1.4f), new Vector2(0.5f, -1.4f), new Vector2(1.3f, -1.4f), new Vector2(-0.5f, -0.7f), new Vector2(0.3f, -0.7f), new Vector2(1.1f, -0.7f), new Vector2(-0.3f, 0f), new Vector2(0.5f, 0f), new Vector2(1.3f, 0f) };

        private sealed class Slot
        {
            public int idx; public WbPlayer p; public Transform container, info; public GameObject actor; public bool prepared, nameplateFixed, tried; public string md5; public RecoveredServerRole role; public Vector3 fix; public List<RecoveredServerRole> roles; public string[] md5s; public int roleIndex; public int rank = -1, pos = -1; public bool moving; public readonly RecoveredRoleSing sing = new RecoveredRoleSing();
            public Image number; public Text num; public Transform selfPart, companionPart, guildHolder; public List<RecoveredEntryEffectPlayer.Pack> entry; public bool entryHide;
        }

        private bool bossFight; private RecoveredFrontend fe; private WbPlayer self; private Slot[] slots; private Transform root, hudMc; private Sprite[] rankSprites; private bool alive = true, hudReady; private int gen, stageLayer; private Camera stageCam;

        // Arranca en la carga (WorldBossManager._LoadPlayerRoleAssets): prepara el rol de cada jugador mientras se carga la cancion.
        // BossFight (level15 PlayerNameRoleComponent): 3 contenedores; el jugador de indice i = PlayerInfoCell.Pos i (BossFightManager.GetPlayerPos) -> Ranking (tabla 0x12A608C: Left=First, Middle=Second, Right=Third) -> container1/2/3 y NameRankInfo1/2/3.
        // Typetree level15: container1 (-0,15,-0,3), container2 (0,4,-0,9), container3 (0,75,0,15), escala 0,65; GetAddOrder (tabla 0x12A5540): Third 0, First 2, Second 4.
        private static readonly Vector2[] BfPos = { new Vector2(-0.15f, -0.3f), new Vector2(0.4f, -0.9f), new Vector2(0.75f, 0.15f) };
        private static readonly int[] BfAdd = { 2, 4, 0 };

        public static WorldBossRoles Begin(RecoveredFrontend frontend, WbPlayer[] room, WbPlayer me, bool bossFight = false)
        {
            var go = new GameObject("BBPC_WorldBossRoles"); var w = go.AddComponent<WorldBossRoles>(); w.fe = frontend; w.self = me; w.bossFight = bossFight;
            w.slots = new Slot[Math.Min(bossFight ? 3 : 9, room.Length)];
            for (int i = 0; i < w.slots.Length; i++)
            {
                var s = new Slot { idx = i, p = room[i] }; w.slots[i] = s;
                if (s.p == null || s.p.player == null || s.p.player.user == null) continue;
                var roles = RecoveredVsLoading.RolesOf(new RecoveredBattlePlayer { user = s.p.player.user, rank_info = s.p.player.rank_info }); s.role = roles.Count > 0 ? roles[0] : null; // LoadPlayerFirstAssetPrefab
                s.roles = roles; // LoadAllPrefabs: los demas roles del jugador, para las notas SwitchBF
                w.StartCoroutine(w.Prepare(s));
            }
            w.StartCoroutine(w.PrepareEntry());
            return w;
        }

        // SetEntryEffectModelsForPlayer: BossFight, los efectos que lleva cada jugador; World Boss 0x2A5F07C, el mismo para todos (EntryEffectModel.WorldBossModel, prefab del APK).
        private bool entryReady, entryBroken;
        private IEnumerator PrepareEntry()
        {
            foreach (var s in slots)
            {
                if (s.p == null || s.p.player == null || s.p.player.user == null) continue; var l = new List<RecoveredEntryEffectPlayer.Pack>();
                if (!bossFight) { var wb = RecoveredEntryEffectPlayer.Shipped("worldboss"); if (wb != null) l.Add(wb); }
                else yield return RecoveredEntryEffectVs.Resolve(s.p.player.user.entry_effects, "slot" + s.idx, l, s.p.player.rank_info != null ? s.p.player.rank_info.rank : 0);
                if (!alive) yield break; if (l.Count > 0) s.entry = l;
            }
            entryReady = true;
        }
        // Lo que se retrasan la cuenta atras y la cancion (BossFightManager.CalculateTs 0x2979560; World Boss: PlayRoomTimeCoordinator, etapa de los efectos).
        public bool EntryReady { get { return entryReady; } }
        public long EntryShift() { if (!entryReady) { Debug.LogWarning("[BBPC.WBRoles] entrada: efectos sin preparar"); return 0; } var all = new List<List<RecoveredEntryEffectPlayer.Pack>>(); foreach (var s in slots) all.Add(s.entry); return RecoveredRaidEntry.OffsetMs(all); }
        // BeginPlayEntryEffect: rol y placa ocultos desde Init; el rol sale con su efecto y la placa al acabar.
        public IEnumerator PlayEntry(Canvas hud)
        {
            var plan = new List<Slot>(); var packs = new List<RecoveredEntryEffectPlayer.Pack>(); foreach (var s in slots) if (s.entry != null && s.container != null) { plan.Add(s); packs.AddRange(s.entry); } if (plan.Count == 0) yield break;
            foreach (var s in plan) { s.entryHide = true; if (s.actor != null) s.actor.SetActive(false); if (s.info != null) s.info.gameObject.SetActive(false); }
            yield return new WaitForSecondsRealtime(1f); if (!alive || entryBroken) yield break; if (hud != null) hud.enabled = false; // EntryEffectStartTs = llegada del 1042 + 1000 ms
            yield return new WaitForSecondsRealtime(1f); if (!alive || entryBroken) yield break;
            float normal = stageCam.orthographicSize, effect = normal * RecoveredEntryEffectVs.MaxCameraScale(packs, new List<RecoveredEntryEffectPlayer.Pack>()); entryNormal = normal;
            Debug.Log("[BBPC.WBRoles] entrada: " + plan.Count + " jugadores con efecto, normalSize=" + normal + " effectSize=" + effect); StartCoroutine(RecoveredRaidEntry.Ortho(stageCam, effect));
            var wait = RecoveredRaidEntry.ShuffledDelays(plan.Count);
            for (int pass = 0; pass < 2; pass++)
            {
                int pend = 0; for (int i = 0; i < plan.Count; i++) { long ms; if (bossFight && RecoveredEntryEffectVs.Meta(plan[i].entry, out ms) != (pass == 1) || !bossFight && pass == 1) continue; pend++; StartCoroutine(PlayOne(plan[i], bossFight ? 0f : wait[i], () => pend--)); }
                while (pend > 0 && alive && !entryBroken) yield return null;
            }
            if (!alive || entryBroken) yield break; StartCoroutine(RecoveredRaidEntry.Ortho(stageCam, normal)); entryNormal = 0f; yield return RecoveredRaidEntry.Fade(hud);
        }
        private float entryNormal; private readonly List<RecoveredEntryEffectPlayer> entryLive = new List<RecoveredEntryEffectPlayer>();
        private IEnumerator PlayOne(Slot s, float delay, Action done)
        {
            if (delay > 0f) yield return new WaitForSecondsRealtime(delay);
            if (alive && !entryBroken && s.actor != null) s.actor.SetActive(true);
            foreach (var pack in s.entry)
            {
                if (!alive || entryBroken || s.container == null) break;
                bool fin = false; var pl = RecoveredEntryEffectPlayer.Play(pack, s.container, false, () => fin = true, s.container.gameObject.layer); entryLive.Add(pl); pl.transform.localPosition = Vector3.zero; if (s.actor != null) pl.AttachRole(s.actor);
                while (!fin && !entryBroken && alive) yield return null;
            }
            ShowEntry(s); done();
        }
        private void ShowEntry(Slot s) { if (!s.entryHide) return; s.entryHide = false; if (s.actor != null) s.actor.SetActive(true); if (s.info != null && !s.moving && s.nameplateFixed) s.info.gameObject.SetActive(true); }
        // CheckGameSyncStart -> BreakEntryEffectAndSetNormalImmediately 0x26FC1A8: al arrancar la cancion se corta lo que quede.
        public void BreakEntry(Canvas hud)
        {
            entryBroken = true; bool live = entryNormal > 0f; foreach (var s in slots) ShowEntry(s); if (hud != null && !hud.enabled) StartCoroutine(RecoveredRaidEntry.Fade(hud));
            if (!live) return; foreach (var p in entryLive) if (p != null) p.Break(); StartCoroutine(RecoveredRaidEntry.Ortho(stageCam, entryNormal)); entryNormal = 0f;
        }

        private IEnumerator Prepare(Slot s)
        {
            var r = s.role;
            if (r != null && r.animation != null && !string.IsNullOrEmpty(r.animation.md5) && r.rid != "__DEFAULT_BF__")
            {
                string err = null;
                yield return RecoveredDynamicRoles.PrepareRole(r.rid, r.animation.url, r.animation.md5, null, e => err = e, () => this == null || !alive, "BF");
                if (!alive) yield break;
                if (err != null) { Debug.LogWarning("[BBPC.WBRoles] rol " + r.rid + " no cargado: " + err); r = null; s.role = null; } else s.md5 = r.animation.md5;
            }
            s.prepared = true;
            while (alive && !hudReady) yield return null;
            if (alive) Place(s);
            if (!alive || s.roles == null || s.roles.Count < 2 || !hasSwitch && !ReferenceEquals(s.p, self)) yield break; // sin notas SwitchBF en la carta los otros roles no salen nunca: no se preparan
            var md5s = new string[s.roles.Count]; md5s[0] = s.md5;
            for (int i = 1; i < md5s.Length; i++)
            {
                var x = s.roles[i]; if (x == null || x.animation == null || string.IsNullOrEmpty(x.animation.md5) || x.rid == "__DEFAULT_BF__") continue;
                string err = null; yield return RecoveredDynamicRoles.PrepareRole(x.rid, x.animation.url, x.animation.md5, null, e => err = e, () => this == null || !alive, "BF"); if (!alive) yield break;
                if (err != null) Debug.LogWarning("[BBPC.WBRoles] rol " + x.rid + " no cargado: " + err); else md5s[i] = x.animation.md5;
            }
            s.md5s = md5s;
        }

        // TrySwitchRole (BossFight 0x2C0B784, WorldBoss 0x2A7A080): nota propia SwitchBF (action_flag 1) acertada; en los holds, solo la cabeza -> FightPrefabsList.TryNext 0x2CFB7E8 (siguiente rol, con vuelta al primero).
        // Icono de cambio en la nota (RefreshHeadSpriteIfInVersusPlayRoom): BossFight, nota propia y mas de un rol; WorldBoss no lo pone. Los companeros grabados cambian con las notas SwitchBF que acertaron (ViewModelNeedRecord 0x2C0AF04 llama a TrySwitchRole con su playerID); los que juegan en vivo mandarian su RoleIndex por UDP (UpdateTeammateRoleIfNeed 0x2C0D2A8 / 0x2A895AC), que el port no recibe.
        private RecoveredPlayRoom room, tapRoom; private Action<BBPC.Gameplay.LaneContact, float> tapped; private bool hasSwitch; public Action<int, RecoveredServerRole> RoleChanged; private readonly HashSet<RecoveredStageNote> switched = new HashSet<RecoveredStageNote>();
        public void Listen(RecoveredPlayRoom pr)
        {
            foreach (var n in pr.Session.Notes) if (n.Human && n.Action.action_flag == 1) { hasSwitch = true; break; }
            Slot own = null; foreach (var s in slots) if (s.roles != null && ReferenceEquals(s.p, self)) own = s; if (own == null) return;
            var prev = pr.Session.Judged; pr.Session.Judged = (n, q) =>
            {
                if (prev != null) prev(n, q); if (!alive || !n.Human) return; bool miss = q == BBPC.Gameplay.HitQuality.Miss;
                if (n.Action.action_flag == 1 && switched.Add(n) && !miss) Switch(own); own.sing.Hit(own.actor, false, n.Action.ts, n.Action.key, miss, n.Hold); // TrySwitchRole y luego VSRefreshWith: canta el rol nuevo
            };
            tapRoom = pr; tapped = (c, t) => { if (alive && c.Phase == BBPC.Gameplay.LaneInputPhase.Began) own.sing.Tap(own.actor, false, c.Key); }; pr.InputObserved += tapped;
            if (bossFight && own.roles.Count > 1) { room = pr; pr.NoteSpawned += SwitchNote; }
        }
        // Golpe de un companero grabado: cambio de rol (solo la cabeza) y canto.
        public void Hit(int player, RecoveredRaidHit h)
        {
            if (!alive || slots == null || player < 0 || player >= slots.Length) return; var s = slots[player]; bool miss = h.q == BBPC.Gameplay.HitQuality.Miss;
            if (h.switchBf && !h.check && !miss) Switch(s); s.sing.Hit(s.actor, false, h.ts, h.key, miss, h.hold);
        }
        private void SwitchNote(RecoveredStageNote n, RecoveredUiTree tree) { if (n.Human && n.Action.action_flag == 1) RecoveredRoomBattle.PaintSwitch(n, tree); }
        private void Switch(Slot s)
        {
            if (s.md5s == null || s.container == null || s.roles.Count < 2) return; // los roles aun se estan preparando
            s.roleIndex = (s.roleIndex + 1) % s.roles.Count; s.role = s.roles[s.roleIndex]; s.md5 = s.md5s[s.roleIndex];
            if (s.actor != null) { s.actor.SetActive(false); Destroy(s.actor); s.actor = null; } Place(s); s.nameplateFixed = false; if (RoleChanged != null) RoleChanged(s.idx, s.role);
        }

        // Al montar el HUD (WorldBossContainerPresenter.Init): contenedores en sus puestos y NameRankInfo de cada jugador.
        public void AttachHud(Transform mainCanvas, Sprite[] medals)
        {
            hudMc = mainCanvas; rankSprites = medals; stageCam = fe.PortraitCamera; stageLayer = fe.PlayRoom.gameObject.layer;
            foreach (var c in Resources.FindObjectsOfTypeAll<Camera>()) if (c.name == "Original PlayRoom camera" && c.orthographic && c.gameObject.scene.IsValid() && (c.cullingMask & (1 << 30)) != 0) { stageCam = c; stageLayer = 30; break; } // "Original PlayRoom camera" (RecoveredRolePresentation) esta desactivada (se renderiza a mano a un RenderTexture): no sale en allCameras // el escenario (roles/fondo) se dibuja con su propia camara en la capa 30
            Debug.Log("[BBPC.WBRoles] camara de escenario=" + stageCam.name + " ortho=" + stageCam.orthographicSize + " capa=" + stageLayer);
            bool own = stageCam != fe.PortraitCamera; float k = own ? 1f : stageCam.orthographicSize / 5f; // con la camara del escenario las posiciones del typetree (unidades originales) valen tal cual y siguen su zoom/posicion (WorldBossCameraPresenter.InitCameraByConfig)
            root = new GameObject("BBPC_WBBFs").transform; if (own) root.SetParent(stageCam.transform.parent, false); root.localScale = Vector3.one * k; root.gameObject.layer = stageLayer;
            for (int i = 0; i < slots.Length; i++)
            {
                var s = slots[i]; var c = new GameObject("RoleDecorContainer" + i).transform; c.SetParent(root, false); var pp = bossFight ? BfPos[i] : Pos[i]; c.localPosition = new Vector3(pp.x, pp.y, 0f); c.localScale = Vector3.one * (bossFight ? 0.65f : 0.45f); c.gameObject.layer = root.gameObject.layer;
                var sg = c.gameObject.AddComponent<SortingGroup>(); sg.sortingOrder = bossFight ? RoleOrderBase + 3 + BfAdd[i] : RoleOrderBase + 11 - i; s.container = c; // UpdateSpriteGroupOrderWithOrder(11 - ranking) (+ offset del rolePart, no recuperado)
                s.info = mainCanvas.Find("UI/Stage/BattlerInfo/" + (bossFight ? "NameRankInfo" + (i + 1) : "NameRankInfoWorldBoss" + i));
                if (s.p == null || s.p.player == null || s.p.player.user == null || s.info == null) continue;
                BindInfo(s);
            }
            var bi = mainCanvas.Find("UI/Stage/BattlerInfo"); if (bi != null) bi.gameObject.SetActive(true);
            hudReady = true; Debug.Log("[BBPC.WBRoles] contenedores montados: " + slots.Length);
        }

        private static Transform F(Transform t, string path) { return t != null ? t.Find(path) : null; }

        // RefreshData: SetName(playerName, isSelf, guild) + Init(false) + RefreshRank(ranking)
        private void BindInfo(Slot s)
        {
            var t = s.info; var u = s.p.player.user; bool isSelf = ReferenceEquals(s.p, self);
            s.number = F(t, "Number") != null ? F(t, "Number").GetComponent<Image>() : null; s.num = F(t, "Number/Num") != null ? F(t, "Number/Num").GetComponent<Text>() : null;
            s.selfPart = F(t, "SelfPart"); s.companionPart = F(t, "CompanionPart"); s.guildHolder = F(t, "GuildPart/Layout/Horizontal");
            var nt = F(t, "CompanionPart/NameText"); if (nt != null) nt.GetComponent<Text>().text = u.screen_name ?? "";
            if (s.selfPart != null) s.selfPart.gameObject.SetActive(isSelf); if (s.companionPart != null) s.companionPart.gameObject.SetActive(!isSelf); // RefreshSelf
            string guild = u.guild != null ? u.guild.guild_name : null; var gt = F(t, "GuildPart/Layout/Horizontal/GuildText");
            if (s.guildHolder != null) { bool g = !string.IsNullOrEmpty(guild); s.guildHolder.gameObject.SetActive(g); if (g && gt != null) gt.GetComponent<Text>().text = guild; }
            var st = F(t, "GuildPart/Layout/SkillTimer"); if (st != null) st.gameObject.SetActive(false); // Init(false): progress apagado
            t.gameObject.SetActive(false); // oculto hasta que el rol exista (ResetPosition lo activa)
            RefreshRank(s, s.idx);
        }

        // NameRankInfoWorldBoss.RefreshRank: rank<3 = medalla rankSprite[rank] (numero apagado); si no, texto rank+1 (imagen apagada)
        private void RefreshRank(Slot s, int rank)
        {
            if (s.rank == rank || s.number == null) return; s.rank = rank;
            if (rank < 3) { if (rankSprites != null && rank < rankSprites.Length) s.number.sprite = rankSprites[rank]; if (bossFight) s.number.rectTransform.localScale = Vector3.one * (rank == 0 ? 1f : rank == 1 ? 0.9f : 0.8f); /* NameRankInfo.RefreshRank (0x2B07D9C): escala 1 / 0,9 / 0,8 */ s.number.enabled = true; if (s.num != null) s.num.enabled = false; }
            else { if (s.num != null) { s.num.text = (rank + 1).ToString(); s.num.enabled = true; } s.number.enabled = false; }
        }

        // WorldBossContainerPresenter.RefreshScore: jugadores validos ordenados por puntuacion (desc) -> RefreshRank(contador)
        public void RefreshScore(int[] scores)
        {
            if (slots == null || scores == null) return; var order = new List<int>();
            for (int i = 0; i < slots.Length && i < scores.Length; i++) if (slots[i].p != null && slots[i].p.player != null && slots[i].p.player.user != null) order.Add(i);
            order.Sort((a, b) => { int c = scores[b].CompareTo(scores[a]); return c != 0 ? c : a.CompareTo(b); });
            for (int r = 0; r < order.Count; r++) RefreshRank(slots[order[r]], r);
            if (bossFight && hudReady) for (int r = 0; r < order.Count && r < 3; r++) CheckPosition(slots[order[r]], r); // RefreshScore -> CheckPosition (0x2B09D84)
        }

        // PlayerNameRoleComponent.CheckPosition/DoMove (0x2B09D84 / 0x2B0A6C8): el 1o/2o/3o por puntuacion toma Ranking First(4)/Second(5)/Third(3) y su GetPos (= puesto de container1/2/3 = BfPos[0/1/2]);
        // si cambia y no se esta moviendo: NameRankInfo.EnableObj(false), DOMove(container, GetPos, 0,5 s; DOTween Ease.OutQuad por defecto), al acabar ResetPosition(info, top = ranking != Second), EnableObj(true), UpdateSpriteGroupOrderWithOrder(GetAddOrder).
        // NO recuperado: el parametro top=false (Second) de GetVSInfoPosition (la decompilacion pierde el float): se usa siempre el techo del rol.
        private void CheckPosition(Slot s, int place)
        {
            if (s.container == null || s.moving) return; if (s.pos < 0) s.pos = s.idx; if (s.pos == place) return;
            s.moving = true; if (s.info != null) s.info.gameObject.SetActive(false); s.nameplateFixed = false;
            StartCoroutine(DoMove(s, place)); Debug.Log("[BBPC.WBRoles] DoMove jugador " + s.idx + " puesto " + (s.pos + 1) + " -> " + (place + 1));
        }
        private IEnumerator DoMove(Slot s, int place)
        {
            var from = s.container.localPosition; var to = new Vector3(BfPos[place].x, BfPos[place].y, from.z); const float dur = 0.5f;
            for (float t = 0f; t < dur; t += Time.unscaledDeltaTime) { if (!alive || s.container == null) yield break; float u = t / dur; s.container.localPosition = Vector3.LerpUnclamped(from, to, 1f - (1f - u) * (1f - u)); yield return null; } // OutQuad
            if (!alive || s.container == null) yield break;
            s.container.localPosition = to; var sg = s.container.GetComponent<SortingGroup>(); if (sg != null) sg.sortingOrder = RoleOrderBase + 3 + BfAdd[place];
            s.pos = place; s.moving = false; // LateUpdate recoloca la placa sobre el rol y la reactiva (ResetPosition + EnableObj(true))
        }

        // UpdateRoleFromPrefab: el prefab del primer rol del jugador (bf_play del pack, o BF_Default) bajo el contenedor
        private void Place(Slot s)
        {
            if (s.container == null || s.actor != null) return; GameObject actor = null;
            if (!string.IsNullOrEmpty(s.md5))
            {
                actor = RecoveredDynamicRoles.InstantiateRole(s.md5, "bf_play", s.container);
                if (actor == null) Debug.LogWarning("[BBPC.WBRoles] rol " + s.role.rid + " sin prefab bf_play");
                else { SetLayer(actor, s.container.gameObject.layer); var rp = RecoveredRolePlayer.Attach(actor); RecoveredIdleReplay.Attach(actor, rp); }
            }
            if (actor == null && string.IsNullOrEmpty(s.md5))
            {
                var prefab = Resources.Load<GameObject>(RecoveredRoleAssets.PrefabResource(RecoveredSkinPreview.DefaultBfBundle, "BF_Default"));
                if (prefab != null) { actor = Instantiate(prefab, s.container, false); SetLayer(actor, s.container.gameObject.layer); actor.AddComponent<RecoveredVsHome.IdleKeeper>(); }
            }
            if (actor != null && s.idx == 0) StartCoroutine(Diag(actor)); if (actor != null && s.entryHide) actor.SetActive(false);
            s.actor = actor; s.tried = true; Debug.Log("[BBPC.WBRoles] rol " + s.idx + " " + (s.role != null ? s.role.rid : "def") + " " + (actor != null ? "ok" : "sin actor"));
        }

        // diagnostico: por que los roles no se ven (sorting, visibilidad, estado de render)
        private IEnumerator Diag(GameObject actor)
        {
            yield return new WaitForSecondsRealtime(3f); if (actor == null) yield break;
            foreach (var sr in actor.GetComponentsInChildren<SpriteRenderer>(true)) { Debug.Log("[BBPC.WBRoles] DIAG actorSR " + sr.name + " en=" + sr.enabled + " act=" + sr.gameObject.activeInHierarchy + " vis=" + sr.isVisible + " layer=" + SortingLayer.IDToName(sr.sortingLayerID) + " ord=" + sr.sortingOrder + " col=" + sr.color + " sprite=" + (sr.sprite != null) + " b=" + sr.bounds.center + "/" + sr.bounds.size + " lay=" + sr.gameObject.layer); break; }
            var sg = actor.GetComponentInParent<SortingGroup>(); Debug.Log("[BBPC.WBRoles] DIAG group layer=" + (sg != null ? SortingLayer.IDToName(sg.sortingLayerID) : "-") + " ord=" + (sg != null ? sg.sortingOrder : 0) + " cam cull=" + fe.PortraitCamera.cullingMask + " camPos=" + fe.PortraitCamera.transform.position);
            var dict = new Dictionary<string, int[]>();
            foreach (var sr in FindObjectsOfType<SpriteRenderer>())
            {
                if (sr.transform.IsChildOf(root)) continue; var key = SortingLayer.IDToName(sr.sortingLayerID) + "/L" + sr.gameObject.layer; int[] mm; if (!dict.TryGetValue(key, out mm)) dict[key] = mm = new[] { int.MaxValue, int.MinValue, 0 };
                mm[0] = Mathf.Min(mm[0], sr.sortingOrder); mm[1] = Mathf.Max(mm[1], sr.sortingOrder); mm[2]++;
            }
            foreach (var cv in FindObjectsOfType<Canvas>()) if (cv.isRootCanvas && cv.gameObject.activeInHierarchy) Debug.Log("[BBPC.WBRoles] DIAG canvas " + cv.name + " mode=" + cv.renderMode + " order=" + cv.sortingOrder + " layer=" + SortingLayer.IDToName(cv.sortingLayerID) + " cam=" + (cv.worldCamera != null ? cv.worldCamera.name : "-"));
            int ord; if (int.TryParse(Environment.GetEnvironmentVariable("BBPC_WB_ROLEORD"), out ord)) foreach (var sl in slots) { var g = sl.container != null ? sl.container.GetComponent<SortingGroup>() : null; if (g != null) g.sortingOrder = ord - sl.idx; Debug.Log("[BBPC.WBRoles] DIAG orden de grupo forzado a " + ord); }
            foreach (var kv in dict) Debug.Log("[BBPC.WBRoles] DIAG scene SR " + kv.Key + " ord " + kv.Value[0] + ".." + kv.Value[1] + " n=" + kv.Value[2]);
        }

        // posicion de mundo del escenario -> misma posicion en pantalla en el plano del canvas del HUD (camara del HUD)
        private Vector3 ToUi(Vector3 world, Transform info)
        {
            var ui = fe.PortraitCamera; if (stageCam == ui) return new Vector3(world.x, world.y, info.position.z);
            var vp = stageCam.WorldToViewportPoint(world); vp.z = ui.WorldToViewportPoint(info.position).z; return ui.ViewportToWorldPoint(vp); // el escenario se dibuja en un RenderTexture del tamano de la pantalla: se pasa por coordenadas de viewport
        }

        private static void SetLayer(GameObject go, int layer) { go.layer = layer; foreach (Transform t in go.transform) SetLayer(t.gameObject, layer); }

        // GetVSInfoPosition(top): x = pivote del rol, y = techo del primer SpriteRenderer; ResetPosition(top): +ortho/5*0,3 en y. NameRankInfo.LateUpdate mantiene rootContainer.position = fixPosition.
        private void LateUpdate()
        {
            if (!hudReady || slots == null) return; var cam = fe.PortraitCamera; float up = stageCam.orthographicSize / 5f * 0.3f;
            foreach (var s in slots)
            {
                if (s.info == null || s.container == null || s.p == null || s.moving || s.entryHide) continue;
                if (!s.nameplateFixed && s.actor != null)
                {
                    var sr = s.actor.GetComponentInChildren<SpriteRenderer>(); if (sr != null && sr.sprite != null && sr.bounds.size.y > 0.01f)
                    {
                        var b = sr.bounds; s.fix = new Vector3(s.actor.transform.position.x, b.max.y + up, s.actor.transform.position.z); s.nameplateFixed = true; s.info.gameObject.SetActive(true);
                        Debug.Log("[BBPC.WBRoles] nameplate " + s.idx + " fix=" + s.fix + " bounds=" + b.size);
                    }
                }
                if (!s.nameplateFixed && s.tried && s.actor == null) { s.fix = new Vector3(s.container.position.x, s.container.position.y + up, s.container.position.z); s.nameplateFixed = true; s.info.gameObject.SetActive(true); } // sin rol: el nombre sigue en su puesto
                if (s.nameplateFixed) s.info.position = ToUi(s.fix, s.info); // fix en mundo; en level19 MainCanvas usa la propia Main Camera, asi que sigue movimiento y zoom
            }
        }

        public Transform InfoOf(string auid) { if (slots != null) foreach (var s in slots) if (s != null && s.p != null && s.p.player != null && s.p.player.user != null && s.p.player.user.auid == auid) return s.info != null ? s.info : s.container; return null; } // emoticonos: placa del jugador
        public void Dispose() { alive = false; if (tapRoom != null) tapRoom.InputObserved -= tapped; if (room != null) room.NoteSpawned -= SwitchNote; if (root != null) Destroy(root.gameObject); Destroy(gameObject); }
    }
}
