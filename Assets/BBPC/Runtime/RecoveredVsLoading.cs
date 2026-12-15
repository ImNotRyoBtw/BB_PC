using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Pantalla de carga VS online (escena OnlineVSLoading = level10 de data.unity3d; OnlineLoadingPresenter + OnlineVSLoadEffect). Pack 7c1d3e5a... (level_to_pack.py level10 Canvas20 Canvas30 + level_anim.py).
    // Ghidra OnlineVSLoadEffect: Init (Start): apaga MatchLine/RoleInfo/VsObject/VSSongCell, reparte los roles en las RoleQueue de LeftCell/RightCell (izquierda = el propio si play_type==2, si no el rival),
    // espera 1 s; StartMove: Animator.SetInteger("action", 1) en ambas celdas (1 = LeftToLeft/RightToRight; el controller entra por condicion action==1/2) y espera a que ambos clips lleguen a normalizedTime>=1;
    // ChangeWhiteLight: VsObject on, 0,5 s; Show: apaga LeftCell/RightCell y enciende MatchLine, RoleInfo y VSSongCell (y dispara EffectFinish = LoadAssets).
    // OnlineLoadingPresenter.InitData: playType 2 -> isBf=false: leftInfo = propio, rightInfo = rival; playType 1 -> isBf=true: leftInfo = rival, rightInfo = propio (RefreshRankInfo, RefreshBoxData,
    // LoadSelfPrefabs(roles, 0x15), SetMirror solo en leftInfo, RefreshIsYou(propio), SetAsBoyFriendText: left = BossName, right = BFName con "vs_as_sb"); VSSongCell.RefreshData (titulo, artista, dificultad, portada).
    // LoadAssets: progreso propio -> slider del info propio; IN 1041 del rival -> slider del rival. Tras cargar espera 32 s y, si no empezo la partida, activa ReturnButton.
    // Portado: MatchAudio, StopBGM, borde por dificultad. NO portado: GodLoad1V1Panel (duelos), ArenaWins (solo con VSGameManager+0x98=arena; RoleRankInfo.SetArenaWins; 1v1 normal lo oculta como aqui), rival offline (GetRivalOnline==3).
    public sealed class RecoveredVsLoading : MonoBehaviour, IVsLoadView
    {
        public const string Pack = "7c1d3e5a9b2f4d68a0e1c3b5d7f90a24";
        private const int Order20 = 150, Order30 = 160; // Canvas20 / Canvas30 del original (20/30) por encima del resto de la UI del port; los roles quedan entre ambos (RoleQueue rise 0x15)
        private RecoveredFrontend fe; private RecoveredUiData pack; private UcData anim; private RecoveredUiTree t20, t30; private RecoveredCoverCache covers;
        private RecoveredBattlePlayer me, rival; private SongMetadata stage; private bool selfLeft; private Action onReturn; private int roleBase = Order20;
        private Transform infoL, infoR; private Slider selfSlider, rivalSlider; private GameObject returnButton;
        private readonly List<GameObject> actors = new List<GameObject>(); private int gen; private bool alive = true;
        public bool Shown { get; private set; } // Show() ya paso (RoleInfo visible)

        public static RecoveredVsLoading Show(RecoveredFrontend fe, RecoveredBattlePlayer me, RecoveredBattlePlayer rival, SongMetadata stage, Action onReturn)
        {
            var r = new GameObject("VsLoading").AddComponent<RecoveredVsLoading>(); r.transform.SetParent(fe.transform, false);
            try { r.Build(fe, me, rival, stage, onReturn); }
            catch (Exception e) { Debug.LogWarning("[BBPC.VsLoading] " + e); }
            return r;
        }

        // Ayudante para la pantalla de resultado (VSResultComponent.UpdatePlayerInfos/UpdateRoleBF reutilizan RoleRankInfo): rellena RoleRankInfo y carga roles sin montar la pantalla de carga.
        public static RecoveredVsLoading Helper(RecoveredFrontend fe, Transform parent, SongMetadata stage, int roleBase)
        {
            var r = new GameObject("VsRoleInfoHelper").AddComponent<RecoveredVsLoading>(); r.transform.SetParent(parent, false);
            r.fe = fe; r.stage = stage; r.roleBase = roleBase; r.covers = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>();
            return r;
        }

        // RoleQueue.Update con actType Fail (RoleQueue.RefreshAnimators act=Fail para el perdedor, VSResultComponent.UpdateRoleBF): cada 0,5 s Animator.Play(downFail) (BoyAnimator static +0x18); sin idle.
        internal sealed class FailKeeper : MonoBehaviour
        {
            private RecoveredRolePlayer rp; private Animator animator; private int hash; private float timer;
            public void Init(RecoveredRolePlayer p) { rp = p; }
            private void Awake() { animator = GetComponentInChildren<Animator>(); hash = Animator.StringToHash("Base Layer.downFail"); }
            private void Update()
            {
                timer += Time.deltaTime; if (timer < .5f) return; timer = 0f;
                if (rp != null) rp.Play("downFail"); else if (animator != null && animator.HasState(0, hash)) animator.Play(hash, 0, 0f);
            }
        }

        private static GameObject Child(Transform p, string name) { var t = p != null ? p.Find(name) : null; return t != null ? t.gameObject : null; }
        private static void Active(GameObject g, bool on) { if (g != null) g.SetActive(on); }

        private RecoveredUiTree BuildCanvas(string scene, int order)
        {
            var sc = Array.Find(pack.scenes, s => s.name == scene); if (sc == null) throw new InvalidOperationException("escena " + scene + " ausente");
            var tree = RecoveredUiBuilder.Build(pack, sc, fe.transform, fe.PortraitCamera); tree.Root.transform.SetParent(transform, false);
            var cgo = tree.Find(scene); cgo.transform.SetParent(tree.Root.transform, false);
            var cv = cgo.GetComponent<Canvas>(); cv.overrideSorting = true; cv.sortingOrder = order;
            var r = (RectTransform)cgo.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one; r.localPosition = new Vector3(r.localPosition.x, r.localPosition.y, 0f);
            return tree;
        }

        private void Build(RecoveredFrontend frontend, RecoveredBattlePlayer self, RecoveredBattlePlayer rv, SongMetadata st, Action back)
        {
            fe = frontend; me = self; rival = rv; stage = st; onReturn = back;
            pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = Pack }); if (pack == null) throw new InvalidOperationException(RecoveredUiPacks.LastError);
            anim = RecoveredUiAnim.Load(RecoveredUiPacks.FindDirectory(Pack));
            covers = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>();
            covers.AllowRemote = Application.isPlaying; // la portada del VSSongCell y los name_box se descargan del CDN (Texture2DRequest GET)
            selfLeft = me != null && me.play_type == 2; // InitData: playType 2 -> isBf=false (propio a la izquierda)
            t20 = BuildCanvas("Canvas20", Order20); t30 = BuildCanvas("Canvas30", Order30);
            foreach (var t in new[] { t20, t30 }) if (anim != null && anim.animators != null) foreach (var a in anim.animators) { GameObject go; if (t.Objects.TryGetValue(a.owner, out go)) { if (go.name == "BorderImage" && go.transform.parent != null && go.transform.parent.name == "VSSongCell" && (stage == null || stage.CurrentDifficulty != 8)) continue; RecoveredUiClipPlayer.Attach(go, anim, a, pack); } } // BorderImage de VSSongCell: el controller depende de la dificultad (DifficultyStyle +0x40, VSSongCell.RefreshData); el del prefab es Omega/WorldBoss -> sin animar (queda el sprite del estilo)
            // RoleInfo: dos RoleRankInfo (x = -250 izquierda, 250 derecha)
            var infos = new List<Transform>(); foreach (var go in t30.Objects.Values) if (go != null && go.name == "RoleRankInfo") infos.Add(go.transform);
            infos.Sort((a, b) => ((RectTransform)a).anchoredPosition.x.CompareTo(((RectTransform)b).anchoredPosition.x)); infoL = infos[0]; infoR = infos[1];
            var selfInfo = selfLeft ? infoL : infoR; var rivalInfo = selfLeft ? infoR : infoL;
            selfSlider = SliderOf(selfInfo); rivalSlider = SliderOf(rivalInfo);
            FillInfo(infoL, selfLeft ? me : rival, selfLeft, true); FillInfo(infoR, selfLeft ? rival : me, !selfLeft, false);
            FillSong();
            // Init (OnlineVSLoadEffect): todo apagado salvo las celdas; roles en las celdas y en el RoleInfo
            Active(t20.Find("MatchLine"), false); Active(t30.Find("RoleInfo"), false); Active(t30.Find("VsObject"), false); Active(t20.Find("VSSongCell"), false); Active(returnButton = t30.Find("ReturnButton"), false);
            var lc = t20.Find("LeftCell"); var rc = t20.Find("RightCell");
            StartCoroutine(LoadRoles(lc != null ? lc.transform.Find("RoleQueue") : null, RolesOf((selfLeft ? me : rival)), null));
            StartCoroutine(LoadRoles(rc != null ? rc.transform.Find("RoleQueue") : null, RolesOf((selfLeft ? rival : me)), null));
            StartCoroutine(LoadRoles(infoL.Find("RoleQueue"), RolesOf(selfLeft ? me : rival), selfLeft ? infoL : null));
            StartCoroutine(LoadRoles(infoR.Find("RoleQueue"), RolesOf(selfLeft ? rival : me), selfLeft ? null : infoR));
            SetMirror(infoL); // RoleRankInfo.SetMirror solo en leftInfo (escala x = -1 de Single/Couple/Triple)
            StartCoroutine(Effect(lc, rc));
            // OnlineLoadingPresenter.Start: StopBGM; MatchAudio.Awake (si Effect on): AudioSource con el clip match de ui_config (SE_Match_N black / SE_Match white), en bucle
            RecoveredSoundManager.StopBGM();
            if (RecoveredSoundManager.EffectOn)
            {
                var clip = Resources.Load<AudioClip>("RecoveredUiConfig/" + RecoveredUiConfig.Variant + "/se/" + (RecoveredUiConfig.Variant == "white" ? "SE_Match" : "SE_Match_N"));
                if (clip != null) { var a = gameObject.AddComponent<AudioSource>(); a.clip = clip; a.loop = true; a.playOnAwake = false; a.Play(); Debug.Log("[BBPC.VsLoading] MatchAudio " + clip.name); }
                else Debug.LogWarning("[BBPC.VsLoading] MatchAudio: clip no encontrado");
            }
            Debug.Log("[BBPC.VsLoading] dificultad=" + (stage != null ? stage.CurrentDifficulty : 0));
            Debug.Log("[BBPC.VsLoading] pantalla montada: propio a la " + (selfLeft ? "izquierda" : "derecha") + " (play_type=" + (me != null ? me.play_type : 0) + ") rival=" + (rival != null && rival.user != null ? rival.user.screen_name : "?"));
        }

        private static Slider SliderOf(Transform info) { var s = info.Find("LoadingSlider"); return s != null ? s.GetComponent<Slider>() : null; }

        private static void SetMirror(Transform info)
        {
            var q = info.Find("RoleQueue"); if (q == null) return;
            foreach (var n in new[] { "Single", "Couple", "Triple" }) { var t = q.Find(n); if (t != null) t.localScale = new Vector3(-1f, 1f, 1f); }
        }

        // RoleRankInfo.RefreshRankInfo + RefreshBoxData + SetAsBoyFriendText + RefreshIsYou
        internal void FillInfo(Transform info, RecoveredBattlePlayer p, bool isYou, bool left)
        {
            var u = p != null ? p.user : null; var rk = p != null ? p.rank_info : null;
            foreach (var side in new[] { "Right", "Left" })
            {
                var bg = info.Find(side + "TextBgImage"); if (bg == null) continue;
                var rg = bg.Find("RankImageComponent" + side[0]); int rank = rk != null ? rk.rank : 0;
                RecoveredNameBox.ApplyRank(rg, rank, rk != null ? rk.level : 0, rk != null ? rk.rank_num : 0);
                var rec = bg.Find("RankEffectController"); if (rec != null && rank > 0) { try { RecoveredParticleBuilder.ApplyRankEffect(rec, rank, 100f); } catch (Exception e) { Debug.LogWarning("[BBPC.VsLoading] RankEffect: " + e.Message); } }
                string guild = u != null && u.guild != null ? u.guild.guild_name : null;
                var nbx = bg.Find("NameBoxComponent" + side[0]);
                RecoveredNameBox.Bind(nbx, covers, u != null ? u.name_box : null, u != null ? u.screen_name : "", guild, false);
                var fo = nbx != null ? nbx.Find("FriendOrEmoji") : null; if (fo != null) fo.gameObject.SetActive(false); // boton amigo/emoji (PopupWindow) solo en listas de amigos; aqui el original no lo muestra
            }
            var nt = info.Find("NameText"); string bf = stage != null ? (left ? stage.boss_name : stage.bf_name) : null; // left = BossName (+0xA8), right = BFName (+0xA0)
            if (nt != null && nt.TryGetComponent<Text>(out var tx)) tx.text = RecoveredLocalization.Text("vs_as_sb", "as _$$_").Replace("_$$_", bf ?? "");
            var you = info.Find("YouImage"); if (you != null) you.gameObject.SetActive(isYou);
        }

        private void FillSong()
        {
            var sc = t20.Find("VSSongCell"); if (sc == null || stage == null) return; var t = sc.transform;
            Action<string, string> txt = (n, v) => { var c = t.Find(n); if (c != null && c.TryGetComponent<Text>(out var x)) x.text = v ?? ""; };
            txt("SongText", stage.title); txt("ArtistText", stage.artist);
            var d = t.Find("DifficultyText"); if (d != null && d.TryGetComponent<Text>(out var dt)) { d.gameObject.SetActive(true); RecoveredDifficultyStyles.ApplyLabel(dt, stage.CurrentDifficulty); }
            // VSSongCell.RefreshData: borderImage.sprite = estilo de dificultad (DifficultyStyleConfig); el controller animado del borde no se porta (igual que en freeplay)
            var bd = t.Find("BorderImage"); RecoveredDifficultyStyle ds;
            if (bd != null && bd.TryGetComponent<Image>(out var bi) && RecoveredDifficultyStyles.TryGet(stage.CurrentDifficulty, out ds)) { var spr = RecoveredUiBuilder.Asset<Sprite>(RecoveredDifficultyStyles.Data, ds.resourceId); if (spr != null) bi.sprite = spr; }
        }
        // La portada se enlaza al activarse VSSongCell (Show): RecoveredCoverBinding descarta el resultado si el objeto esta inactivo (isActiveAndEnabled) y la celda esta apagada hasta Show.
        private void BindCover()
        {
            var sc = t20.Find("VSSongCell"); if (sc == null || stage == null) return; var t = sc.transform;
            var cover = t.Find("CoverIcon"); if (cover == null || stage.cover == null) { Debug.LogWarning("[BBPC.VsLoading] cover: sin CoverIcon o sin stage.cover"); return; }
            var b = cover.GetComponent<RecoveredCoverBinding>() ?? cover.gameObject.AddComponent<RecoveredCoverBinding>(); cover.gameObject.SetActive(true);
            { var sb = new System.Text.StringBuilder(); foreach (Transform c in t) sb.Append(c.name).Append(c.GetComponent<RawImage>() != null ? "(raw)" : c.GetComponent<Image>() != null ? "(img)" : "").Append(' '); Debug.Log("[BBPC.VsLoading] VSSongCell hijos: " + sb); }
            Debug.Log("[BBPC.VsLoading] cover: img=" + cover.TryGetComponent<Image>(out var ci) + " raw=" + cover.TryGetComponent<RawImage>(out var ri) + " remote=" + covers.AllowRemote + " url=" + (stage.cover.urls != null && stage.cover.urls.Length > 0 ? stage.cover.urls[0] : "-"));
            if (ri != null) b.Bind(covers, stage.cover, ri, null); else if (ci != null) b.BindSprite(covers, stage.cover, ci);
        }

        // OnlineVSLoadEffect.Init -> StartMove -> ChangeWhiteLight -> Show
        private IEnumerator Effect(GameObject lc, GameObject rc)
        {
            yield return new WaitForSecondsRealtime(1f); // Init: UniTask.Delay(1 s)
            string ls = "LeftToLeft", rs = "RightToRight"; // action = 1 (propio a su lado coherente con play_type); action 2 = LeftToRight/RightToLeft
            float len = 1.5f; // duracion de los clips (anim.json: LeftToLeft/RightToRight 1.5 s); el original espera normalizedTime>=1 en ambos
            if (anim != null) foreach (var c in anim.clips) if (c.name == ls || c.name == rs) len = Mathf.Max(len, c.duration - c.start);
            PlayCell(lc, ls); PlayCell(rc, rs);
            yield return new WaitForSecondsRealtime(len);
            Active(t30.Find("VsObject"), true); // ChangeWhiteLight: VS/Boom/RedBg animan al activarse
            yield return new WaitForSecondsRealtime(0.5f);
            Active(lc, false); Active(rc, false); Active(t20.Find("MatchLine"), true); Active(t30.Find("RoleInfo"), true); Active(t20.Find("VSSongCell"), true); BindCover(); // Show
            Shown = true; Debug.Log("[BBPC.VsLoading] Show: RoleInfo visible");
        }
        private static void PlayCell(GameObject cell, string state) { if (cell == null) return; var p = cell.GetComponent<RecoveredUiClipPlayer>(); if (p != null) p.PlayState(state); }

        // SetSliderValue: activa el slider y fija el valor (0..100)
        public void SetOwnProgress(int pct) { SetSlider(selfSlider, pct); }
        public void SetRivalProgress(int pct) { SetSlider(rivalSlider, pct); }
        private static void SetSlider(Slider s, int pct) { if (s == null) return; if (!s.gameObject.activeSelf) s.gameObject.SetActive(true); s.value = Mathf.Clamp(pct, 0, 100); }

        // LoadAssets terminado: tras Delay(32 s) sin empezar la partida, ReturnButton (OnlineLoadingPresenter._LoadAssets_d__21)
        public void OwnLoaded() { StartCoroutine(ReturnAfter()); }
        private IEnumerator ReturnAfter()
        {
            yield return new WaitForSecondsRealtime(32f); if (!alive || returnButton == null) yield break;
            returnButton.SetActive(true); var b = returnButton.GetComponent<Button>(); if (b != null) { b.interactable = true; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => { if (onReturn != null) onReturn(); }); }
            Debug.Log("[BBPC.VsLoading] ReturnButton activo");
        }

        internal static List<RecoveredServerRole> RolesOf(RecoveredBattlePlayer p)
        {
            var rids = new List<RecoveredServerRole>(); var u = p != null ? p.user : null; if (u == null) { rids.Add(null); return rids; }
            if (u.battle_bfs != null) for (int bi = 0; bi < u.battle_bfs.Length && rids.Count < 3; bi++) { var r = u.battle_bfs[bi]; if (r != null && !string.IsNullOrEmpty(r.rid)) rids.Add(r); else if (bi == 0) rids.Add(null); }
            if (rids.Count == 0) rids.Add(u.bf != null && !string.IsNullOrEmpty(u.bf.rid) ? u.bf : null);
            return rids;
        }

        // RoleQueue (igual que RecoveredPrivateRoom.LoadRoles): Single/Couple/Triple segun cuantos roles; slot 0 vacio = BF por defecto.
        internal IEnumerator LoadRoles(Transform queue, List<RecoveredServerRole> roles, Transform youInfo, bool fail = false)
        {
            if (queue == null) yield break; int g = gen;
            foreach (Transform t in queue) if (t.name == "ShowEmoticonComponent") t.gameObject.SetActive(false);
            int n = Math.Min(roles.Count, 3); string gname = n == 1 ? "Single" : n == 2 ? "Couple" : "Triple"; Transform group = null;
            foreach (Transform t in queue) if (t.name == "Single" || t.name == "Couple" || t.name == "Triple") { bool on = t.name == gname; t.gameObject.SetActive(on); if (on) group = t; }
            if (group == null) yield break;
            string[] names = n == 1 ? new[] { "SingleMiddle" } : n == 2 ? new[] { "CoupleLeft", "CoupleRight" } : new[] { "TripleMiddle", "TripleLeft", "TripleRight" };
            int[] orders = n == 1 ? new[] { 5 } : n == 2 ? new[] { 5, 4 } : new[] { 5, 4, 3 };
            var req = Resources.LoadAsync<GameObject>(RecoveredRoleAssets.PrefabResource(RecoveredSkinPreview.DefaultBfBundle, "BF_Default")); yield return req;
            GameObject first = null;
            for (int i = 0; i < n && alive && g == gen; i++)
            {
                if (queue == null || group == null) yield break; var slot = group.Find(names[i]); if (slot == null) continue; // escala del slot = la del prefab original (150/135/130)
                var sg = slot.GetComponent<SortingGroup>() ?? slot.gameObject.AddComponent<SortingGroup>(); sg.sortingOrder = roleBase + 1 + orders[i];
                var role = roles[i]; GameObject actor = null;
                if (role != null && role.animation != null && !string.IsNullOrEmpty(role.animation.md5) && role.rid != "__DEFAULT_BF__")
                {
                    string err = null; yield return RecoveredDynamicRoles.PrepareRole(role.rid, role.animation.url, role.animation.md5, null, e => err = e, () => this == null || !alive || g != gen, "BF");
                    if (!alive || g != gen || slot == null) yield break; // el slot puede destruirse durante la descarga (pantalla cerrada): NRE en slot.gameObject
                    if (err != null) { Debug.LogWarning("[BBPC.VsLoading] rol " + role.rid + " no cargado: " + err); continue; }
                    actor = RecoveredDynamicRoles.InstantiateRole(role.animation.md5, "bf_play", slot);
                    if (actor == null) { Debug.LogWarning("[BBPC.VsLoading] rol " + role.rid + " sin prefab bf_play"); continue; }
                    SetLayer(actor, slot.gameObject.layer); var rp = RecoveredRolePlayer.Attach(actor); if (fail) actor.AddComponent<FailKeeper>().Init(rp); else RecoveredIdleReplay.Attach(actor, rp);
                }
                else
                {
                    var prefab = req.asset as GameObject; if (prefab == null) { Debug.LogWarning("[BBPC.VsLoading] sin prefab BF_Default"); continue; }
                    actor = Instantiate(prefab, slot, false); SetLayer(actor, slot.gameObject.layer); if (fail) actor.AddComponent<FailKeeper>(); else actor.AddComponent<RecoveredVsHome.IdleKeeper>();
                }
                actors.Add(actor); if (first == null) first = actor; Debug.Log("[BBPC.VsLoading] rol " + (role != null ? role.rid : "def") + " en " + slot.name + " t=" + Time.realtimeSinceStartup);
                yield return null;
            }
            if (youInfo != null && first != null && alive) { yield return null; yield return null; PlaceYou(youInfo, first); }
        }

        // RoleRankInfo.RefreshIsYou: YouImage en (x del primer rol, techo del primer SpriteRenderer + 0,35 u del original escalado a la ortho del port)
        private void PlaceYou(Transform info, GameObject tag)
        {
            // RoleQueue.GetTagObject (0x2AF8A38) / AddAnimatorByObject (0x2AF8B60): con "_ugoku" en el nombre el tag es GetChild(0), no la raiz.
            if (tag != null && tag.name.Contains("_ugoku") && tag.transform.childCount > 0) tag = tag.transform.GetChild(0).gameObject;
            var you = info.Find("YouImage"); var sr = tag != null ? tag.GetComponentInChildren<SpriteRenderer>() : null; if (you == null || sr == null) return;
            var b = sr.bounds; var tp = tag.transform.position; float k = fe.PortraitCamera.orthographicSize / 5f;
            you.position = new Vector3(tp.x, b.center.y + b.extents.y + 0.35f * k, tp.z);
        }
        private static void SetLayer(GameObject go, int layer) { go.layer = layer; foreach (Transform t in go.transform) SetLayer(t.gameObject, layer); }

        public void Dispose()
        {
            alive = false; gen++; StopAllCoroutines();
            if (t20 != null && t20.Root != null) Destroy(t20.Root); if (t30 != null && t30.Root != null) Destroy(t30.Root);
            Destroy(gameObject);
        }
    }
}
