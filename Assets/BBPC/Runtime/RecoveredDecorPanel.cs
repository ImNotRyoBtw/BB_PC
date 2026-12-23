using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Menu de decoraciones de la pantalla de skins: DecorativePanel (Ghidra 0x2C3DD3C-0x2C40A98) con panelType 2 (NormalDecor), dentro de CustomBfPanel. El arbol sale de navigation.json; la fila de
    // tres celdas (DecorTripletCellView/DecorButton), del mismo bundle que el editor de equipo (pack 8cc8a349...).
    // Solo lectura: elegir una celda cambia la vista previa, como OnCellPreview 0x2C3EA70. Equipar (_OnUseClick_d__37 0x2C410C8 -> UserProfileManager.UpdateBFAsync, cambia el perfil) no se envia nunca.
    public sealed class RecoveredDecorPanel : MonoBehaviour
    {
        private const string None = "__NO_ORNAMENTS__";
        private const float ShownY = -755f, HiddenY = -2000f, MoveTime = .4f; // ShowPanel / HidePanel: DOAnchorPosY 0.4 s, InOutSine al salir y OutSine al esconderse
        private static readonly int[] Locations = { 2, 7, 9 }; // decorButtons 0/1/2 = CenterTop, LeftBottom, RightBottom
        private static bool ByTime { get { return PlayerPrefs.GetInt("OwnRolesManager.Decor.Sort.Type", 0) == 1; } set { PlayerPrefs.SetInt("OwnRolesManager.Decor.Sort.Type", value ? 1 : 0); } }

        private RecoveredFrontend frontend; private RecoveredCoverCache covers; private Action previewChanged, visibilityChanged; private Action<string> say;
        private RecoveredUiData pack; private RectTransform move; private Transform buttons, content; private ScrollRect scroll; private Text sortText; private Sprite[] buttonIcons;
        private readonly List<GameObject> rows = new List<GameObject>();
        private string rid; private RecoveredServerRole role; private int location = -1; private Coroutine moving;
        private Dictionary<int, RecoveredRoleDecorEquip> preview = new Dictionary<int, RecoveredRoleDecorEquip>(); // DecorManager.CommonBFDecorLocationPreviewDict
        public bool Showing { get; private set; }

        public static RecoveredDecorPanel Create(RecoveredFrontend host, Transform root, RecoveredCoverCache cache, Action onPreview, Action onVisibility, Action<string> message)
        {
            var mv = root != null ? root.Find("DecorativeMovePanel") : null; var data = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredBattleTeamDialog.PackMd5 });
            if (mv == null || data == null || Array.Find(data.scenes, s => s.name == "DecorTripletCellView") == null) { Debug.LogWarning("[BBPC.DecorPanel] sin prefab original: menu no disponible"); return null; }
            var c = root.gameObject.AddComponent<RecoveredDecorPanel>(); c.frontend = host; c.covers = cache; c.previewChanged = onPreview; c.visibilityChanged = onVisibility; c.say = message; c.pack = data;
            c.move = (RectTransform)mv; c.buttons = root.Find("DecorButtons"); c.scroll = mv.Find("DecorScroller").GetComponent<ScrollRect>(); c.content = mv.Find("DecorScroller/Viewport/Container");
            c.buttonIcons = RecoveredUiPacks.FieldSprites(data, "DecorativePanel", ".DecorativePanel", "decorButtonSprite");
            var fit = c.content.GetComponent<ContentSizeFitter>() ?? c.content.gameObject.AddComponent<ContentSizeFitter>(); fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            // InitPanelData 0x2C3E0C0 y RefreshTopHeadingUI 0x2C40278: en NormalDecor las pestanas GF / Ornament no salen.
            foreach (var n in new[] { "TopHeading/GfButton", "TopHeading/OrnamentButton" }) { var t = mv.Find(n); if (t != null) t.gameObject.SetActive(false); }
            mv.gameObject.SetActive(false); c.move.anchoredPosition = new Vector2(0f, HiddenY);
            var sort = mv.Find("SortButton"); c.sortText = sort.GetComponentInChildren<Text>(true); Hook(sort, c.OnSort); Hook(mv.Find("HideButton"), c.Hide);
            for (int i = 0; i < Locations.Length; i++) { int loc = Locations[i]; Hook(c.buttons.GetChild(i), () => c.Show(loc)); }
            c.RefreshSortText(); c.RefreshButtons(); return c;
        }
        private static void Hook(Transform t, Action click)
        {
            Button b; if (t == null || !t.TryGetComponent(out b)) return;
            b.interactable = true; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => { RecoveredSoundManager.PlayOneShot("SE_Tap"); click(); });
        }

        // Rol en vista previa. Al cambiar de rol la previa vuelve a lo equipado (ResetNormalPreviewDict).
        public void SetRole(RecoveredServerRole r)
        {
            if (r != null && r.rid == rid) { role = r; RefreshButtons(); return; }
            role = r; rid = r != null ? r.rid : null; preview = Equipped(); if (Showing) Hide(); RefreshButtons();
        }
        private Dictionary<int, RecoveredRoleDecorEquip> Equipped()
        {
            var d = new Dictionary<int, RecoveredRoleDecorEquip>();
            if (role != null && role.decor_info != null) foreach (int l in Locations) { RecoveredRoleDecorLocation at; if (role.decor_info.TryGetValue(l.ToString(), out at) && at != null && Did(at.decor) != None) d[l] = at.decor; }
            return d;
        }
        private static string Did(RecoveredRoleDecorEquip e) { string id = e == null ? null : e.type == 2 ? (e.role != null ? e.role.rid : null) : e.decor != null ? e.decor.did : null; return string.IsNullOrEmpty(id) ? None : id; }
        private string DidAt(Dictionary<int, RecoveredRoleDecorEquip> d, int loc) { RecoveredRoleDecorEquip e; return d.TryGetValue(loc, out e) ? Did(e) : None; }

        // Copia del rol con las decoraciones de la vista previa, para CustomBfPanel.LoadRoleWithDecor 0x28B915C; null si no lleva ninguna.
        public RecoveredServerRole PreviewRole()
        {
            if (role == null || role.decor_info == null || preview.Count == 0) return null;
            var copy = role.ShallowCopy(); copy.decor_info = new Dictionary<string, RecoveredRoleDecorLocation>();
            foreach (var kv in role.decor_info) { int l; RecoveredRoleDecorEquip e = null; if (int.TryParse(kv.Key, out l)) preview.TryGetValue(l, out e); copy.decor_info[kv.Key] = new RecoveredRoleDecorLocation { mflag = kv.Value != null ? kv.Value.mflag : 0, anchor = kv.Value != null ? kv.Value.anchor : null, decor = e }; }
            return copy;
        }
        public string PreviewKey() { string k = ""; foreach (int l in Locations) { string d = DidAt(preview, l); if (d != None) k += "#" + l + "=" + d; } return k; }

        // RefreshSingleDecorButton 0x2C406F0: icono "poner" si el lugar esta vacio, "cambiar" si no; el marco marca el lugar abierto.
        private void RefreshButtons()
        {
            var eq = Equipped();
            for (int i = 0; i < Locations.Length && i < buttons.childCount; i++)
            {
                var bg = buttons.GetChild(i).GetChild(0); Image im; if (bg.TryGetComponent(out im) && buttonIcons != null && buttonIcons.Length > 1) im.sprite = buttonIcons[DidAt(eq, Locations[i]) == None ? 0 : 1];
                var use = bg.childCount > 0 ? bg.GetChild(0).GetComponent<Image>() : null; if (use != null) use.enabled = location == Locations[i];
            }
        }

        public void Show(int loc)
        {
            if (role == null || location == loc) return;
            location = loc; move.gameObject.SetActive(true); Fill(); RefreshButtons();
            string at = DidAt(Equipped(), loc); int index = at == None ? -1 : List().FindIndex(d => d.did == at); // ScrollToCurrentSelectDecor 0x2C3E5B4
            Canvas.ForceUpdateCanvases(); float max = Mathf.Max(0f, scroll.content.rect.height - scroll.viewport.rect.height);
            scroll.content.anchoredPosition = new Vector2(scroll.content.anchoredPosition.x, index < 0 ? 0f : Mathf.Clamp(index / 3 * 372f, 0f, max));
            if (Showing) return;
            Showing = true; visibilityChanged(); Move(ShownY, false);
        }
        public void Hide()
        {
            if (!Showing) return;
            Showing = false; location = -1; bool changed = PreviewKey() != KeyOf(Equipped()); preview = Equipped(); RefreshButtons(); visibilityChanged(); if (changed) previewChanged(); Move(HiddenY, true);
        }
        private static string KeyOf(Dictionary<int, RecoveredRoleDecorEquip> d) { string k = ""; foreach (int l in Locations) { RecoveredRoleDecorEquip e; if (d.TryGetValue(l, out e) && Did(e) != None) k += "#" + l + "=" + Did(e); } return k; }
        private void Move(float y, bool hide)
        {
            if (moving != null) StopCoroutine(moving); moving = null;
            if (isActiveAndEnabled) moving = StartCoroutine(MoveRoutine(y, hide)); else { move.anchoredPosition = new Vector2(0f, y); if (hide) move.gameObject.SetActive(false); }
        }
        private IEnumerator MoveRoutine(float y, bool hide)
        {
            float from = move.anchoredPosition.y;
            for (float t = 0f; t < MoveTime; t += Time.unscaledDeltaTime)
            {
                float k = t / MoveTime, e = hide ? Mathf.Sin(k * Mathf.PI * .5f) : .5f - .5f * Mathf.Cos(k * Mathf.PI);
                move.anchoredPosition = new Vector2(0f, Mathf.LerpUnclamped(from, y, e)); yield return null;
            }
            move.anchoredPosition = new Vector2(0f, y); if (hide) move.gameObject.SetActive(false); moving = null;
        }
        private void OnDisable() { if (move == null || buttons == null) return; moving = null; if (Showing) { Showing = false; location = -1; preview = Equipped(); RefreshButtons(); } move.anchoredPosition = new Vector2(0f, HiddenY); move.gameObject.SetActive(false); }

        private void OnSort() { ByTime = !ByTime; RefreshSortText(); Fill(); scroll.content.anchoredPosition = new Vector2(scroll.content.anchoredPosition.x, 0f); }
        private void RefreshSortText() { if (sortText != null) sortText.text = ByTime ? RecoveredLocalization.Text("order_by_time", "By Time") : RecoveredLocalization.Text("order_by_default", "Default"); }

        // DecorHelper.GetDecorInfoModels 0x2DA6ED0 + OwnRolesManager.GetOwnDecors 0x277E0A4: las propias de tipo BF (0), al reves si se ordena por fecha, primero las que admiten el lugar; "sin decoracion" siempre la primera.
        private List<RecoveredServerDecor> List()
        {
            var own = frontend.Account != null && frontend.Account.ServerRoles != null ? frontend.Account.ServerRoles.decors : null;
            var l = own != null ? own.Where(x => x != null && x.decor != null && !string.IsNullOrEmpty(x.decor.did)).Select(x => x.decor).ToList() : new List<RecoveredServerDecor>();
            if (RecoveredRoleDecors.SimOn) l.AddRange(RecoveredRoleDecors.SimOwned()); // solo pruebas
            if (ByTime) l.Reverse();
            l = l.Where(d => d.type == 0).OrderByDescending(d => Has(d, location)).ToList(); l.Insert(0, new RecoveredServerDecor { did = None }); return l;
        }
        private static bool Has(RecoveredServerDecor d, int loc) { return d.locations != null && d.locations.Any(x => x != null && x.location == loc); }

        private void Fill()
        {
            foreach (var r in rows) if (r != null) { r.SetActive(false); Destroy(r); } rows.Clear();
            var list = List(); var scene = Array.Find(pack.scenes, s => s.name == "DecorTripletCellView");
            for (int start = 0; start < list.Count; start += 3)
            {
                var tree = RecoveredUiBuilder.Build(pack, scene, content, frontend.PortraitCamera); RecoveredUiBuilder.UseAuthoredLayoutRoot(tree, "DecorTripletCellView", content); rows.Add(tree.Root);
            }
            Bind(list); Debug.Log("[BBPC.DecorPanel] " + rid + " lugar " + location + ": " + (list.Count - 1) + " decoraciones");
        }
        private void Bind(List<RecoveredServerDecor> list)
        {
            for (int i = 0; i < rows.Count * 3; i++)
            {
                var cell = rows[i / 3].transform.Find("DecorButtonContainer/DecorButton" + (i % 3 + 1)); if (cell == null) continue;
                cell.gameObject.SetActive(i < list.Count); if (i < list.Count) BindCell(cell, list[i]);
            }
        }

        // DecorButton.RefreshModel 0x2C41AA4 + DecorHelper.GetCellStateByModel 0x2DA67C8 (rama NormalDecor)
        private void BindCell(Transform cell, RecoveredServerDecor d)
        {
            var eq = Equipped(); bool none = d.did == None; int usedAt = none ? -1 : Locations.Where(l => DidAt(eq, l) == d.did).DefaultIfEmpty(-1).First();
            RecoveredRoleDecorEquip now; eq.TryGetValue(location, out now); // DecorManager.UseDefault 0x298EA2C: "sin decoracion" sale en uso si el lugar no lleva DecorModel, tambien con una GF
            bool selected = none ? now == null || now.type == 2 : usedAt == location, unavailable = !none && !Has(d, location), elsewhere = !none && !unavailable && usedAt != -1 && usedAt != location;
            // RefreshMainUI 0x2C41BC4
            var normal = cell.Find("NormalDecor"); normal.gameObject.SetActive(!none);
            SetText(cell.Find("NoDecorText"), none ? (now != null && now.type == 2 ? RecoveredLocalization.Text("gf_decor_using", "") : RecoveredLocalization.Text("vs_room_decor_no_select", "")) : "");
            if (!none)
            {
                var rarity = normal.Find("BFCover/RarityIcon"); if (rarity != null) rarity.GetComponent<Image>().enabled = false; // UpdateRole(260, 230, icono): sin rareza
                var up = normal.Find("BFCover/UpgradeIcon"); if (up != null) up.gameObject.SetActive(false);
                RawImage raw; var icon = normal.Find("BFCover/BFIcon"); if (icon != null && icon.TryGetComponent(out raw) && d.icon != null) RecoveredVisibleBind.Defer(icon.gameObject, covers, d.icon, raw, new Vector2(260f, 230f));
                var li = normal.Find("LocationImage").GetComponent<Image>(); li.sprite = RecoveredRewardSprites.DecorLocation(d); li.enabled = li.sprite != null;
                normal.Find("NewTagImage").gameObject.SetActive(false); SetText(normal.Find("TitleText"), d.title ?? "");
            }
            // RefreshBgState 0x2C41F3C: la celda en vista previa usa DecorIcon/Preview; el resto, el icono de su estado
            // (una GF en ese lugar no tiene DecorModel: cuenta como "sin decoracion")
            RecoveredRoleDecorEquip pv; preview.TryGetValue(location, out pv); string shownDid = pv != null && pv.type == 2 ? None : Did(pv);
            string state = shownDid == d.did ? "preview" : none ? "noornament" : unavailable ? "unavailable" : elsewhere ? "equipped" : "available";
            Image bg; var sp = Resources.Load<Sprite>("RecoveredDecorSprites606/decoricon/" + state); if (sp != null && cell.TryGetComponent(out bg)) bg.sprite = sp;
            // RefreshButtonState 0x2C42460
            var occupied = normal.Find("BFOccupiedObj"); if (occupied != null) occupied.gameObject.SetActive(false);
            cell.Find("SelectImage").gameObject.SetActive(selected); var use = cell.Find("UseButton"); use.gameObject.SetActive(!selected); use.Find("BFEquippedObj").gameObject.SetActive(elsewhere);
            var faces = RecoveredUiPacks.FieldSprites(pack, cell.name, ".DecorButton", "buttonSprites"); if (faces != null && faces.Length > 2) use.GetComponent<Image>().sprite = faces[unavailable || elsewhere ? 2 : 0];
            SetText(use.Find("Text"), unavailable ? RecoveredLocalization.Text("decor_unavailable", "") : elsewhere ? RecoveredLocalization.Text("Inuse_bf", "En uso") : RecoveredLocalization.Text("Choose_bf", "Elegir"));
            bool can = !unavailable && !elsewhere; Hook(cell, () => Preview(d)); Hook(use, () => { Preview(d); Debug.Log("[BBPC.DecorPanel] equipar " + d.did + " no enviado (solo lectura)"); say("Equipar decoraciones aún no está disponible."); });
            cell.GetComponent<Button>().enabled = can; use.GetComponent<Button>().enabled = can;
        }
        internal void DebugPick(int index) { var l = List(); if (Showing && index >= 0 && index < l.Count) Preview(l[index]); }
        private static void SetText(Transform t, string s) { Text x; if (t != null && t.TryGetComponent(out x)) x.text = s; }

        // OnCellPreview 0x2C3EA70: SetDecorForCommonBF(lugar, decoracion, previa) y si ya estaba puesta en otro lugar se quita de alli.
        private void Preview(RecoveredServerDecor d)
        {
            if (DidAt(preview, location) == d.did) return;
            if (d.did == None) preview.Remove(location);
            else
            {
                foreach (int l in Locations) if (DidAt(preview, l) == d.did) preview.Remove(l);
                preview[location] = new RecoveredRoleDecorEquip { type = 1, decor = new RecoveredDecorId { did = d.did, animation = d.animation, locations = d.locations } };
            }
            Bind(List()); previewChanged();
        }
    }
}
