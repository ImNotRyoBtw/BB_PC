using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Original Character page (CustomBfPanel, built by RecoveredNavigation from Recovered606/navigation) filled with the
    // original TripleCell rows (RecoveredSkins606/skins.json) bound to the OWN account roles (GET role/own list).
    // Equip is the already-validated RecoveredServiceClient.ChangeRoleEquip (POST role/config); nothing is spent.
    // Pending: animated BF preview (needs the character animation bundles; a static cover is shown), sort/filter,
    // gamepad list, role decor panel, EX style, Get More, role challenge.
    public sealed class RecoveredSkinsScreen : MonoBehaviour
    {
        private RecoveredFrontend frontend;
        private RecoveredUiData cells;
        private RecoveredUiTree page;
        private Transform container, selectButton, previewHost, sortButton, pinButton, hideButton, decorButtons;
        // OwnRolesHelper.RarityOrder (Ghidra): 0 default, 1 by rarity, 2 by time, 3 all (hidden included); the button cycles (mode + 1) % 4.
        private static int sortMode { get { return PlayerPrefs.GetInt("OwnRolesManager.Sort.Use.Rarity", 0); } set { PlayerPrefs.SetInt("OwnRolesManager.Sort.Use.Rarity", value); } } /* PlayerPrefNormalInt de OwnRolesHelper (.cctor 0x28828DC), persistente; */ /* OwnRolesHelper.RarityOrder: estatico, compartido con Edit Team */ public static int RarityOrder { get { return sortMode; } set { sortMode = value; } } public static string RarityOrderText() { return RecoveredLocalization.Text(SortKeys[sortMode], SortFallback[sortMode]); } private static readonly string[] SortKeys = { "order_by_default", "order_by_rarity", "order_by_time", "order_by_all" };
        private static readonly string[] SortFallback = { "Default", "By Rarity", "By Time", "All" };
        private RawImage preview;
        private RecoveredSkinPreview skinPreview;
        private RecoveredRevivePreview revivePreview;
        private Transform getMoreButton, nameZone, introButton;
        private RecoveredCoverCache covers;
        private Text statusLabel;
        private RecoveredExStateButton exButton; // CustomBfPanel.levelShiftEXButton (EXStateButton)
        private bool open, busy;
        private RecoveredProfileFlag flag = RecoveredProfileFlag.BF;
        private string previewRid;
        private readonly List<GameObject> spawned = new List<GameObject>();
        private readonly Dictionary<RecoveredProfileFlag, Button> tabs = new Dictionary<RecoveredProfileFlag, Button>();
        private RecoveredServiceClient Services => frontend.Services;

        public void Initialize(RecoveredFrontend host)
        {
            frontend = host;
            var source = Resources.Load<TextAsset>("RecoveredSkins606/skins");
            if (source == null) throw new InvalidOperationException("Original skin cell prefabs unavailable");
            cells = JsonUtility.FromJson<RecoveredUiData>(source.text);
            if (cells.sourceVersion != "6.0.6") throw new InvalidOperationException("Wrong skin prefab version");
            page = frontend.Navigation.Pages[MainPage.Character];
            var panel = page.Find("CustomBfPanel"); if (panel == null) throw new InvalidOperationException("CustomBfPanel missing");
            container = panel.transform.Find("MainPanel/IconScroll/Viewport/Container");
            selectButton = panel.transform.Find("MainPanel/ShowBF/SelectButton");
            previewHost = panel.transform.Find("MainPanel/ShowBF/BfImageButton");
            if (container == null || selectButton == null || previewHost == null) throw new InvalidOperationException("Skins slots missing");
            // Rows are plain layout children: the scroll content must follow them.
            var fitter = container.GetComponent<ContentSizeFitter>() ?? container.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            covers = frontend.GetComponent<RecoveredCoverCache>() ?? frontend.gameObject.AddComponent<RecoveredCoverCache>();
            var death = previewHost.Find("BfDeath"); if (death != null) death.gameObject.SetActive(false);
            // BfDeath (512x512, scale .7) hosts the bf_death prefab of the Revive role (CDN android_0609_death_eliteoctoling for the default one).
            revivePreview = RecoveredRevivePreview.Create(death != null ? death : previewHost);
            var previewGo = new GameObject("BBPCPreview", typeof(RectTransform), typeof(RawImage));
            previewGo.transform.SetParent(previewHost, false); previewGo.transform.SetAsFirstSibling();
            var pr = (RectTransform)previewGo.transform; pr.anchorMin = pr.anchorMax = new Vector2(.5f, .5f); pr.sizeDelta = new Vector2(210, 210); pr.anchoredPosition = Vector2.zero;
            preview = previewGo.GetComponent<RawImage>(); preview.enabled = false; preview.raycastTarget = false;
            // Animated preview (CharacterPresenter) + tap on the character (CustomBfPanel clickBf).
            skinPreview = RecoveredSkinPreview.Create(previewHost);
            if (previewHost.TryGetComponent<Button>(out var clickBf)) { clickBf.interactable = true; clickBf.transition = Selectable.Transition.None; clickBf.onClick.RemoveAllListeners(); clickBf.onClick.AddListener(() => { if ((flag == RecoveredProfileFlag.BF || flag == RecoveredProfileFlag.GF) && skinPreview.Active) skinPreview.Tap(); else if (flag == RecoveredProfileFlag.Revive && revivePreview.Active) revivePreview.Tap(); }); }
            else Debug.LogWarning("[BBPC.Skins] BfImageButton sin Button: el toque al personaje no está disponible.");
            getMoreButton = panel.transform.Find("MainPanel/GetMoreButton");
            if (getMoreButton != null && getMoreButton.TryGetComponent<Button>(out var gmb)) { gmb.interactable = true; gmb.onClick.RemoveAllListeners(); gmb.onClick.AddListener(() => frontend.Navigation.Select(MainPage.Shop)); }
            // CustomBfPanel: introduceButton "?" -> DialogTool.CreateDialog (titulo percentage_notify, mensaje bf_/gf_/bf_revive_introduction segun AniTypes, alineado a la izquierda).
            // GamePadListButton.Start 0x2852AFC: onClick -> RequestAndShowGamePadList (GetInfoAsync + GamePadListDialog).
            var gamePadButton = panel.transform.Find("MainPanel/ShowBF/GamePadButton");
            if (gamePadButton != null && gamePadButton.TryGetComponent<Button>(out var gpb)) { gpb.interactable = true; gpb.onClick.RemoveAllListeners(); gpb.onClick.AddListener(() => RecoveredGamePadDialog.Open(frontend)); }
            RecoveredGamePadUnlocked.BindRedDot(gamePadButton); // GamePadListButton.redDot <- GamePadAppearanceManager.hasRedDot
            introButton = panel.transform.Find("MainPanel/IntroduceButton");
            if (introButton != null && introButton.TryGetComponent<Button>(out var ib)) { ib.interactable = true; ib.onClick.RemoveAllListeners(); ib.onClick.AddListener(OpenIntro); }
            // UserNameZone: NameBoxComponent (nombre + marco equipado) + ChangeNameButton (activado en Start, b__50_0 = ChooseChange/ChangeName).
            nameZone = panel.transform.Find("MainPanel/ShowBF/UserNameZone");
            var changeName = nameZone != null ? nameZone.Find("ChangeNameButton") : null;
            if (changeName != null) { changeName.gameObject.SetActive(true); if (changeName.TryGetComponent<Button>(out var cnb)) { cnb.interactable = true; cnb.onClick.RemoveAllListeners(); cnb.onClick.AddListener(() => StartCoroutine(RecoveredRenameDialog.OpenChange(frontend, RefreshNameZone))); } }
            sortButton = panel.transform.Find("MainPanel/ShowBF/SortButton");
            decorButtons = panel.transform.Find("DecorativePanel/DecorButtons"); // CustomBfPanel.decorButtons (0x160): Top/Left/Right "+" (hijos 0/1/2)
            decorPanel = RecoveredDecorPanel.Create(frontend, panel.transform.Find("DecorativePanel"), covers, RefreshDecorPreview, RefreshDecorPreview, EquipDecor);
            pinButton = panel.transform.Find("MainPanel/ShowBF/StateSetButtons/TopButton");
            hideButton = panel.transform.Find("MainPanel/ShowBF/StateSetButtons/HideButton");
            if (sortButton != null && sortButton.TryGetComponent<Button>(out var sb)) { sb.interactable = true; sb.onClick.RemoveAllListeners(); sb.onClick.AddListener(() => { sortMode = (sortMode + 1) % SortKeys.Length; Populate(); }); }
            foreach (var tx in panel.GetComponentsInChildren<Text>(true)) if (tx.transform.parent != null && (tx.transform.parent.name == "SortButton" || tx.transform.parent.name == "SelectButton" || tx.transform.parent.name.Contains("Play") || tx.transform.parent.name == "HideButton")) Debug.Log("[BBPC.Fonts] Skins " + tx.transform.parent.name + " font=" + (tx.font != null ? tx.font.name : "null") + " size=" + tx.fontSize + " style=" + tx.fontStyle);
            // CustomBfPanel.levelShiftEXButton: Start -> EXStateButton.AddListener(b__9 = ShowEXBFChooseDialog(curRid)); oculto salvo rol EX previsualizado (PlaySelected / OnSelectButtonClick) y en GF/Revive.
            foreach (var tr in panel.GetComponentsInChildren<Transform>(true)) if (tr.name == "EXStateButton") { exButton = RecoveredExStateButton.Bind(tr, () => StartCoroutine(ChooseEx())); break; }
            var tabRoot = panel.transform.Find("MainPanel/ShowBF/ListButtons/GameObject");
            if (tabRoot != null)
            {
                BindTab(tabRoot.Find("RoleButton"), RecoveredProfileFlag.BF);
                BindTab(tabRoot.Find("GfButton"), RecoveredProfileFlag.GF);
                BindTab(tabRoot.Find("ReviveButton"), RecoveredProfileFlag.Revive);
            }
            var labelGo = new GameObject("SkinsStatus", typeof(RectTransform), typeof(Text));
            labelGo.transform.SetParent(page.Root.transform, false);
            var lr = (RectTransform)labelGo.transform; lr.anchorMin = new Vector2(0, 0); lr.anchorMax = new Vector2(1, 0); lr.pivot = new Vector2(.5f, 0);
            lr.sizeDelta = new Vector2(-32, 70); lr.anchoredPosition = new Vector2(0, 170);
            statusLabel = labelGo.GetComponent<Text>(); statusLabel.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            statusLabel.fontSize = 24; statusLabel.alignment = TextAnchor.LowerCenter; statusLabel.color = Color.yellow; statusLabel.raycastTarget = false;
            labelGo.transform.SetAsLastSibling();
        }

        private void OpenIntro()
        {
            string key = flag == RecoveredProfileFlag.BF ? "bf_introduction" : flag == RecoveredProfileFlag.GF ? "gf_introduction" : "bf_revive_introduction";
            Debug.Log("[BBPC.Skins] ? -> " + key);
            RecoveredRenameDialog.Info(frontend, RecoveredLocalization.Text("percentage_notify", "Instruction"), RecoveredLocalization.Text(key, ""), true);
        }

        // NameBoxComponent.SetContentWithUserProfileEnable: nombre del perfil + marco equipado (name_box.fore_box); sin rango, clan ni emoji.
        private void RefreshNameZone()
        {
            if (nameZone == null) return;
            var box = nameZone.Find("NameBoxComponent"); if (box == null) return;
            var user = frontend.Account.ServerProfile != null ? frontend.Account.ServerProfile.user : null;
            // guildDisplayType=1 (Inside) en UserNameZone/NameBoxComponent (data.unity3d sharedassets3).
            RecoveredFrontend.ApplyProfileName(page, frontend.Account.Profile != null ? frontend.Account.Profile.screen_name : "", user != null ? user.name_box : null, covers, user != null && user.guild != null ? user.guild.guild_name : null, true);
        }

        private void BindTab(Transform t, RecoveredProfileFlag target)
        {
            if (t == null || !t.TryGetComponent<Button>(out var b)) return;
            tabs[target] = b; b.interactable = true; b.onClick.RemoveAllListeners();
            b.onClick.AddListener(() => { flag = target; previewRid = null; Populate(); });
        }

        private float tipUntil;
        private void Update() { if (tipUntil > 0 && Time.unscaledTime > tipUntil) { tipUntil = 0; if (statusLabel != null) statusLabel.text = ""; } }
        private void Say(string message)
        {
            Debug.Log("[BBPC.Skins] " + message);
            if (statusLabel != null) statusLabel.text = message ?? "";
        }

        public void SetOpen(bool value)
        {
            open = value;
            if (value) StartCoroutine(Open());
        }

        public void Refresh() { if (open && !busy) Populate(); }

        // JumpToRoleEventArgs (BusEvent 0x69, JumpToBfDialog.OnClick 0x28D718C): pestana BF con la skin seleccionada (preview) y la lista desplazada a su fila.
        private string jumpRid;
        public void JumpToRole(string rid) { if (string.IsNullOrEmpty(rid)) return; flag = RecoveredProfileFlag.BF; previewRid = rid; jumpRid = rid; }

        private IEnumerator Open()
        {
            if (busy) yield break;
            busy = true;
            try
            {
                if (!Services.OwnRolesVerified && Services.Identity.HasPair && Services.TimeSynced && !RecoveredStorage.Isolated)
                {
                    Say("Skins: consultando tus personajes…");
                    yield return Services.RefreshOwnRoles(v => { });
                }
            }
            finally { busy = false; }
            Populate();
        }

        private void Clear()
        {
            foreach (var go in spawned) if (go != null) { go.SetActive(false); Destroy(go); }
            spawned.Clear();
        }

        private sealed class Entry { public RecoveredCustomRole Custom; public RecoveredServerRole Role; public int State; public long Ts; public bool HasTs; public long UnlockTs; public int Index; public bool Default; }

        // arrange_state: 1 pinned, 2 hidden, 0 normal (role/own). The default role carries none.
        private List<Entry> Roles()
        {
            var list = new List<Entry>(); var seen = new HashSet<string>();
            var own = frontend.Account.ServerRoles; if (own == null) return list;
            var defaultRole = flag == RecoveredProfileFlag.BF ? own.default_bf : flag == RecoveredProfileFlag.GF ? own.default_gf : own.default_revive;
            var roles = flag == RecoveredProfileFlag.BF ? own.bfs : flag == RecoveredProfileFlag.GF ? own.gfs : own.revives;
            int i = 0;
            if (defaultRole != null && !string.IsNullOrWhiteSpace(defaultRole.rid) && seen.Add(defaultRole.rid)) list.Add(new Entry { Role = defaultRole, Index = i++, Default = true });
            if (roles != null) foreach (var item in roles) if (item?.role != null && !string.IsNullOrWhiteSpace(item.role.rid) && seen.Add(item.role.rid))
                list.Add(new Entry { Custom = item, Role = item.role, State = item.arrange_state != null ? item.arrange_state.state : 0, Ts = item.arrange_state != null ? item.arrange_state.ts : 0, HasTs = item.arrange_state != null, UnlockTs = item.restriction != null ? item.restriction.unlock_ts : 0, Index = i++ });
            if (RecoveredRoleDecors.SimOn && flag == RecoveredProfileFlag.BF && seen.Add(RecoveredRoleDecors.SimOwnBf().rid)) list.Add(new Entry { Role = RecoveredRoleDecors.SimOwnBf(), Index = i++ }); // solo pruebas
            return list;
        }

        // OwnRolesManager.GetOwnBfs / DealTopRoleState (Ghidra): modes 0/1/2 drop hidden roles (state 2), mode 3 keeps them. Mode 1 = stable descending rarity key
        // (ex_level + 100 for EX, else rarity_v2 < 100 as is, else 30; no rarity_v2 = lowest), mode 2 = descending restriction.unlock_ts, 0 and 3 keep the saved order.
        // Then pinned roles (state 1) come first - ordered by arrange_state.ts ascending (missing = -1) only in modes 0 and 3 - followed by the rest.
        // The default role is always inserted at index 0.
        public static int RarityKey(RecoveredServerRole r)
        {
            if (r.ex_level.HasValue) return r.ex_level.Value + 100;
            if (!r.rarity_v2.HasValue) return -1;
            return r.rarity_v2.Value < 100 ? r.rarity_v2.Value : 30;
        }

        // IconButton.RefreshIconButton / CustomBfPanel usan CustomBfModel.ConstructPreviewingBF: el rol del nivel EX elegido (portada, animacion, ex_level); el resto de roles = el propio.
        private RecoveredServerRole Shown(Entry e) { return e == null ? null : flag == RecoveredProfileFlag.BF && e.Custom != null ? RecoveredExBf.Previewing(e.Custom, false) ?? e.Role : e.Role; }
        private static string RoleKey(RecoveredServerRole r) { return r.rid + (r.ex_level.HasValue ? "#ex" + r.ex_level.Value : ""); } // un bundle de animacion distinto por nivel EX

        private List<Entry> Ordered(List<Entry> all)
        {
            var result = new List<Entry>();
            var defaults = all.FindAll(e => e.Default); var rest = all.FindAll(e => !e.Default && (sortMode == 3 || e.State != 2));
            if (sortMode == 1) rest = StableSort(rest, (x, y) => RarityKey(y.Role).CompareTo(RarityKey(x.Role)));
            else if (sortMode == 2) rest = StableSort(rest, (x, y) => y.UnlockTs.CompareTo(x.UnlockTs));
            var pinned = rest.FindAll(e => e.State == 1); var others = rest.FindAll(e => e.State != 1);
            if (sortMode == 0 || sortMode == 3) pinned = StableSort(pinned, (x, y) => (x.HasTs ? x.Ts : -1).CompareTo(y.HasTs ? y.Ts : -1));
            result.AddRange(defaults); result.AddRange(pinned); result.AddRange(others);
            return result;
        }

        private static List<Entry> StableSort(List<Entry> list, Comparison<Entry> cmp)
        {
            var copy = new List<Entry>(list);
            copy.Sort((x, y) => { int c = cmp(x, y); return c != 0 ? c : x.Index.CompareTo(y.Index); });
            return copy;
        }

        private readonly Dictionary<string, Sprite> tabSprites = new Dictionary<string, Sprite>();
        private Sprite TabSprite(string name)
        {
            if (tabSprites.TryGetValue(name, out var sp)) return sp;
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredBattleTeamDialog.PackMd5 });
            if (pack != null) foreach (var a in pack.assets) if (a.type == "Sprite" && a.name == name) { sp = RecoveredUiBuilder.Asset<Sprite>(pack, a.id); break; }
            tabSprites[name] = sp; return sp;
        }

        private static Transform P(RecoveredUiTree t, string path) => t.Root.transform.Find(path);

        private void Populate()
        {
            Clear();
            // CustomBfPanel lightSpriteA/B (amarillo = pestana actual) y darkSpriteA/B (cyan = resto): mismos sprites originales que Edit Team (pack 8cc8...); Role/Revive = A, Gf = B.
            foreach (var pair in tabs) if (pair.Value != null && pair.Value.targetGraphic is Image tabImg)
            {
                bool b = pair.Key == RecoveredProfileFlag.GF, cur = pair.Key == flag;
                var ts = TabSprite(b ? (cur ? "biaoqian2-xz" : "biaoqian2-wxz") : (cur ? "biqoqian1-xz" : "biaoqian1-wxz"));
                if (ts != null) tabImg.sprite = ts; tabImg.color = Color.white;
            }
            for (int i = container.childCount - 1; i >= 0; i--) { var c = container.GetChild(i).gameObject; if (!spawned.Contains(c)) { c.SetActive(false); Destroy(c); } }
            var all = Roles(); var roles = Ordered(all);
            string equipped = Services.SelectedRole(flag);
            // An empty profile slot (GF / Revive / BF never changed) means the default role of that kind is the one in use.
            if (string.IsNullOrEmpty(equipped)) equipped = all.Find(e => e.Default)?.Role.rid;
            if (string.IsNullOrEmpty(previewRid) || roles.Find(r => r.Role.rid == previewRid) == null) previewRid = roles.Find(r => r.Role.rid == equipped)?.Role.rid ?? (roles.Count > 0 ? roles[0].Role.rid : null);
            var scene = Array.Find(cells.scenes, s => s.name == "TripleCell");
            // CustomBfPanel.GetNumberOfCells 0x28BA908: ceil(count / 3) rows; the GF list gets one more row when count % 3 == 0 (room for the "Get More" cell).
            int rows = (roles.Count + 2) / 3 + (flag == RecoveredProfileFlag.GF && roles.Count % 3 == 0 ? 1 : 0);
            for (int start = 0; start < rows * 3; start += 3)
            {
                var tree = RecoveredUiBuilder.Build(cells, scene, container, frontend.PortraitCamera);
                RecoveredUiBuilder.UseAuthoredLayoutRoot(tree, "TripleCell", container);
                spawned.Add(tree.Root);
                foreach (var pair in tree.Objects)
                {
                    if (pair.Value.TryGetComponent<Button>(out var b)) b.interactable = false;
                    // TripletCellView.Refresh 0x28BAB60: the GF list shows getMoreIcon (silhouette default_gf + "get_more_to_shop") when the last slot
                    // of the row is past the end of the list (the loop touches it once per slot, so the last slot decides).
                    if (pair.Value.name == "MoreGfButton")
                    {
                        bool show = flag == RecoveredProfileFlag.GF && start + 2 >= roles.Count;
                        pair.Value.SetActive(show);
                        if (show && pair.Value.TryGetComponent<Button>(out var more)) { more.interactable = true; more.transition = Selectable.Transition.None; more.onClick.RemoveAllListeners(); more.onClick.AddListener(() => { Debug.Log("[BBPC.Skins] click_get_more_gf -> Adventure (LogReal606: MoreGfButton click -> IconButton.GetMoreGf -> NewNavigationBarController.JumpToAdventurePage(-1,false))"); frontend.Navigation.Select(MainPage.Adventure); }); }
                    }
                }
                for (int slot = 0; slot < 3; slot++)
                {
                    var cell = P(tree, "LayoutGroup/IconButton" + slot); if (cell == null) continue;
                    if (start + slot >= roles.Count) { cell.gameObject.SetActive(false); continue; }
                    BindCell(cell, roles[start + slot], equipped);
                }
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)container);
            RefreshPreview(roles, equipped); RefreshNameZone();
            if (jumpRid != null)
            {
                int idx = roles.FindIndex(r => r.Role.rid == jumpRid); jumpRid = null;
                var scroll = container.GetComponentInParent<ScrollRect>();
                if (idx >= 0 && scroll != null && scroll.content != null && scroll.viewport != null)
                {
                    float rowH = scroll.content.rect.height / Mathf.Max(1, rows), maxY = Mathf.Max(0f, scroll.content.rect.height - scroll.viewport.rect.height);
                    scroll.content.anchoredPosition = new Vector2(scroll.content.anchoredPosition.x, Mathf.Clamp((idx / 3) * rowH, 0f, maxY));
                }
            }
            if (sortButton != null) { var t = sortButton.Find("Text"); if (t != null && t.TryGetComponent<Text>(out var st)) st.text = RecoveredLocalization.Text(SortKeys[sortMode], SortFallback[sortMode]); }
            { var raw = frontend.Account.ServerRoles; int rawBf = raw?.bfs?.Length ?? -1, rawGf = raw?.gfs?.Length ?? -1, rawRv = raw?.revives?.Length ?? -1; Debug.Log("[BBPC.Skins] role/own recibido: bfs=" + rawBf + " gfs=" + rawGf + " revives=" + rawRv + " verificado=" + Services.OwnRolesVerified); }
            Say(roles.Count == 0 ? (Services.OwnRolesVerified ? "No hay personajes en esta lista." : "Skins sin datos. " + Services.Status) : roles.Count + " personajes · en uso: " + (equipped ?? "—"));
            // The original page has no status line; keep it only for problems (the log line above still records the counts).
            if (roles.Count > 0 && statusLabel != null) statusLabel.text = "";
        }

        private void BindCell(Transform cell, Entry entry, string equipped)
        {
            var role = entry.Role;
            var shown = Shown(entry);
            var name = cell.Find("BfNameText"); if (name != null && name.TryGetComponent<Text>(out var text)) text.text = shown.title ?? shown.rid;
            foreach (var hidden in new[] { "NewImage", "RoleChallenge", "UpgradeIcon", "Upgrade", "MAX" }) { var h = cell.Find(hidden); if (h != null) h.gameObject.SetActive(false); }
            bool isEquipped = role.rid == equipped, isPreview = role.rid == previewRid;
            // IconButton.RefreshIconButton (libil2cpp, decompiled): SelectImage (check) active when rid == GetRidByType(type) = EQUIPPED;
            // sprite becomes `choice` (gold) when rid == OwnRolesManager.curRid = the cell being PREVIEWED (selected); otherwise normalR (normalD for revives).
            var select = cell.Find("SelectImage"); if (select != null) select.gameObject.SetActive(isEquipped);
            if (cell.TryGetComponent<Image>(out var frame))
            {
                var sprite = RecoveredRarity.Find(cells, isPreview ? "xuanzhongdi" : flag != RecoveredProfileFlag.BF ? "fuhuod" : "bfd"); if (sprite != null) frame.sprite = sprite;
            }
            var state = cell.Find("StateIconImage");
            if (state != null)
            {
                var s = entry.State == 1 ? RecoveredRarity.Find(cells, "topicon") : entry.State == 2 ? RecoveredRarity.Find(cells, "hideicon") : null;
                state.gameObject.SetActive(s != null);
                if (s != null && state.TryGetComponent<Image>(out var si)) si.sprite = s;
            }
            var bg = cell.Find("BFCover"); var ri = cell.Find("BFCover/RarityIcon");
            RecoveredRarity.Apply(cells, bg != null ? bg.GetComponent<Image>() : null, ri != null ? ri.GetComponent<Image>() : null, shown);
            var icon = cell.Find("BFCover/BFIcon");
            if (icon != null && icon.TryGetComponent<RawImage>(out var raw) && shown.icon != null)
            {
                RecoveredVisibleBind.Defer(icon.gameObject, covers, shown.icon, raw, new Vector2(260f, 230f)); // IconButton: UpdateRole(260,230)
            }
            if (cell.TryGetComponent<Button>(out var button))
            {
                var rid = role.rid;
                button.interactable = true; button.transition = Selectable.Transition.None; button.onClick.RemoveAllListeners();
                button.onClick.AddListener(() => { previewRid = rid; Populate(); });
            }
        }

        // DecorativePanel: OnCellPreview / HidePanel -> LoadRoleWithDecor; HideSortButton(!abierto) esconde orden y PIN/HIDE mientras esta abierto.
        private RecoveredDecorPanel decorPanel; private List<Entry> lastRoles; private string lastEquipped; private bool refreshing;
        private void RefreshDecorPreview() { if (lastRoles != null && !refreshing) RefreshPreview(lastRoles, lastEquipped); }
        internal RecoveredDecorPanel DecorPanel { get { return decorPanel; } }

        private void RefreshPreview(List<Entry> roles, string equipped)
        {
            lastRoles = roles; lastEquipped = equipped;
            var entry = roles.Find(r => r.Role.rid == previewRid); var role = entry?.Role;
            var shown = Shown(entry); string pfx = flag == RecoveredProfileFlag.BF ? "bf-" : "gf-", pkey = shown != null ? pfx + RoleKey(shown) : null; // BF EX: portada/animacion del nivel previsualizado
            RecoveredServerRole decorated = null;
            if (decorPanel != null)
            {
                bool canDecor = frontend.Account.Config != null && frontend.Account.Config.decor_enable && flag == RecoveredProfileFlag.BF && entry != null && !entry.Default && role != null;
                refreshing = true; decorPanel.SetRole(canDecor ? role : null); refreshing = false;
                decorated = decorPanel.PreviewRole();
                if (sortButton != null) sortButton.gameObject.SetActive(!decorPanel.Showing);
            }
            // EXStateButton.Refresh(rol previsualizado.EXLevel): solo pestana BF (GfSelected/DeathSelected -> null).
            if (exButton != null) exButton.Refresh(flag == RecoveredProfileFlag.BF && shown != null && RecoveredExBf.IsFullEx(role) ? shown.ex_level : null);
            // Original viewport proportions (reference video, 480x854): the character is ~20% of the width and ~12% of the height.
            bool animated = false;
            if (skinPreview != null)
            {
                bool bf = flag == RecoveredProfileFlag.BF, gf = flag == RecoveredProfileFlag.GF;
                skinPreview.Exact = true; skinPreview.ExactPos = gf ? new Vector2(0f, -10f) : new Vector2(-175f, 54f); // CustomBfPanel.LoadRoleWithDecor: UpdateOriReferenceParentCenter
                if (entry != null && entry.Default && (bf || gf) && Environment.GetEnvironmentVariable("BBPC_FORCE_DYNAMIC_ROLE") == null)
                {
                    var canvas = previewHost.GetComponentInParent<Canvas>(); var root = (canvas != null ? canvas.rootCanvas.transform : page.Root.transform) as RectTransform;
                    var size = root != null ? root.rect.size : new Vector2(1080, 1920);
                    // Reference video: BF ~20% x 12% with its centre at ~28% of the viewport height; GF ~20% x 15%, centre at ~26%.
                    animated = bf
                        ? skinPreview.Show("bf-default", RecoveredSkinPreview.DefaultBfBundle, "BF_Default", new Vector2(size.x * .20f, size.y * .12f), new Vector2(0, -size.y * .055f))
                        : skinPreview.Show("gf-default", RecoveredSkinPreview.DefaultBfBundle, "GF_Default", new Vector2(size.x * .20f, size.y * .15f), new Vector2(0, -size.y * .031f), true);
                    if (animated) Debug.Log("[BBPC.Skins] preview animado " + (bf ? "BF_Default" : "GF_Default") + " lienzo=" + size.x.ToString("0") + "x" + size.y.ToString("0"));
                }
                bool dyn = !animated && entry != null && (!entry.Default || Environment.GetEnvironmentVariable("BBPC_FORCE_DYNAMIC_ROLE") != null) && (bf || gf) && role != null;
                if (dyn)
                {
                    var canvas2 = previewHost.GetComponentInParent<Canvas>(); var root2 = (canvas2 != null ? canvas2.rootCanvas.transform : page.Root.transform) as RectTransform;
                    var size2 = root2 != null ? root2.rect.size : new Vector2(1080, 1920);
                    // Misma caja y posicion que el Default; portada estatica hasta que el rol este listo (BF de pago: bundle bajo demanda).
                    var sp = frontend.Splash != null ? frontend.Splash.Find("LoadingIndicator") : null;
                    var cover = preview; var myRid = role.rid;
                    skinPreview.LoadRole(pkey, role.rid, shown.animation, gf,
                        bf ? new Vector2(size2.x * .20f, size2.y * .12f) : new Vector2(size2.x * .20f, size2.y * .15f),
                        bf ? new Vector2(0, -size2.y * .055f) : new Vector2(0, -size2.y * .031f), sp != null ? sp.transform : null,
                        ok => { if (cover == null || previewRid != myRid) return; if (ok) cover.enabled = false; else { var bd = cover.GetComponent<RecoveredCoverBinding>() ?? cover.gameObject.AddComponent<RecoveredCoverBinding>(); bd.Bind(covers, shown.icon, cover, null, true, true); } /* fallo: portada estatica */ }, frontend, decorated);
                }
                else if (!animated) skinPreview.Hide();
            }
            if (revivePreview != null)
            {
                bool revive = flag == RecoveredProfileFlag.Revive && entry != null && entry.Default && revivePreview.Show();
                if (!revive) { revivePreview.Hide(); var d = previewHost.Find("BfDeath"); if (d != null) d.gameObject.SetActive(false); }
                animated |= revive;
            }
            if (preview != null)
            {
                preview.enabled = false;
                if (!animated && !(skinPreview != null && role != null && ((skinPreview.Active && skinPreview.Key == pkey) || skinPreview.IsLoading(pkey))) && shown?.icon != null)
                {
                    var binding = preview.GetComponent<RecoveredCoverBinding>() ?? preview.gameObject.AddComponent<RecoveredCoverBinding>();
                    binding.Bind(covers, shown.icon, preview, null, true, true);
                }
                else if (!animated && preview.TryGetComponent<RecoveredCoverBinding>(out var cb0)) cb0.Bind(covers, null, preview, null, true, true); // portada fuera mientras carga el rol (RoleDecorBasePart.Load solo muestra el LoadingIndicator)
            }
            bool owned = role != null && Services.OwnsRole(new RecoveredBfOperation(flag, role.rid));
            bool using_ = role != null && role.rid == equipped;
            // SelectButton authored Image (blue rectangle) is disabled in the prefab; the game shows it for ELEGIR and hides it for EN USO.
            if (selectButton.TryGetComponent<Image>(out var selectImage)) selectImage.enabled = role != null && !using_;
            if (selectButton.TryGetComponent<Button>(out var button))
            {
                var label = selectButton.Find("Text");
                if (label != null && label.TryGetComponent<Text>(out var t)) t.text = role == null ? "" : RecoveredLocalization.Text(using_ ? "Inuse_bf" : "Choose_bf", using_ ? "En uso" : "Elegir"); // I18N Inuse_bf / Choose_bf (es: "En uso" / "Elegir"; fotos del original 04-05-35 y 04-05-54)
                button.onClick.RemoveAllListeners();
                button.interactable = owned && !using_ && !busy;
                if (button.interactable) { var rid = role.rid; button.onClick.AddListener(() => StartCoroutine(Equip(rid))); }
            }
            // PIN / HIDE toggle state 1 / 2 <-> 0 through role/action. The default role has no arrange entry, so it is not offered.
            bool arrangeable = entry != null && owned && !entry.Default;
            // StateSetButtons.Refresh(null model) hides the PIN/HIDE group (CustomBfPanel.RefreshSetButton / StateSetButtons 0x28B731C).
            if (pinButton != null && pinButton.parent != null) pinButton.parent.gameObject.SetActive(arrangeable && !(decorPanel != null && decorPanel.Showing));
            // CustomBfPanel.RefreshAnimationList 0x28B8A78: GetMoreButton is active when the list has < 2 roles, never in the GF tab.
            if (getMoreButton != null) getMoreButton.gameObject.SetActive(roles.Count < 2 && flag != RecoveredProfileFlag.GF);
            // CustomBfPanel.RefreshAnimationList 0x28B8A78: decorButtons activo si DecorEnable() && pestana BF (type 0) && BF no por defecto; hijos 0/1/2 segun role.decor_info tenga clave 2/7/9 (DecorLocation).
            // Los "+" abren RecoveredDecorPanel (equipar: EquipDecor).
            if (decorButtons != null)
            {
                bool decorOn = frontend.Account.Config != null && frontend.Account.Config.decor_enable && flag == RecoveredProfileFlag.BF && entry != null && !entry.Default && role != null;
                decorButtons.gameObject.SetActive(decorOn);
                var di = role?.decor_info; string[] dk = { "2", "7", "9" };
                for (int dki = 0; dki < 3 && dki < decorButtons.childCount; dki++) { bool has = decorOn && di != null && di.ContainsKey(dk[dki]); decorButtons.GetChild(dki).gameObject.SetActive(has); }
            }
            BindArrange(pinButton, arrangeable, entry, 1, RecoveredLocalization.Text("order_top", "PIN"), RecoveredLocalization.Text("order_topped", "PINNED"));
            BindArrange(hideButton, arrangeable, entry, 2, RecoveredLocalization.Text("order_hide", "HIDE"), RecoveredLocalization.Text("order_hidden", "HIDDEN"));
            // StateSetButtons.RefreshSelected 0x28BA2F4: Hide button active = !selected (skin in use).
            if (hideButton != null) { bool inTeam = false; var bb = frontend.Account.ServerProfile?.user?.battle_bfs; if (role != null && flag == RecoveredProfileFlag.BF && bb != null) foreach (var r in bb) if (r != null && r.rid == role.rid) inTeam = true; hideButton.gameObject.SetActive(!(using_ || inTeam)); } // 2nd signal (uVar7): rid in profile list (+0x48, taken as battle_bfs)
        }

        private void BindArrange(Transform t, bool enabled, Entry entry, int target, string off, string on)
        {
            if (t == null || !t.TryGetComponent<Button>(out var b)) return;
            var label = t.Find("Text"); if (label != null && label.TryGetComponent<Text>(out var text)) text.text = entry != null && entry.State == target ? on : off;
            b.onClick.RemoveAllListeners(); b.interactable = enabled && !busy;
            if (!b.interactable) return;
            string rid = entry.Role.rid; int next = entry.State == target ? 0 : target;
            b.onClick.AddListener(() => StartCoroutine(Arrange(rid, next)));
        }

        private IEnumerator Arrange(string rid, int state)
        {
            if (busy) yield break;
            busy = true;
            try
            {
                Say(state == 1 ? "Fijando…" : state == 2 ? "Ocultando…" : "Restaurando…");
                bool ok = false;
                if ((RecoveredExBf.DryRun)) { Debug.Log("[BBPC.Skins] DRYRUN ArrangeRole rid=" + rid + " state=" + state + " (sin POST)"); ok = true; }
                else yield return Services.ArrangeRole(rid, state, v => ok = v);
                if (!ok) Say(Services.Status ?? "No se pudo cambiar.");
                // CustomBfPanel <Start>b__11: tras ocultar (no al restaurar) FavoriteTipsDialog con I18N "order_hidden_tip".
                else if (state == 2) { Say(RecoveredLocalization.Text("order_hidden_tip", "The characters are hidden; switch to 'All' sorting to view them")); tipUntil = Time.unscaledTime + 3.5f; }
            }
            finally { busy = false; }
            Populate();
        }

        // CustomBfPanel.ShowEXBFChooseDialog(curRid): dialogo de nivel -> POST role/preview type 0 -> si es el BF en uso, OnChoice(BF) re-equipa (role/config con el nuevo ex_level) -> refresca boton, preview y lista.
        private IEnumerator ChooseEx()
        {
            if (busy || flag != RecoveredProfileFlag.BF || string.IsNullOrEmpty(previewRid)) yield break;
            string rid = previewRid; int? lv = null; busy = true;
            try { yield return RecoveredExBf.Choose(frontend, page.Root.transform, rid, 0, v => lv = v); }
            finally { busy = false; }
            if (!lv.HasValue) yield break;
            if (Services.SelectedRole(RecoveredProfileFlag.BF) == rid) yield return Equip(rid);
            Populate();
        }

        // UserProfileManager.UpdateBFAsync 0x2CC3EDC: el BF en vista previa con las decoraciones de la cuenta, ya cambiadas por el panel. Lo llama RecoveredDecorPanel al pulsar "Elegir".
        private IEnumerator EquipDecor(string rid, Action<bool> done)
        {
            var operation = new RecoveredBfOperation(RecoveredProfileFlag.BF, rid, RecoveredExBf.SelectedLevel(frontend.Account.ServerRoles, rid), Services.BfDecorSource(rid));
            if (RecoveredExBf.DryRun) { Debug.Log("[BBPC.Skins] DRYRUN POST " + RecoveredBfOperation.Route + " body=" + operation.Json + " (no se envia)"); done(true); yield break; }
            if (busy || RecoveredStorage.Isolated || !Services.Identity.HasPair || !Services.TimeSynced || !Services.ProfileVerified || !Services.OwnRolesVerified || Services.BfChangeRunning || !Services.OwnsRole(operation)) { Debug.LogWarning("[BBPC.Skins] equipar decoracion: perfil o propiedad sin verificar"); done(false); yield break; }
            busy = true; bool accepted = false;
            try { yield return Services.ChangeRoleEquip(operation, v => accepted = v); } finally { busy = false; }
            Debug.Log("[BBPC.Skins] equipar decoracion -> " + (accepted ? "aceptado" : "rechazado")); done(accepted);
            if (accepted) Populate();
        }

        private IEnumerator Equip(string rid)
        {
            if (busy) yield break;
            var operation = new RecoveredBfOperation(flag, rid, flag == RecoveredProfileFlag.BF ? RecoveredExBf.SelectedLevel(frontend.Account.ServerRoles, rid) : null, flag == RecoveredProfileFlag.BF ? Services.BfDecorSource(rid) : null); // ConvertBFToPostInfo(ConstructPreviewingBF): ex_level del nivel EX elegido
            if (RecoveredExBf.DryRun) { Debug.Log("[BBPC.Skins] DRYRUN POST " + RecoveredBfOperation.Route + " body=" + operation.Json + " (no se envia)"); yield break; }
            if (RecoveredStorage.Isolated || !Services.Identity.HasPair || !Services.TimeSynced || !Services.ProfileVerified || !Services.OwnRolesVerified || Services.BfChangeRunning || !Services.OwnsRole(operation))
            { Say("Equipar requiere perfil y propiedad verificados; no se modifica el inventario local."); yield break; }
            busy = true;
            try
            {
                Say("Equipando…");
                bool accepted = false;
                yield return Services.ChangeRoleEquip(operation, v => accepted = v);
                Say(accepted && Services.SelectedRole(flag) == rid ? "Equipado y confirmado por el servidor." : (Services.Status ?? "No se pudo equipar."));
            }
            finally { busy = false; }
            Populate();
        }
    }
}
