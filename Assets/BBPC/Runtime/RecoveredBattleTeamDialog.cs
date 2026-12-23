using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // BattleBFTeamEditDialog (TeamButton "Edit Team" del panel VS), prefab original Assets/Prefabs/MainRoom/BattleTeam/BattleBFTeamEditDialog (bundle lightdialog11,
    // convertido con UiPackWorker a StreamingAssets/Recovered606/UiPacks/8cc8a349...; escenas BattleBFTeamEditDialog + TeamTripleCell).
    // Logica (Ghidra): VSTeamRolesManager.PrepareChangeSelectedRoles (copia el equipo a preview), GetOwnBfs(index) (lista de BF propios; para index != 0 el elemento 0 pasa a null = celda
    // "No BF"), SetSelectingRole (cada celda fija el rol del slot activo), TeamMemberButtonClicked (pestanas No1-3), Close -> NeedUpdate -> UpdateSelectingBFToSelected ->
    // UserProfileManager.UpdateVSBattleBFsAsync (POST /beatmusic/role/config mflag 8 battle_bfs). Close y SelectButton guardan si el equipo cambio.
    // No portado: decoraciones (DecorativePanel), EX level/Challenge/estado pin-hide, orden por rareza (SortButton), actor 3D del rol (solo BF por defecto animado, resto portada).
    public sealed class RecoveredBattleTeamDialog : MonoBehaviour
    {
        public const string PackMd5 = "8cc8a349726c0202456795e8d1797a6f";
        private RecoveredFrontend frontend; private RecoveredCoverCache covers; private RecoveredUiData pack, rarityData; private Text selText; private Image selImg;
        private RecoveredUiTree tree; private Transform listContainer, previewHost, noBf; private RawImage coverPreview; private RecoveredSkinPreview skinPreview;
        private readonly Button[] tabs = new Button[3]; private readonly List<GameObject> rows = new List<GameObject>();
        private string[] slots = new string[3], original = new string[3]; private string previewRid; private int active; private List<RecoveredServerRole> list = new List<RecoveredServerRole>(); // list[0] == null -> "No BF"
        private readonly Dictionary<string, int> roleState = new Dictionary<string, int>(); private Transform stateSet; private bool arranging;
        private readonly Dictionary<string, RecoveredCustomRole> customs = new Dictionary<string, RecoveredCustomRole>(); private RecoveredExStateButton exButton; private bool choosingEx; // BF EX: CustomBfModel por rid + EXStateButton (levelShiftEXButton)
        private RecoveredServerRole defaultRole; private Text sortText; private GameObject help; private bool saving; private IDisposable wheel;
        public int OrderOffset; // 0 en el VS; la sala privada (HUD 46) lo sube para quedar encima
        public bool IsOpen => tree != null;
        public void PickForTest(string rid) { if (tree == null || list.Find(x => Rid(x) == rid) == null) return; previewRid = rid; Populate(); } // driver `teampick`

        public void Initialize(RecoveredFrontend host) { frontend = host; covers = host.GetComponent<RecoveredCoverCache>() ?? host.gameObject.AddComponent<RecoveredCoverCache>(); }

        private static string Rid(RecoveredServerRole r) => r != null ? r.rid : null;
        // TeamIconButton.RefreshIconButton usa CustomBfModel.ConstructPreviewingBattleBF (nivel EX del equipo, PreviewState.BattleBFExLevel); roles no EX = el propio.
        private RecoveredServerRole ShownB(RecoveredServerRole r) { RecoveredCustomRole c; return r != null && customs.TryGetValue(r.rid, out c) ? RecoveredExBf.Previewing(c, true) ?? r : r; }
        private static string RoleKey(RecoveredServerRole r) { return r.rid + (r.ex_level.HasValue ? "#ex" + r.ex_level.Value : ""); }

        public void Open()
        {
            if (IsOpen) return;
            try { OpenCore(); } catch (Exception e) { Debug.LogWarning("[BBPC.TeamEdit] Open fallo: " + e); Destroy_(); }
        }

        private void OpenCore()
        {
            var own = frontend.Account.ServerRoles; var profile = frontend.Account.ServerProfile;
            if (own == null || profile == null || profile.user == null) { Debug.LogWarning("[BBPC.TeamEdit] sin roles/perfil del servidor: no se abre"); return; }
            pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = PackMd5 });
            if (pack == null) { Debug.LogWarning("[BBPC.TeamEdit] " + RecoveredUiPacks.LastError); return; }
            // BFCoverComponent.qualityBgDict/qualityIconDict viven en sharedassets3 (no en el bundle lightdialog11): sprites 1k/2k/3k/s/u/ex* del mismo set que el panel de skins.
            var rs = Resources.Load<TextAsset>("RecoveredSkins606/skins"); rarityData = rs != null ? JsonUtility.FromJson<RecoveredUiData>(rs.text) : pack;
            var scene = Array.Find(pack.scenes, s => s.name == "BattleBFTeamEditDialog");
            if (scene == null) { Debug.LogWarning("[BBPC.TeamEdit] escena BattleBFTeamEditDialog ausente"); return; }
            // PrepareChangeSelectedRoles: slots = battle_bfs del perfil (vacio -> BF equipado en el primero).
            slots = new string[3];
            var u = profile.user;
            if (u.battle_bfs != null && u.battle_bfs.Length > 0) for (int i = 0; i < 3 && i < u.battle_bfs.Length; i++) slots[i] = u.battle_bfs[i] != null && !string.IsNullOrEmpty(u.battle_bfs[i].rid) ? u.battle_bfs[i].rid : null;
            else slots[0] = u.bf != null && !string.IsNullOrEmpty(u.bf.rid) ? u.bf.rid : null;
            original = (string[])slots.Clone(); active = 0; defaultRole = own.default_bf; previewRid = SlotRole(0);
            BuildList(own);
            var page = frontend.Navigation.Pages[MainPage.Versus];
            tree = RecoveredUiBuilder.Build(pack, scene, page.Root.transform, frontend.PortraitCamera);
            tree.Root.transform.SetAsLastSibling();
            // Los dos paneles son Canvas con RectTransform de tamano 0 (pantalla completa en el original): se estiran sobre el contenedor.
            foreach (var n in new[] { "MainEditPanel", "ButtonEditPanel" })
            {
                var go = tree.Find(n); if (go == null) continue;
                go.transform.SetParent(tree.Root.transform, false);
                if (go.TryGetComponent<Canvas>(out var cv)) { cv.overrideSorting = true; cv.sortingOrder = OrderOffset + (n == "MainEditPanel" ? 30 : 31); }
                var r = (RectTransform)go.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one; r.localPosition = new Vector3(r.localPosition.x, r.localPosition.y, 0);
            }
            var authored = tree.Find("BattleBFTeamEditDialog"); if (authored != null) authored.SetActive(false);
            foreach (var pair in tree.Objects)
            {
                var n = pair.Value.name; var go = pair.Value;
                if (n == "RoleDecorContainer" || n == "DecorativePanel") go.SetActive(false); // sin actor 3D de rol / decor
                if (n == "StateSetButtons") stateSet = go.transform;
                if (go.TryGetComponent<Button>(out var b)) b.interactable = false;
            }
            foreach (var go in tree.Objects.Values) if (go.name == "SortButton" && (go.transform.parent == null || go.transform.parent.name != "ShowBFQueue")) go.SetActive(false); // el de DecorativeMovePanel es de decoraciones
            sortText = null;
            foreach (var go in tree.Objects.Values) if (go.name == "SortButton" && go.activeSelf && go.TryGetComponent<Button>(out var sbt))
            {
                var tt = go.transform.Find("Text"); sortText = tt != null ? tt.GetComponent<Text>() : null;
                sbt.interactable = true; sbt.transition = Selectable.Transition.None; sbt.onClick.RemoveAllListeners();
                sbt.onClick.AddListener(() => { RecoveredSkinsScreen.RarityOrder = (RecoveredSkinsScreen.RarityOrder + 1) % 4; BuildList(frontend.Account.ServerRoles); Populate(); }); // <Start>b__6: RarityOrder = (RarityOrder+1)%4, texto, recarga la lista
            }
            var intro = tree.Find("IntroduceButton");
            if (intro != null && intro.TryGetComponent<Button>(out var ib)) { ib.interactable = true; ib.transition = Selectable.Transition.None; ib.onClick.RemoveAllListeners(); ib.onClick.AddListener(OpenHelp); } // DialogTool.CreateQueueDescriptionDialog
            WireButtons();
            { var exGo = tree.Find("EXStateButton"); exButton = exGo != null ? RecoveredExStateButton.Bind(exGo.transform, () => StartCoroutine(ChooseEx())) : null; } // BattleBFTeamEditDialog.levelShiftEXButton
            var thick = RecoveredUiBuilder.Asset<Font>(pack, "Font:chatlong-zrro3"); /* el original muestra Sort/Select con la fuente gruesa del boton Play (resources.assets_912); el prefab de este pack las referencia como CLASH (914) */
            foreach (var tx in tree.Root.GetComponentsInChildren<Text>(true)) if (tx.transform.parent != null && (tx.transform.parent.name == "SortButton" || tx.transform.parent.name == "SelectButton")) { /* fuente gruesa desactivada (reverificacion de fotos 04-05-35/04-05-39: "En uso"/"All" salen con minusculas, la fuente chatlong solo da mayusculas: EN USO / DEFAULT) */ Debug.Log("[BBPC.Fonts] TeamEdit " + tx.transform.parent.name + " font=" + (tx.font != null ? tx.font.name : "null") + " size=" + tx.fontSize + " style=" + tx.fontStyle); }
            BuildPreviewHost();
            Populate();
            { var h = new Dictionary<string, int>(); foreach (var r in list) { if (r == null) continue; string k = (r.rarity_v2.HasValue ? r.rarity_v2.Value.ToString() : "null") + "/r" + r.rarity; h[k] = h.TryGetValue(k, out var c) ? c + 1 : 1; } var sb = new System.Text.StringBuilder(); foreach (var kv in h) sb.Append(kv.Key).Append('=').Append(kv.Value).Append(' '); Debug.Log("[BBPC.TeamEdit] rarity_v2/rarity: " + sb); }
            Debug.Log("[BBPC.TeamEdit] abierto slots=" + string.Join(",", Array.ConvertAll(slots, s => s ?? "-")) + " roles=" + (list.Count - 1));
        }

        // OwnRolesManager.GetAniListByType(0, RarityOrder) (misma logica que RecoveredSkinsScreen.Ordered): modos 0-2 sin ocultos (arrange 2), 3 con ocultos; 1 = rareza desc, 2 = unlock_ts desc;
        // fijados (1) primero (por ts asc en modos 0/3), defecto siempre en el indice 0 (index != 0 -> null = "No BF").
        private void BuildList(RecoveredOwnRolesPayload own)
        {
            list = new List<RecoveredServerRole>(); roleState.Clear(); customs.Clear(); var seen = new HashSet<string>(); int mode = RecoveredSkinsScreen.RarityOrder;
            var rest = new List<TeamEntry>(); int n = 0;
            if (defaultRole != null) seen.Add(defaultRole.rid);
            if (own.bfs != null) foreach (var it in own.bfs)
            {
                if (it?.role == null || string.IsNullOrWhiteSpace(it.role.rid) || !seen.Add(it.role.rid)) continue;
                int st = it.arrange_state != null ? it.arrange_state.state : 0;
                if (st == 2 && mode != 3) continue;
                roleState[it.role.rid] = st; customs[it.role.rid] = it;
                rest.Add(new TeamEntry { Role = it.role, State = st, Ts = it.arrange_state != null ? it.arrange_state.ts : -1, Unlock = it.restriction != null ? it.restriction.unlock_ts : 0, Index = n++ });
            }
            if (mode == 1) rest.Sort((a, b) => { int c = RecoveredSkinsScreen.RarityKey(b.Role).CompareTo(RecoveredSkinsScreen.RarityKey(a.Role)); return c != 0 ? c : a.Index.CompareTo(b.Index); });
            else if (mode == 2) rest.Sort((a, b) => { int c = b.Unlock.CompareTo(a.Unlock); return c != 0 ? c : a.Index.CompareTo(b.Index); });
            var pinned = rest.FindAll(e => e.State == 1);
            if (mode == 0 || mode == 3) pinned.Sort((a, b) => { int c = a.Ts.CompareTo(b.Ts); return c != 0 ? c : a.Index.CompareTo(b.Index); });
            list.Add(defaultRole); foreach (var e in pinned) list.Add(e.Role); foreach (var e in rest) if (e.State != 1) list.Add(e.Role);
        }

        private sealed class TeamEntry { public RecoveredServerRole Role; public int State, Index; public long Ts, Unlock; }

        // Original: RoleDecorContainer escala 120 en BFClickButton; pies del actor ~15 px sobre "En uso" (captura 04-05-35): centro ~105 px canvas bajo el de NoBF.
        private static readonly Vector2 PreviewOffset = new Vector2(-5, -105);
        private readonly Dictionary<string, Sprite> packSprites = new Dictionary<string, Sprite>();
        private Sprite PackSprite(string name)
        {
            if (packSprites.TryGetValue(name, out var sp)) return sp;
            foreach (var a in pack.assets) if (a.type == "Sprite" && a.name == name) { sp = RecoveredUiBuilder.Asset<Sprite>(pack, a.id); break; }
            packSprites[name] = sp; return sp;
        }


        // StateSetButtons (PIN/HIDE) del Team: StateSetButtons.Refresh -> oculto para el BF por defecto/modelo nulo; HIDE no se ofrece si el rol esta en algun slot (RefreshSelected).
        private void RefreshSetButtons()
        {
            if (stateSet == null) return;
            bool ok = previewRid != null && (defaultRole == null || previewRid != defaultRole.rid) && roleState.ContainsKey(previewRid);
            stateSet.gameObject.SetActive(ok); if (!ok) return;
            int st = roleState[previewRid]; bool inTeam = false; for (int i = 0; i < 3; i++) if (SlotRole(i) == previewRid) inTeam = true;
            BindSet(stateSet.Find("TopButton"), 1, st, true, RecoveredLocalization.Text("order_top", "PIN"), RecoveredLocalization.Text("order_topped", "PINNED"));
            BindSet(stateSet.Find("HideButton"), 2, st, !inTeam, RecoveredLocalization.Text("order_hide", "HIDE"), RecoveredLocalization.Text("order_hidden", "HIDDEN"));
        }

        private void BindSet(Transform t, int target, int st, bool visible, string off, string on)
        {
            if (t == null) return; t.gameObject.SetActive(visible); if (!visible) return;
            var label = t.Find("Text"); if (label != null && label.TryGetComponent<Text>(out var tx)) tx.text = st == target ? on : off;
            // StateSetButtons.Refresh (0x28B731C): buttonIcons {topbutton01, topbutton02, hidebutton01, hidebutton02}, el segundo de cada par si el estado esta activo (sin chincheta); texto de PIN con offsetMin (15 | 40, 20).
            var icon = PackSprite((target == 1 ? "topbutton0" : "hidebutton0") + (st == target ? "2" : "1")); if (icon != null && t.TryGetComponent<Image>(out var im)) im.sprite = icon;
            if (target == 1 && label != null) ((RectTransform)label).offsetMin = new Vector2(st == target ? 15f : 40f, 20f);
            if (!t.TryGetComponent<Button>(out var b)) return;
            b.interactable = !arranging; b.onClick.RemoveAllListeners(); string rid = previewRid; int next = st == target ? 0 : target;
            b.onClick.AddListener(() => StartCoroutine(Arrange(rid, next)));
        }

        private IEnumerator Arrange(string rid, int state)
        {
            if (arranging) yield break; arranging = true; bool ok = false;
            if (RecoveredExBf.DryRun) { Debug.Log("[BBPC.TeamEdit] DRYRUN ArrangeRole rid=" + rid + " state=" + state + " (sin POST)"); ok = false; }
            else { Debug.Log("[BBPC.TeamEdit] POST role/action rid=" + rid + " state=" + state); yield return frontend.Services.ArrangeRole(rid, state, v => ok = v); }
            arranging = false;
            if (ok) BuildList(frontend.Account.ServerRoles);
            Populate();
        }

        private string SlotRole(int slot) => slots[slot] ?? (slot == 0 && defaultRole != null ? defaultRole.rid : null);

        private RecoveredServerRole Entry(int i) => i == 0 && active != 0 ? null : list[i];

        private void WireButtons()
        {
            string[] names = { "No1", "No2", "No3" };
            for (int i = 0; i < 3; i++)
            {
                var go = tree.Find(names[i]); if (go == null || !go.TryGetComponent<Button>(out var b)) continue;
                int k = i; b.interactable = true; b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => { if (active == k) return; /* TeamMemberButtonClicked 0x28AB5F4: memberType == actual -> return */ active = k; previewRid = SlotRole(k); Populate(); }); tabs[i] = b;
            }
            var closeGo = tree.Find("CloseButton");
            if (closeGo != null && closeGo.TryGetComponent<Button>(out var cb)) { cb.interactable = true; cb.transition = Selectable.Transition.None; cb.onClick.RemoveAllListeners(); cb.onClick.AddListener(Close); }
            // <Start>b__1 (async): "click_select_bf", SE_Select, VSTeamRolesManager.SetSelectingRole(slot activo, rol en preview); no cierra ni envia nada.
            var selGo = tree.Find("SelectButton");
            if (selGo != null && selGo.TryGetComponent<Button>(out var sb)) { sb.interactable = true; sb.transition = Selectable.Transition.None; sb.onClick.RemoveAllListeners(); sb.onClick.AddListener(() => { if (selImg != null && !selImg.enabled) return; slots[active] = previewRid; Populate(); }); }
            var sel = tree.Find("SelectButton"); if (sel != null) { selImg = sel.GetComponent<Image>(); var st = sel.transform.Find("Text"); selText = st != null ? st.GetComponent<Text>() : null; }
        }

        private void BuildPreviewHost()
        {
            var noGo = tree.Find("NoBF"); noBf = noGo != null ? noGo.transform : null; previewHost = noBf != null ? noBf.parent : null;
            if (previewHost == null) return;
            var go = new GameObject("BBPCTeamPreview", typeof(RectTransform), typeof(RawImage)); go.transform.SetParent(previewHost, false);
            var r = (RectTransform)go.transform; r.anchorMin = r.anchorMax = new Vector2(.5f, .5f); r.sizeDelta = new Vector2(420, 420); r.anchoredPosition = new Vector2(0, 5);
            coverPreview = go.GetComponent<RawImage>(); coverPreview.raycastTarget = false; coverPreview.enabled = false;
            skinPreview = RecoveredSkinPreview.Create(previewHost);
            // BFClickButton (mismo prefab que CustomBfPanel): tap en el BF = animacion aleatoria + clip bfClickSound de ui_config (RecoveredSkinPreview.Tap, igual que Skins).
            var clickGo = tree.Find("BFClickButton");
            if (clickGo != null && clickGo.TryGetComponent<Button>(out var clickBf)) { clickBf.interactable = true; clickBf.transition = Selectable.Transition.None; clickBf.onClick.RemoveAllListeners(); clickBf.onClick.AddListener(() => { if (skinPreview != null && skinPreview.Active) { Debug.Log("[BBPC.TeamEdit] bf click"); skinPreview.Tap(); } }); }
            else Debug.LogWarning("[BBPC.TeamEdit] BFClickButton no encontrado/sin Button");
            var content = tree.Find("IconScroll"); var cont = content != null ? content.transform.Find("Viewport/Container") : null; listContainer = cont;
            var bar = content != null ? content.transform.parent.Find("RoleCellSlider/Slider") : null;
            if (bar != null && content.TryGetComponent<ScrollRect>(out var listScroll)) bar.parent.gameObject.AddComponent<RoleCellSlider>().Init(listScroll, bar);
            if (cont != null) { var fit = cont.GetComponent<ContentSizeFitter>() ?? cont.gameObject.AddComponent<ContentSizeFitter>(); fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize; }
        }

        // Pages.MainRoom.RoleCellSlider (CustomSlider, TopToBottom): visible solo si la lista no cabe y se oculta 2 s despues del ultimo desplazamiento (hideTimer).
        private sealed class RoleCellSlider : MonoBehaviour
        {
            private ScrollRect scroll; private Slider slider; private float hide;
            public void Init(ScrollRect s, Transform bar)
            {
                scroll = s; slider = bar.GetComponent<Slider>() ?? bar.gameObject.AddComponent<Slider>();
                var handle = bar.Find("Handle Slide Area/Handle"); if (handle != null) { slider.handleRect = (RectTransform)handle; slider.targetGraphic = handle.GetComponent<Graphic>(); }
                slider.transition = Selectable.Transition.None; slider.direction = Slider.Direction.TopToBottom; slider.minValue = 0f; slider.maxValue = 1f;
                slider.onValueChanged.AddListener(v => { scroll.verticalNormalizedPosition = 1f - v; hide = 2f; });
                scroll.onValueChanged.AddListener(v => { bool fits = Fits(); slider.SetValueWithoutNotify(1f - v.y); slider.gameObject.SetActive(!fits); if (!fits) hide = 2f; });
                slider.gameObject.SetActive(false);
            }
            private bool Fits() => scroll.content == null || scroll.viewport == null || scroll.content.rect.height <= scroll.viewport.rect.height;
            private void LateUpdate() { if (hide <= 0f || slider == null) return; hide -= Time.deltaTime; if (hide <= 0f) slider.gameObject.SetActive(false); }
        }

        private void Populate()
        {
            foreach (var r in rows) if (r != null) { r.SetActive(false); Destroy(r); }
            rows.Clear();
            // BattleBFTeamEditDialog.TeamMemberButtonClicked: pestana activa = lightSprite (amarillo), resto darkSprite (cyan); No1/No3 usan A, No2 usa B.
            for (int i = 0; i < 3; i++) if (tabs[i] != null && tabs[i].targetGraphic is Image ti) { var ts = PackSprite(i == 1 ? (i == active ? "biaoqian2-xz" : "biaoqian2-wxz") : (i == active ? "biqoqian1-xz" : "biaoqian1-wxz")); if (ts != null) ti.sprite = ts; ti.color = Color.white; }
            var cellScene = Array.Find(pack.scenes, s => s.name == "TeamTripleCell");
            if (listContainer != null && cellScene != null)
                for (int start = 0; start < list.Count; start += 3)
                {
                    var t = RecoveredUiBuilder.Build(pack, cellScene, listContainer, frontend.PortraitCamera);
                    RecoveredUiBuilder.UseAuthoredLayoutRoot(t, "TeamTripleCell", listContainer); rows.Add(t.Root);
                    for (int s = 0; s < 3; s++)
                    {
                        var cell = t.Root.transform.Find("LayoutGroup/TeamIconButton" + (s + 1)); if (cell == null) continue;
                        int idx = start + s; if (idx >= list.Count) { cell.gameObject.SetActive(false); continue; }
                        BindCell(cell, idx);
                    }
                }
            if (listContainer != null) LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)listContainer);
            if (sortText != null) sortText.text = RecoveredSkinsScreen.RarityOrderText();
            RefreshPreview();
            RefreshChoice();
            RefreshSetButtons();
            RefreshExButton();
        }

        // EXStateButton.Refresh(ConstructPreviewingBattleBF(rol previsualizado).EXLevel) (BattleBFTeamEditDialog.RefreshAnimationList); oculto sin rol EX.
        private void RefreshExButton()
        {
            if (exButton == null) return;
            var r = previewRid != null ? list.Find(x => Rid(x) == previewRid) : null;
            exButton.Refresh(RecoveredExBf.IsFullEx(r) ? ShownB(r).ex_level : null);
        }

        // BattleBFTeamEditDialog.ShowEXBFChooseDialog(rid): dialogo type 1 -> POST role/preview type 1 -> UpdateTeamEXLevel; refresca lista, boton y actor.
        private IEnumerator ChooseEx()
        {
            if (choosingEx || saving || tree == null || previewRid == null) yield break;
            choosingEx = true; int? lv = null;
            try { yield return RecoveredExBf.Choose(frontend, tree.Root.transform.parent, previewRid, 1, v => lv = v); }
            finally { choosingEx = false; }
            if (tree == null) yield break;
            if (lv.HasValue) Populate();
        }

        // RefreshAnimationList (0x28ACAF4): rol previsualizado ya en alguno de los 3 slots (FindIndex sobre previewRoleKeys) -> "Inuse_bf" y choiceImage oculta (no se puede elegir dos veces); si no "Choose_bf".
        private void RefreshChoice()
        {
            bool inUse = false; if (previewRid != null) { for (int i = 0; i < 3; i++) if (SlotRole(i) == previewRid) inUse = true; } else for (int i = 1; i < 3; i++) if (slots[i] == null) inUse = true; // modelo nulo (No BF) ya esta en un slot vacio -> En uso (capturas 05-39/05-41)
            if (selText != null) selText.text = RecoveredLocalization.Text(inUse ? "Inuse_bf" : "Choose_bf", inUse ? "In use" : "Choose");
            if (selImg != null) selImg.enabled = !inUse;
        }

        private void BindCell(Transform cell, int idx)
        {
            var role = Entry(idx); bool empty = role == null; string rid = Rid(role); var shown = empty ? null : ShownB(role);
            foreach (var h in new[] { "NewImage", "RoleChallenge", "UpgradeIcon", "Upgrade", "MAX" }) { var x = cell.Find(h); if (x == null) x = cell.Find("BFCover/" + h); if (x != null) x.gameObject.SetActive(false); }
            bool isDefault = !empty && defaultRole != null && rid == defaultRole.rid;
            // StateIconImage: topicon (pin) / hideicon (oculto, solo visible en orden "All") como en el panel de skins.
            var stIcon = cell.Find("StateIconImage") ?? cell.Find("BFCover/StateIconImage");
            if (stIcon != null) { int stv = 0; if (!empty && rid != null) roleState.TryGetValue(rid, out stv); var ss = stv == 1 ? RecoveredRarity.Find(rarityData, "topicon") : stv == 2 ? RecoveredRarity.Find(rarityData, "hideicon") : null; stIcon.gameObject.SetActive(ss != null); if (ss != null && stIcon.TryGetComponent<Image>(out var sim)) sim.sprite = ss; }
            // TeamIconButton: BfNameText = bf_initial_role para el BF por defecto (si no, el titulo); DefaultText ("No BF") solo con modelo nulo.
            var nameT = cell.Find("BfNameText"); if (nameT != null) { nameT.gameObject.SetActive(!empty); if (!empty && nameT.TryGetComponent<Text>(out var nt)) nt.text = isDefault ? RecoveredLocalization.Text("bf_initial_role", nt.text) : (shown.title ?? shown.rid); }
            var def = cell.Find("DefaultText"); if (def != null) def.gameObject.SetActive(empty);
            var cover = cell.Find("BFCover"); var icon = cell.Find("BFCover/BFIcon"); var ri = cell.Find("BFCover/RarityIcon");
            if (cover != null) cover.gameObject.SetActive(!empty); /* No BF: el original no pinta BFCover (rect blanco) */
            if (empty) { if (cover != null && cover.TryGetComponent<Image>(out var coverBg)) coverBg.enabled = false; /* No BF: sin rect blanco de rareza */ if (icon != null) icon.gameObject.SetActive(false); if (ri != null) ri.gameObject.SetActive(false); }
            else
            {
                if (cover != null && cover.TryGetComponent<Image>(out var coverOn)) coverOn.enabled = true;
                RecoveredRarity.Apply(rarityData, cover != null ? cover.GetComponent<Image>() : null, ri != null ? ri.GetComponent<Image>() : null, shown);
                if (icon != null && icon.TryGetComponent<RawImage>(out var raw) && shown.icon != null)
                { icon.gameObject.SetActive(true); RecoveredVisibleBind.Defer(icon.gameObject, covers, shown.icon, raw, new Vector2(260f, 230f)); /* TeamIconButton: UpdateRole(260,230) */ }
            }
            if (empty) foreach (var g in cell.GetComponentsInChildren<Graphic>(true)) Debug.Log("[BBPC.TeamEdit] NoBF graf " + g.transform.name + " (" + g.GetType().Name + ") en=" + g.enabled + " act=" + g.gameObject.activeInHierarchy + " sprite=" + (g is Image gi && gi.sprite != null ? gi.sprite.name : "-") + " col=" + g.color + " rect=" + ((RectTransform)g.transform).rect.size);
            int pos = -1; for (int i = 0; i < 3; i++) if (!empty && SlotRole(i) == rid) { pos = i; break; } else if (empty && i != 0 && slots[i] == null && i == active) { pos = i; break; }
            var num = cell.Find("NumberImage"); if (num != null) { num.gameObject.SetActive(pos >= 0); var nl = num.Find("Text"); if (nl == null) nl = cell.Find("Text"); if (nl != null && nl.TryGetComponent<Text>(out var t)) t.text = "No." + (pos + 1); }
            // TeamIconButton.RefreshIconButton: SelectImage = rol en el slot activo (indice en previewRoleKeys == miembro activo); el marco de preseleccion (sprites[1]) = rol previsualizado.
            var select = cell.Find("SelectImage"); if (select != null) select.gameObject.SetActive(pos == active);
            bool previewed = empty ? previewRid == null : previewRid == rid;
            if (cell.TryGetComponent<Image>(out var frame)) { var fs = PackSprite(previewed ? "xuanzhongdi" : "bfd"); if (fs != null) frame.sprite = fs; /* TeamIconButton.sprites = [bfd, xuanzhongdi, bukexuandi] del propio bundle (sin hueco blanco) */ }
            if (cell.TryGetComponent<Button>(out var button))
            {
                button.interactable = true; button.transition = Selectable.Transition.None; button.onClick.RemoveAllListeners();
                string value = rid; button.onClick.AddListener(() => { if (previewRid == value) return; /* SelectRole 0x28AC89C: mismo rol -> return */ previewRid = value; Populate(); }); // SelectRole: solo preview (RefreshAnimationList + ShowRoleObject)
            }
        }

        private void RefreshPreview()
        {
            string rid = previewRid; var role = rid != null ? list.Find(r => Rid(r) == rid) : null; var shownP = ShownB(role); string pkey = shownP != null ? "bf-" + RoleKey(shownP) : null;
            bool animated = false;
            if (skinPreview != null)
            {
                if (role != null && defaultRole != null && role.rid == defaultRole.rid && Environment.GetEnvironmentVariable("BBPC_FORCE_DYNAMIC_ROLE") == null)
                {
                    var canvas = previewHost.GetComponentInParent<Canvas>(); var root = (canvas != null ? canvas.rootCanvas.transform : null) as RectTransform;
                    var size = root != null ? root.rect.size : new Vector2(1080, 1920);
                    animated = skinPreview.Show("bf-default", RecoveredSkinPreview.DefaultBfBundle, "BF_Default", new Vector2(size.x * .20f, size.y * .12f), PreviewOffset);
                }
                if (!animated && role != null && (Environment.GetEnvironmentVariable("BBPC_FORCE_DYNAMIC_ROLE") != null || (role.rid != "__DEFAULT_BF__" && !(defaultRole != null && role.rid == defaultRole.rid))))
                {
                    var canvas = previewHost.GetComponentInParent<Canvas>(); var root = (canvas != null ? canvas.rootCanvas.transform : null) as RectTransform;
                    var size = root != null ? root.rect.size : new Vector2(1080, 1920);
                    var sp = frontend.Splash != null ? frontend.Splash.Find("LoadingIndicator") : null; var cover = coverPreview; string myRid = role.rid;
                    // Misma caja y posicion que el Default; portada estatica hasta que el rol (bundle bajo demanda) este listo.
                    skinPreview.LoadRole(pkey, role.rid, shownP.animation, false, new Vector2(size.x * .20f, size.y * .12f), PreviewOffset, sp != null ? sp.transform : null,
                        ok => { if (cover == null || previewRid != myRid) return; if (ok) cover.enabled = false; else { var bd = cover.GetComponent<RecoveredCoverBinding>() ?? cover.gameObject.AddComponent<RecoveredCoverBinding>(); bd.Bind(covers, shownP.icon, cover, null, true, true); } });
                }
                else if (!animated) skinPreview.Hide();
            }
            if (noBf != null) noBf.gameObject.SetActive(role == null);
            if (coverPreview != null)
            {
                coverPreview.enabled = false;
                if (!animated && role != null && shownP.icon != null && !(skinPreview != null && ((skinPreview.Active && skinPreview.Key == pkey) || skinPreview.IsLoading(pkey))))
                { var binding = coverPreview.GetComponent<RecoveredCoverBinding>() ?? coverPreview.gameObject.AddComponent<RecoveredCoverBinding>(); binding.Bind(covers, shownP.icon, coverPreview, null, true, true); }
                else if (coverPreview.TryGetComponent<RecoveredCoverBinding>(out var cb0)) cb0.Bind(covers, null, coverPreview, null, true, true);
            }
        }

        // QueueDescriptionDialog (prefab del bundle lightdialog12 -> UiPackWorker): Start pone descriptionText = battle_team_explain_a + " " + battle_team_explain_b; titulo = battle_team_explain.
        // Las tres BFCover traen el BFIcon (RawImage) sin textura en el prefab: se rellenan con el icono del BF por defecto (como en la captura original).
        private void OpenHelp()
        {
            Debug.Log("[BBPC.TeamEdit] OpenHelp");
            if (help != null || tree == null) return;
            try
            {
                var hp = RecoveredUiPacks.Load(new RemoteSongFile { md5 = "bc8121867d8c438e9e68f6a2b4922cce" });
                var scene = hp != null ? Array.Find(hp.scenes, s => s.name == "QueueDescriptionDialog") : null;
                if (scene == null) { Debug.LogWarning("[BBPC.TeamEdit] QueueDescriptionDialog: " + RecoveredUiPacks.LastError); return; }
                var t = RecoveredUiBuilder.Build(hp, scene, tree.Root.transform.parent, frontend.PortraitCamera); help = t.Root; help.transform.SetAsLastSibling(); Debug.Log("[BBPC.TeamEdit] ayuda abierta objetos=" + t.Objects.Count);
                // Igual que SeasonDialog/RecordDialog: la raiz authored (Canvas de tamano 0) se reparenta al contenedor y se estira.
                var dlg = t.Find("QueueDescriptionDialog") ?? help; dlg.SetActive(true);
                if (dlg != help) dlg.transform.SetParent(help.transform, false);
                var cv = dlg.GetComponent<Canvas>() ?? dlg.AddComponent<Canvas>(); cv.overrideSorting = true; cv.sortingOrder = OrderOffset + 40; if (dlg.GetComponent<GraphicRaycaster>() == null) dlg.AddComponent<GraphicRaycaster>();
                var rt = (RectTransform)dlg.transform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; rt.localScale = Vector3.one; rt.localPosition = new Vector3(rt.localPosition.x, rt.localPosition.y, 0);
                var hrt = (RectTransform)help.transform; hrt.anchorMin = Vector2.zero; hrt.anchorMax = Vector2.one; hrt.offsetMin = hrt.offsetMax = Vector2.zero; hrt.localScale = Vector3.one;
                foreach (var cg in help.GetComponentsInChildren<CanvasGroup>(true)) Debug.Log("[BBPC.TeamEdit] ayuda CG " + cg.name + " a=" + cg.alpha + " act=" + cg.gameObject.activeInHierarchy);
                Debug.Log("[BBPC.TeamEdit] ayuda dlg=" + dlg.name + " act=" + dlg.activeInHierarchy + " rect=" + rt.rect + " scale=" + rt.lossyScale + " canvasMode=" + cv.renderMode + " cam=" + (cv.worldCamera != null) + " rootAct=" + help.activeInHierarchy);
                var title = t.Find("TitleText"); if (title != null && title.TryGetComponent<Text>(out var tt)) tt.text = RecoveredLocalization.Text("battle_team_explain", tt.text);
                var desc = t.Find("DescriptionText"); if (desc != null && desc.TryGetComponent<Text>(out var dt)) dt.text = RecoveredLocalization.Text("battle_team_explain_a", "").TrimEnd() + "\n" + RecoveredLocalization.Text("battle_team_explain_b", "").TrimStart(); /* el original (4 lineas) rompe tras "Online Battle"; el i18n extraido no trae el salto */
                if (desc != null && desc.TryGetComponent<Text>(out var dt2)) Debug.Log("[BBPC.TeamEdit] ayuda desc rect=" + ((RectTransform)desc.transform).rect.size + " font=" + (dt2.font != null ? dt2.font.name : "-") + " size=" + dt2.fontSize + " best=" + dt2.resizeTextForBestFit + " hov=" + dt2.horizontalOverflow);
                foreach (var pair in t.Objects) if (pair.Value.name == "BFIcon" && pair.Value.TryGetComponent<RawImage>(out var raw) && defaultRole != null && defaultRole.icon != null)
                { var binding = raw.GetComponent<RecoveredCoverBinding>() ?? raw.gameObject.AddComponent<RecoveredCoverBinding>(); binding.useAuthoredBox = true; binding.Bind(covers, defaultRole.icon, raw, null, false, true); } // BFIcon del prefab: 256x245 en (1,8, 30), mas grande que el marco
                var close = t.Find("CloseButton");
                if (close != null && close.TryGetComponent<Button>(out var cb)) { cb.interactable = true; cb.transition = Selectable.Transition.None; cb.onClick.RemoveAllListeners(); cb.onClick.AddListener(() => { Destroy(help); help = null; }); }
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.TeamEdit] ayuda: " + e.Message); if (help != null) Destroy(help); help = null; }
        }

        private bool Changed() { for (int i = 0; i < 3; i++) if (slots[i] != original[i]) return true; return false; }

        // BattleBFTeamEditDialog.Close: NeedUpdate -> UpdateSelectingBFToSelected (POST) -> cierra.
        private void Close()
        {
            if (saving || tree == null) return;
            if (!Changed()) { Destroy_(); return; }
            StartCoroutine(Save());
        }

        // Decors equipados por slot: battle_bfs del perfil con el mismo rid; si no, el rol propio (decor_info).
        private RecoveredServerRole[] DecorSources()
        {
            var r = new RecoveredServerRole[3]; var bfs = frontend.Account.ServerProfile.user.battle_bfs;
            for (int i = 0; i < 3; i++)
            {
                if (slots[i] == null) continue;
                if (bfs != null) foreach (var b in bfs) if (b != null && b.rid == slots[i] && b.decor_info != null) r[i] = b;
                if (r[i] == null) r[i] = list.Find(x => Rid(x) == slots[i]);
            }
            return r;
        }

        private IEnumerator Save()
        {
            saving = true;
            try { wheel = RecoveredClaimLoading.Begin(tree.Root.transform, frontend.PortraitCamera); } catch (Exception e) { Debug.LogWarning("[BBPC.TeamEdit] rueda: " + e.Message); }
            var exLevels = new int?[3];
            exLevels = RecoveredExBf.BattleLevels(frontend.Account.ServerRoles, slots); // GetSelectedExLevels: ex_level del rol de batalla previsualizado (preview.battle_bf_ex_lv), no el del rol base
            RecoveredBattleTeamOperation op = null; bool ok = false;
            try { op = new RecoveredBattleTeamOperation(slots, exLevels, DecorSources()); } catch (Exception e) { Debug.LogWarning("[BBPC.TeamEdit] " + e.Message); }
            if (op != null)
            {
                Debug.Log("[BBPC.TeamEdit] POST /beatmusic/role/config body=" + op.Json);
                if ((RecoveredExBf.DryRun)) { Debug.Log("[BBPC.TeamEdit] DRYRUN no se envia; body=" + op.Json); { var nb = new RecoveredServerRole[3]; for (int i = 0; i < 3; i++) nb[i] = slots[i] != null ? list.Find(x => Rid(x) == slots[i]) : null; frontend.Account.ServerProfile.user.battle_bfs = nb; } if (wheel != null) { wheel.Dispose(); wheel = null; } saving = false; Destroy_(); yield break; }
                IEnumerator run = null; try { run = frontend.Services.ChangeBattleTeam(op, v => ok = v); } catch (Exception e) { Debug.LogWarning("[BBPC.TeamEdit] " + e.Message); }
                if (run != null) yield return StartCoroutine(Guard(run));
            }
            Debug.Log("[BBPC.TeamEdit] guardado=" + ok + (ok ? "" : " estado=" + frontend.Services.Status));
            if (wheel != null) { wheel.Dispose(); wheel = null; }
            saving = false;
            // BattleBFTeamEditDialog.Close: fallo -> DialogTool.CreateErrorDialog(I18N "loading_fail_retry", "tips", "ok", dialog => dialog.Dismiss()); el dialogo de equipo sigue abierto.
            if (!ok) { RecoveredErrorDialog.Show(frontend, tree.Root.transform.parent, "loading_fail_retry", "Server is busy. Load failed.Tap to retry"); yield break; }
            Destroy_();
        }

        private IEnumerator Guard(IEnumerator inner)
        {
            while (true) { object cur; try { if (!inner.MoveNext()) yield break; cur = inner.Current; } catch (Exception e) { Debug.LogWarning("[BBPC.TeamEdit] " + e.Message); yield break; } yield return cur; }
        }

        private void Destroy_()
        {
            if (skinPreview != null) skinPreview.Hide();
            if (help != null) { Destroy(help); help = null; }
            if (tree != null && tree.Root != null) { tree.Root.SetActive(false); Destroy(tree.Root); }
            tree = null; rows.Clear();
        }

        private void OnDestroy() { if (wheel != null) wheel.Dispose(); }
    }
}
