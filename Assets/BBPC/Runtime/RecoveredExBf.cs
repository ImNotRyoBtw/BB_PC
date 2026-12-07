using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // Seleccion de nivel EX BF (Pages.MainRoom.EXBF.*): EditEXBFLevelDialog + EXBFSelectionCell + EXStateButton/EXLevelDisplay, y el modelo
    // RoleModel.TryConstructRoleModelForEXLevel (0x28A0030) / CustomBfModel.ConstructPreviewingBF (0x28A6E74) / ConstructPreviewingBattleBF (0x28B1D40).
    // Prefab EditEXBFLevelDialog: bundle lightdialog11 (pack UiPacks/8cc8a349..., mismo que BattleBFTeamEditDialog).
    // Flujo (CustomBfPanel/BattleBFTeamEditDialog._ShowEXBFChooseDialog 0x28C07EC / 0x28B02A4): modelo propio -> dialogo -> si level>0: POST role/preview
    // (UpdateBFPreviewStateAsync type 0; UpdateBattleBFPreviewStateAsync type 1) -> preview local (PreviewState.BFExLevel / BattleBFExLevel).
    // Diferencias conocidas: sin animacion de BaseDialog.Show; el fallo del POST muestra el dialogo de error sin bucle de reintento (el original reintenta con ShowErrorDialogWaitForUserChoiceWithRetryTimeout);
    // FillBFInfo/GetBFInfoAsync (red para completar ex_roles) no se llaman: role/own ya trae ex_roles; EXBFRarityIconMotion/ShaderUpdater (brillo del icono de rareza) no portados.
    public static class RecoveredExBf
    {
        // ---- Modelo ----
        public static bool IsEx(RecoveredServerRole r) { return r != null && r.ex_level.HasValue; }
        public static bool IsFullEx(RecoveredServerRole r) { return r != null && r.ex_roles != null; }

        // RoleModel.TryConstructRoleModelForEXLevel: nivel 1 = copia del rol base sin ex_roles; nivel n>=2 = ex_roles[n-2] (con el decor_info del base si no trae el suyo).
        public static RecoveredServerRole TryConstruct(RecoveredServerRole r, int level)
        {
            if (r == null || r.ex_roles == null || level <= 0 || level - 2 >= r.ex_roles.Length) return null;
            if (level == 1) { var c = r.ShallowCopy(); c.ex_roles = null; return c; }
            var e = r.ex_roles[level - 2]; if (e == null) return null;
            var c2 = e.ShallowCopy(); if (c2.decor_info == null) c2.decor_info = r.decor_info; return c2;
        }

        // CustomBfModel.ConstructPreviewingBF (battle=false, PreviewState.BFExLevel) / ConstructPreviewingBattleBF (battle=true, BattleBFExLevel).
        // No EX o sin PreviewState -> el rol base. Original: EX con nivel invalido -> null; aqui se cae al rol base para no dejar la celda vacia.
        public static RecoveredServerRole Previewing(RecoveredCustomRole c, bool battle)
        {
            if (c == null || c.role == null) return null;
            if (!IsEx(c.role) || c.preview == null) return c.role;
            return TryConstruct(c.role, battle ? c.preview.battle_bf_ex_lv : c.preview.bf_ex_lv) ?? c.role;
        }

        // Nivel de preview del modelo (PreviewState nulo = 1, como EXBFSelectionCell.Init).
        public static int PreviewLevel(RecoveredCustomRole c, bool battle) { var p = c != null ? c.preview : null; return p == null ? 1 : (battle ? p.battle_bf_ex_lv : p.bf_ex_lv); }
        // CustomBfModel.Restriction.UnlockedEXLevel (0 si no hay restriccion).
        public static int UnlockedLevel(RecoveredCustomRole c) { return c != null && c.restriction != null && c.restriction.unlocked_ex_level.HasValue ? c.restriction.unlocked_ex_level.Value : 0; }

        public static RecoveredCustomRole FindCustom(RecoveredOwnRolesPayload own, string rid)
        {
            if (own == null || own.bfs == null || string.IsNullOrEmpty(rid)) return null;
            foreach (var it in own.bfs) if (it != null && it.role != null && it.role.rid == rid) return it;
            return null;
        }

        // OwnRolesManager.SelectedEXLevel: ConstructPreviewingBF(rol seleccionado).EXLevel o -1 (aqui null = no se envia).
        public static int? SelectedLevel(RecoveredOwnRolesPayload own, string bfRid)
        {
            var c = FindCustom(own, bfRid); if (c == null) return null;
            var r = Previewing(c, false); return IsEx(r) ? r.ex_level : null;
        }

        // VSTeamRolesManager.GetSelectedExLevels (0x279128C): EXLevel de ConstructPreviewingBattleBF por slot.
        public static int?[] BattleLevels(RecoveredOwnRolesPayload own, string[] rids)
        {
            var r = new int?[rids != null ? rids.Length : 0];
            for (int i = 0; i < r.Length; i++) { if (string.IsNullOrEmpty(rids[i])) continue; var role = Previewing(FindCustom(own, rids[i]), true); r[i] = IsEx(role) ? role.ex_level : null; }
            return r;
        }

        // "battle_exbf_level" del reporte de batalla: [null,null,null] sin EX (captura real), enteros por slot con EX.
        public static string BattleLevelsJson(RecoveredOwnRolesPayload own, string[] rids)
        {
            var l = BattleLevels(own, rids); var sb = new System.Text.StringBuilder("[");
            for (int i = 0; i < 3; i++) { if (i > 0) sb.Append(','); sb.Append(i < l.Length && l[i].HasValue ? l[i].Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : "null"); }
            return sb.Append(']').ToString();
        }

        // ---- Simulacion (solo Development Build) ----
        public static bool SimActive { get; private set; }
        private static readonly HashSet<string> simOwned = new HashSet<string>();
        public static bool SimOwns(string rid) { return SimActive && rid != null && simOwned.Contains(rid); }
        // POST reales (preview/equip/equipo) prohibidos en pruebas: BBPC_DRYRUN_TEAM=1 o la simulacion EX activa.
        public static bool DryRun { get { return Debug.isDebugBuild && (SimActive || Environment.GetEnvironmentVariable("BBPC_DRYRUN_TEAM") == "1"); } }

        // Fusiona en memoria los BF EX grabados (role/own real de LOG_NET.txt, Sim/role_own_exbf.json) delante de la lista propia. No persiste nada.
        public static int Sim(RecoveredFrontend fe, string json)
        {
            if (!Debug.isDebugBuild) return 0;
            var add = RecoveredReadContracts.Data<RecoveredOwnRolesPayload>(json);
            if (add == null || add.bfs == null) return 0;
            var cur = fe.Account.ServerRoles ?? new RecoveredOwnRolesPayload { bfs = new RecoveredCustomRole[0], gfs = new RecoveredCustomRole[0], revives = new RecoveredCustomRole[0] };
            var list = new List<RecoveredCustomRole>(add.bfs); simOwned.Clear();
            foreach (var a in add.bfs) if (a != null && a.role != null) simOwned.Add(a.role.rid);
            if (cur.bfs != null) foreach (var b in cur.bfs) if (b != null && b.role != null && !simOwned.Contains(b.role.rid)) list.Add(b);
            var next = new RecoveredOwnRolesPayload { default_bf = cur.default_bf, default_gf = cur.default_gf, default_revive = cur.default_revive, default_bf_singleplayer = cur.default_bf_singleplayer, default_gf_singleplayer = cur.default_gf_singleplayer, bfs = list.ToArray(), gfs = cur.gfs, revives = cur.revives, decors = cur.decors };
            fe.Account.SimSetServerRoles(next); SimActive = true;
            Debug.Log("[BBPC.ExBf] sim: " + add.bfs.Length + " BF EX fusionados en memoria (dry-run activado)");
            return add.bfs.Length;
        }

        // ---- Sprites ex1..ex6 (EXLevelDisplay.exLevels: claves 1..6, typetree lightdialog11) ----
        private static readonly Dictionary<int, Sprite> exSprites = new Dictionary<int, Sprite>();
        public static Sprite ExSprite(int level)
        {
            Sprite sp; if (exSprites.TryGetValue(level, out sp) && sp != null) return sp;
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredBattleTeamDialog.PackMd5 });
            if (pack != null) foreach (var a in pack.assets) if (a.type == "Sprite" && a.name == "ex" + level) { sp = RecoveredUiBuilder.Asset<Sprite>(pack, a.id); break; }
            exSprites[level] = sp; return sp;
        }

        // ---- Flujo _ShowEXBFChooseDialog ----
        private sealed class DialogState { public bool Closed; public int Level = -1; public GameObject Root; }

        // Muestra el dialogo para el BF rid (type 0 = BF, 1 = equipo de batalla) y, si se elige un nivel, hace el POST role/preview y actualiza el preview local.
        // done(null) = sin cambios; done(n) = nivel aplicado.
        public static IEnumerator Choose(RecoveredFrontend fe, Transform parent, string rid, int type, Action<int?> done)
        {
            var own = fe.Account.ServerRoles; var model = FindCustom(own, rid);
            if (model == null || !IsFullEx(model.role)) { Debug.Log("[BBPC.ExBf] " + rid + " no es un BF EX completo"); done(null); yield break; }
            var st = new DialogState();
            try { Build(fe, parent, model, type, st); }
            catch (Exception e) { Debug.LogWarning("[BBPC.ExBf] dialogo: " + e); if (st.Root != null) UnityEngine.Object.Destroy(st.Root); done(null); yield break; }
            while (!st.Closed && st.Root != null) yield return null;
            if (st.Level <= 0) { Debug.Log("[BBPC.ExBf] cerrado sin elegir nivel"); done(null); yield break; }
            IDisposable wheel = null; try { wheel = RecoveredClaimLoading.Begin(parent, fe.PortraitCamera); } catch (Exception e) { Debug.LogWarning("[BBPC.ExBf] rueda: " + e.Message); }
            bool ok = false;
            yield return fe.Services.PostRolePreview(rid, st.Level, type, v => ok = v);
            if (wheel != null) wheel.Dispose();
            if (!ok) { RecoveredErrorDialog.Show(fe, parent, "loading_fail_retry", "Server is busy. Load failed.Tap to retry"); done(null); yield break; }
            // UpdateBFPreviewStateAsync tail: PreviewState.(BFExLevel | BattleBFExLevel) = exLevel
            if (model.preview == null) model.preview = new RecoveredPreviewState { bf_ex_lv = 1, battle_bf_ex_lv = 1 };
            if (type == 0) model.preview.bf_ex_lv = st.Level; else model.preview.battle_bf_ex_lv = st.Level;
            Debug.Log("[BBPC.ExBf] nivel " + st.Level + " aplicado a " + rid + " (type " + type + ")");
            done(st.Level);
        }

        private static void Build(RecoveredFrontend fe, Transform parent, RecoveredCustomRole model, int type, DialogState st)
        {
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = RecoveredBattleTeamDialog.PackMd5 });
            var scene = pack != null ? Array.Find(pack.scenes, s => s.name == "EditEXBFLevelDialog") : null;
            if (scene == null) throw new InvalidOperationException("escena EditEXBFLevelDialog ausente: " + RecoveredUiPacks.LastError);
            var rs = Resources.Load<TextAsset>("RecoveredSkins606/skins"); var rarity = rs != null ? JsonUtility.FromJson<RecoveredUiData>(rs.text) : pack;
            var covers = fe.GetComponent<RecoveredCoverCache>() ?? fe.gameObject.AddComponent<RecoveredCoverCache>();
            var t = RecoveredUiBuilder.Build(pack, scene, parent, fe.PortraitCamera);
            var root = t.Root; st.Root = root; root.transform.SetAsLastSibling();
            // Igual que SeasonDialog/QueueDescriptionDialog: la raiz authored (Canvas de tamano 0) se reparenta al contenedor y se estira.
            var dlg = t.Find("EditEXBFLevelDialog") ?? root; dlg.SetActive(true);
            if (dlg != root) dlg.transform.SetParent(root.transform, false);
            var cv = dlg.GetComponent<Canvas>() ?? dlg.AddComponent<Canvas>(); cv.overrideSorting = true; cv.sortingOrder = 400; if (dlg.GetComponent<GraphicRaycaster>() == null) dlg.AddComponent<GraphicRaycaster>();
            var rt = (RectTransform)dlg.transform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; rt.localScale = Vector3.one; rt.localPosition = new Vector3(rt.localPosition.x, rt.localPosition.y, 0);
            var hrt = root.transform as RectTransform; if (hrt != null) { hrt.anchorMin = Vector2.zero; hrt.anchorMax = Vector2.one; hrt.offsetMin = hrt.offsetMax = Vector2.zero; hrt.localScale = Vector3.one; }
            // Init: titleLabel = RoleModel.Title; celda i = nivel i+1.
            var title = t.Find("Title"); if (title != null && title.TryGetComponent<Text>(out var tt)) tt.text = model.role.title ?? model.role.rid;
            int unlocked = UnlockedLevel(model), selected = PreviewLevel(model, type != 0);
            for (int i = 0; i < 6; i++)
            {
                var cellGo = t.Find("BFStateCell_" + (i + 1)); if (cellGo == null) continue;
                int level = i + 1; var role = TryConstruct(model.role, level);
                // EXBFSelectionCell.Init: IsEX && TryConstruct ok -> UpdateRole(200,200), SetLock(unlocked < level), selectedObject = (preview == level); si no, la celda se desactiva.
                if (!IsEx(model.role) || role == null) { cellGo.SetActive(false); continue; }
                var cell = cellGo.transform;
                var cover = cell.Find("BFCover"); var icon = cell.Find("BFCover/BFIcon"); var ri = cell.Find("BFCover/RarityIcon");
                RecoveredRarity.Apply(rarity, cover != null ? cover.GetComponent<Image>() : null, ri != null ? ri.GetComponent<Image>() : null, role);
                if (icon != null && icon.TryGetComponent<RawImage>(out var raw) && role.icon != null) { icon.gameObject.SetActive(true); RecoveredVisibleBind.Defer(icon.gameObject, covers, role.icon, raw, new Vector2(200f, 200f)); }
                bool locked = unlocked < level;
                var lockGo = cell.Find("Lock"); if (lockGo != null) lockGo.gameObject.SetActive(locked);
                var tint = locked ? new Color(0.5f, 0.5f, 0.5f, 1f) : Color.white; // lockColor serializado (typetree) = (.5,.5,.5,1); tintGraphics = BFCover (Image) + BFIcon (RawImage)
                if (cover != null && cover.TryGetComponent<Image>(out var ci)) ci.color = tint;
                if (icon != null && icon.TryGetComponent<RawImage>(out var ir)) ir.color = tint;
                var sel = cell.Find("Selected"); if (sel != null) sel.gameObject.SetActive(selected == level);
                if (cellGo.TryGetComponent<Button>(out var b))
                {
                    b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.interactable = !locked;
                    int lv = level; b.onClick.AddListener(() => { st.Level = lv; Finish(st); }); // EditEXBFLevelDialog_OnClicked: Level = e.level; Dismiss
                }
            }
            var close = t.Find("CloseButton");
            if (close != null && close.TryGetComponent<Button>(out var cb)) { cb.interactable = true; cb.transition = Selectable.Transition.None; cb.onClick.RemoveAllListeners(); cb.onClick.AddListener(() => Finish(st)); } // closeButton -> Dismiss (Level queda -1)
            var mask = t.Find("MaskImage"); if (mask != null && mask.TryGetComponent<Button>(out var mb)) { mb.interactable = false; }
            Debug.Log("[BBPC.ExBf] dialogo abierto rid=" + model.role.rid + " type=" + type + " niveles=" + (model.role.ex_roles.Length + 1) + " desbloqueado=" + unlocked + " elegido=" + selected);
        }

        private static void Finish(DialogState st)
        {
            if (st.Closed) return; st.Closed = true;
            if (st.Root != null) { st.Root.SetActive(false); UnityEngine.Object.Destroy(st.Root); }
        }
    }

    // EXStateButton + EXLevelDisplay: boton "STYLE" con el icono del nivel (ex1..ex6). Refresh(null) lo oculta; Refresh(n) lo muestra con el sprite del nivel.
    public sealed class RecoveredExStateButton
    {
        private GameObject go; private Image level;
        public static RecoveredExStateButton Bind(Transform root, Action onClick)
        {
            if (root == null) return null;
            var b = new RecoveredExStateButton { go = root.gameObject };
            var lv = root.Find("EXLevel"); if (lv != null) b.level = lv.GetComponent<Image>();
            if (root.TryGetComponent<Button>(out var btn)) { btn.interactable = true; btn.transition = Selectable.Transition.None; btn.onClick.RemoveAllListeners(); if (onClick != null) btn.onClick.AddListener(() => onClick()); }
            b.go.SetActive(false);
            return b;
        }
        public void Refresh(int? exLevel)
        {
            if (go == null) return;
            if (!exLevel.HasValue) { go.SetActive(false); return; }
            go.SetActive(true);
            var sp = RecoveredExBf.ExSprite(exLevel.Value); if (sp != null && level != null) level.sprite = sp; // EXLevelDisplay.RefreshUI: TryGetValue(level) -> targetImage.sprite
        }
    }
}
