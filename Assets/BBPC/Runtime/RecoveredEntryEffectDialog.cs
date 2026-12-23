using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // EntryEffectShopDialog (lightdialog31, pack 82d7d286...). Fuente: Ghidra Pages/MainRoom/EntryEffect (Dialog/Cell/Model) + _global/EntryEffectManager.
    // Lista = [VIP, Quitar] (vmFixed) + [Rango] + goods de GET shop/goods/entryeffect (vmCanBeSorted), en filas de 4 (EntryEffectDisplayCellRow).
    // 2 slots: chosen[0] (efecto normal / rango / null=quitar) y chosen[1] (VIP). Tocar una celda propia solo PREVISUALIZA; "Use" fija el slot 0; el POST
    // role/config {mflag 64, entry_effects:[efid0,efid1]} sale al CERRAR (Dismiss -> ReportSelectionUpdate) si algun slot cambio. Compra: solo por clic + confirmacion.
    // Preview: RecoveredEntryEffectPlayer/Preview (bundle CDN animation{url,md5} convertido por EntryEffectWorker.exe). Pendiente: rol del usuario en el container y efectos de Rango/VIP (Resources).
    public static class RecoveredEntryEffectDialog
    {
        public const string PackMd5 = "82d7d28624433597b9792168e58087cd";
        public const string RankEfid = "__RANK_ENTRY__", VipEfid = "__VIP_ENTRY__";
        private static bool open;

        // Sin [Serializable]: se leen con DataContractJsonSerializer, que con ese atributo exige todos los campos (un campo ausente = SerializationException).
        public sealed class EffectModel { public string efid, title; public int type, rarity; public SongImage cover; public RemoteSongFile animation; }
        public sealed class EffectInfo { public EffectModel entry_effect; public bool owned; public int? original_price, discount_price; }
        public sealed class EffectList { public EffectInfo[] effects; public string description; }

        private sealed class VM
        {
            public string shipped; public int kind; // 0 quitar, 1 VIP, 2 rango, 3 goods
            public EffectModel model; public bool owned; public int price;
            public int rarity; public SongImage cover; public Sprite sprite; public string text = "", diamond = "";
            public int bg; // CellType: 0 quitar, 1 propio, 2 tienda
            public bool chosen, selected, isVip;
        }

        public static void Open(RecoveredFrontend f)
        {
            if (open || f == null) return;
            f.StartCoroutine(new Session(f).Run());
        }

        private static Transform Deep(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++) { var r = Deep(root.GetChild(i), name); if (r != null) return r; }
            return null;
        }

        private sealed class Session
        {
            private readonly RecoveredFrontend f; private RecoveredUiTree tree; private RecoveredUiData pack, rarityData;
            private RecoveredCoverCache covers; private readonly List<VM> vms = new List<VM>(); private readonly List<GameObject> rows = new List<GameObject>();
            private readonly List<GameObject> cells = new List<GameObject>();
            private readonly string[] chosenEf = new string[2], origEf = new string[2];
            private int selectedIdx = -1, chosenIdx = -1; private string description = "";
            private Transform root, content, preview;
            private Text diamondsText, inUse, vipEquipText; private GameObject chooseButton, vipParent, buyVip, equipVip;
            private string equipStr, unequipStr;

            public Session(RecoveredFrontend frontend) { f = frontend; }

            public IEnumerator Run()
            {
                open = true;
                string body = null; bool done = false;
                f.StartCoroutine(f.Services.GetEntryEffects(b => { body = b; done = true; }));
                while (!done) yield return null;
                EffectList list = null;
                if (body != null) { try { list = RecoveredReadContracts.Data<EffectList>(body); } catch (Exception e) { Debug.LogWarning("[BBPC.EntryEffect] respuesta invalida: " + e.Message); } }
                if (list == null || list.effects == null) { Debug.LogWarning("[BBPC.EntryEffect] sin lista de efectos (estado=" + f.Services.Status + ")"); open = false; yield break; }
                description = list.description ?? "";
                tree = RecoveredRenameDialog.Build(f, PackMd5, "EntryEffectShopDialog", 900);
                if (tree == null) { open = false; yield break; }
                pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = PackMd5 });
                var rs = Resources.Load<TextAsset>("RecoveredSkins606/skins"); rarityData = rs != null ? JsonUtility.FromJson<RecoveredUiData>(rs.text) : pack;
                covers = f.GetComponent<RecoveredCoverCache>() ?? f.gameObject.AddComponent<RecoveredCoverCache>();
                root = tree.Root.transform;
                foreach (var cv in root.GetComponentsInChildren<Canvas>(true)) if (cv.name == "FrontCanvas") cv.sortingOrder = 901; // BackCanvas (preview) debajo de FrontCanvas (lista/botones)
                equipStr = RecoveredLocalization.Text("entryeffect_use", "Use"); unequipStr = RecoveredLocalization.Text("entryeffect_using", "In use");
                Setup(list);
                Debug.Log("[BBPC.EntryEffect] dialogo abierto efectos=" + list.effects.Length + " slots=[" + (chosenEf[0] ?? "null") + "," + (chosenEf[1] ?? "null") + "]");
            }

            private void Setup(EffectList list)
            {
                var user = f.Account.ServerProfile != null ? f.Account.ServerProfile.user : null;
                var eff = user != null ? user.entry_effects : null;
                for (int i = 0; i < 2; i++) { var e = eff != null && i < eff.Length ? eff[i] : null; chosenEf[i] = e != null ? e.efid : null; origEf[i] = chosenEf[i]; }
                bool isVip = f.Services.WealthVerified && f.Account.Wealth != null && f.Account.Wealth.vip > 0;
                // EntryEffectCellViewModel(BuiltInCellType): 1 = VIP, 0 = quitar, 2 = rango.
                vms.Add(new VM { kind = 1, shipped = "vip", isVip = true, owned = isVip, bg = isVip ? 1 : 2, text = "VIP", sprite = RecoveredUiPacks.Find(pack, "EntryEffect_VIP_Icon") ?? Resources.Load<Sprite>("Recovered606/Sprites/EntryEffect_VIP_Icon"), chosen = chosenEf[1] == VipEfid, model = new EffectModel { efid = VipEfid } });
                vms.Add(new VM { kind = 0, owned = true, bg = 0, chosen = chosenEf[0] == null });
                int rank = RankOf(user);
                vms.Add(new VM { kind = 2, shipped = RankShipped(rank), owned = true, bg = 1, text = RecoveredLocalization.Text("owned_shop", "Owned"), rarity = RankRarity(rank), sprite = Resources.Load<Sprite>("Recovered606/Sprites/" + RankSpriteName(rank)), chosen = chosenEf[0] == RankEfid, model = new EffectModel { efid = RankEfid } });
                foreach (var info in list.effects)
                {
                    if (info == null || info.entry_effect == null) continue;
                    var m = info.entry_effect;
                    int price = info.original_price ?? info.discount_price ?? 0;
                    vms.Add(new VM { kind = 3, model = m, owned = info.owned, price = price, rarity = m.rarity, cover = m.cover, bg = info.owned ? 1 : 2, text = RecoveredLocalization.Text("owned_shop", "Owned"), diamond = info.owned ? "" : price.ToString(), chosen = chosenEf[0] == m.efid });
                }
                for (int i = 0; i < vms.Count; i++) if (!vms[i].isVip && vms[i].chosen) { chosenIdx = i; break; }
                selectedIdx = chosenIdx;
                if (selectedIdx >= 0) vms[selectedIdx].selected = true;
                // Contenido
                var scroll = Deep(root, "ShopScrollView"); var sr = scroll != null ? scroll.GetComponent<ScrollRect>() : null; content = sr != null ? sr.content : null;
                rowScene = Array.Find(pack.scenes, sc => sc.name == "EntryEffectDisplayCellRow");
                // Shop/Parent = FixSizedScrollerSlider: la barra solo existe si la lista no cabe.
                var bar = scroll != null && scroll.parent != null ? scroll.parent.Find("Slider") : null; if (sr != null && bar != null && bar.TryGetComponent<Slider>(out var barSlider)) scroll.parent.gameObject.AddComponent<RecoveredScrollerSlider>().Init(sr, barSlider);
                if (content == null || rowScene == null) { Debug.LogWarning("[BBPC.EntryEffect] falta ShopScrollView/EntryEffectDisplayCellRow"); }
                else BuildRows();
                // Cabecera / botones
                var dp = Deep(root, "DiamondsText"); diamondsText = dp != null ? dp.GetComponent<Text>() : null;
                if (diamondsText != null) diamondsText.text = f.Account.Wealth != null ? f.Account.Wealth.diamond.ToString() : "0";
                RecoveredRenameDialog.Wire(Deep(root, "CloseButton") != null ? Deep(root, "CloseButton").gameObject : null, Dismiss);
                RecoveredRenameDialog.Wire(Deep(root, "AddButton") != null ? Deep(root, "AddButton").gameObject : null, () => Debug.Log("[BBPC.EntryEffect] AddButton: DiamondPurchase no portado (sin accion)"));
                RecoveredRenameDialog.Wire(Deep(root, "ExplainButton") != null ? Deep(root, "ExplainButton").gameObject : null, () => { Debug.Log("[BBPC.EntryEffect] ExplainButton: SeasonDisplayDetailDialog (description=" + description.Length + " chars)"); RecoveredDetailDialog.Show(f, description, 950); }); // EntryEffectShopDialog.<Start>b__29_1: Tracker show_introduction + CreateDisplayDetailDialog(description)
                RecoveredRenameDialog.Wire(Deep(root, "SortButton") != null ? Deep(root, "SortButton").gameObject : null, () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); sortMethod = (sortMethod + 1) % 2; SetSortText(); SortAndRebuild(); }); // <Start>b__29_0: SE_Tap, sortMethod+1 % n, SortViewModels, SetSortButtonDisplay
                SetSortText();
                var title = Deep(root, "EntryEffectStoreText"); if (title != null) RecoveredRenameDialog.SetText(title, RecoveredLocalization.Text("entry_effect", "Entry Effect") /* la tabla trae entry_effect_shop = "" (titulo en blanco); la foto 04-05-54 muestra "Entry Effect" */);
                chooseButton = Deep(root, "ChooseButton") != null ? Deep(root, "ChooseButton").gameObject : null;
                vipParent = Deep(root, "VIP Parent") != null ? Deep(root, "VIP Parent").gameObject : null;
                buyVip = Deep(root, "BuyVIPButton") != null ? Deep(root, "BuyVIPButton").gameObject : null;
                equipVip = Deep(root, "EquipButton") != null ? Deep(root, "EquipButton").gameObject : null;
                var inUseT = Deep(root, "InUse"); inUse = inUseT != null ? inUseT.GetComponent<Text>() : null;
                var evt = equipVip != null ? Deep(equipVip.transform, "Text") : null; vipEquipText = evt != null ? evt.GetComponent<Text>() : null;
                RecoveredRenameDialog.Wire(chooseButton, UseSelected);
                RecoveredRenameDialog.Wire(buyVip, () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); RecoveredBattlePassVipDialog.Open(f, f.transform); }); // <Start>b__29_3: CreateVIPDialog("entry_effect_shop")
                RecoveredRenameDialog.Wire(equipVip, FlipVip);
                // Preview (BackCanvas/.../Preview): el original instancia RoleDecorContainer con el rol y el efecto animado; aqui la portada del efecto.
                var rdc = Deep(root, "RoleDecorContainer"); if (rdc != null) rdc.gameObject.SetActive(false);
                preview = Deep(root, "Preview");
                RefreshAll();
            }

            private UiScene rowScene; private int sortMethod; private List<VM> vmsDefault;
            // SortViewModels: vmFixed (VIP, quitar, rango) + vmCanBeSorted ordenado; metodo 0 = order_by_default, 1 = order_by_rarity (OrderByDescending(rarity), estable).
            private void SortAndRebuild()
            {
                if (vmsDefault == null) vmsDefault = new List<VM>(vms);
                VM sel = selectedIdx >= 0 ? vms[selectedIdx] : null, cho = chosenIdx >= 0 ? vms[chosenIdx] : null;
                var fixedPart = vmsDefault.FindAll(v => v.kind != 3); var tail = vmsDefault.FindAll(v => v.kind == 3);
                if (sortMethod == 1) { var idx = new List<int>(); for (int i = 0; i < tail.Count; i++) idx.Add(i); idx.Sort((x, y) => tail[x].rarity != tail[y].rarity ? tail[y].rarity.CompareTo(tail[x].rarity) : x.CompareTo(y)); var t2 = new List<VM>(); foreach (var i in idx) t2.Add(tail[i]); tail = t2; }
                vms.Clear(); vms.AddRange(fixedPart); vms.AddRange(tail);
                selectedIdx = sel != null ? vms.IndexOf(sel) : -1; chosenIdx = cho != null ? vms.IndexOf(cho) : -1;
                foreach (var rw in rows) if (rw != null) UnityEngine.Object.Destroy(rw);
                rows.Clear(); cells.Clear();
                if (content != null && rowScene != null) BuildRows();
                RefreshAll();
            }

            private void BuildRows()
            {
                for (int start = 0; start < vms.Count; start += 4)
                {
                    var row = RecoveredUiBuilder.Build(pack, rowScene, content, f.PortraitCamera); row.Root.SetActive(true); rows.Add(row.Root);
                    var rrt = (RectTransform)row.Root.transform; rrt.anchorMin = new Vector2(0f, 1f); rrt.anchorMax = new Vector2(1f, 1f); rrt.sizeDelta = new Vector2(0f, 212f); rrt.anchoredPosition = new Vector2(0f, -106f); // fila a todo el ancho del scroll (el prefab trae 1233 fijo)
                    var le = row.Root.GetComponent<LayoutElement>() ?? row.Root.AddComponent<LayoutElement>(); le.preferredHeight = 212f; le.minHeight = 212f; // rect authored del prefab de fila (alto 212)
                    for (int c = 0; c < 4; c++)
                    {
                        var cell = Deep(row.Root.transform, "Cell" + (c + 1)); if (cell == null) continue;
                        int idx = start + c; if (idx >= vms.Count) { cell.gameObject.SetActive(false); continue; }
                        cells.Add(cell.gameObject); int captured = idx; InitCell(cell.gameObject, vms[idx]);
                        RecoveredRenameDialog.Wire(cell.gameObject, () => OnCell(captured));
                    }
                }
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)content);
                f.StartCoroutine(FixLayout());
            }

            // Tras el primer layout el "parent" de cada fila (HorizontalLayoutGroup de 4 celdas, ancla centro) queda 202.5 u a la derecha: el prefab de fila trae 1233 de ancho
            // authored y el builder fija su posicion con ese ancho. Se recoloca al centro real de la fila (el original instancia la fila con el ancho del scroller).
            private IEnumerator FixLayout()
            {
                yield return null; yield return null;
                foreach (var rw in rows) if (rw != null) { var pr = Deep(rw.transform, "parent") as RectTransform; if (pr != null) pr.position = new Vector3(rw.transform.position.x, pr.position.y, pr.position.z); }
            }

            // VSRankModel.GetRank del season actual; sin rank_info el VS usa 100 (Bronze), igual que RecoveredVsHome.ApplyRank.
            private int RankOf(RecoveredServerUser u) { var se = f.Services.Season; return se != null && se.has_rank_info ? se.player_rank : 100; }
            // EntryEffectManager.GetRankRarity: rank<400 -> 10 (0xa); 400..599 -> 20 (0x14); >=600 -> 30 (0x1e).
            private static int RankRarity(int rank) { return rank >= 400 ? (rank < 600 ? 20 : 30) : 10; }
            // EntryEffectManager.GetRankCover: Resources RankIcon/Ranks/<Nombre> (<700) o RankIcon/<7|8|9> (>=700).
            private static string RankSpriteName(int rank)
            {
                if (rank >= 700) return rank == 700 ? "RankIcon_8" : rank == 800 ? "RankIcon_9" : "RankIcon_7";
                string n = rank == 100 ? "Bronze" : rank == 200 ? "Silver" : rank == 300 ? "Gold" : rank == 400 ? "Platinum" : rank == 500 ? "Diamond" : rank == 550 ? "Crown" : rank == 600 ? "Master" : "Bronze";
                return "RankMic_" + n;
            }

            // EntryEffectManager.CheckLocal: Resources EntryEffect/Rank/<nombre> (Ranks enum: 100 Bronze .. 600 Master, 700 Legend, 800 BeatGod).
            private static string RankShipped(int rank) { return rank == 100 ? "bronze" : rank == 200 ? "silver" : rank == 300 ? "gold" : rank == 400 ? "platinum" : rank == 500 ? "diamond" : rank == 550 ? "crown" : rank == 600 ? "master" : rank == 700 ? "legend" : rank == 800 ? "beatgod" : "bronze"; }

            private Transform C(GameObject cell, string path) { return Deep(cell.transform, path); }

            private void InitCell(GameObject cell, VM vm)
            {
                var cover = C(cell, "BFCover"); var icon = C(cell, "BFIcon"); var forced = C(cell, "Forced"); var ri = C(cell, "RarityIcon");
                var up = C(cell, "UpgradeIcon"); if (up != null) up.gameObject.SetActive(false);
                var fimg = forced != null ? forced.GetComponent<Image>() : null;
                if (vm.sprite != null)
                {
                    if (cover != null) cover.gameObject.SetActive(true);
                    if (fimg != null) { fimg.enabled = true; fimg.sprite = vm.sprite; }
                    if (icon != null) icon.gameObject.SetActive(false);
                    ApplyQuality(cover, ri, vm.rarity);
                }
                else if (vm.cover == null)
                {
                    if (cover != null) cover.gameObject.SetActive(false);
                    if (fimg != null) fimg.enabled = false;
                }
                else
                {
                    if (cover != null) cover.gameObject.SetActive(true);
                    if (fimg != null) fimg.enabled = false;
                    if (icon != null && icon.TryGetComponent<RawImage>(out var raw)) RecoveredVisibleBind.Defer(icon.gameObject, covers, vm.cover, raw, new Vector2(140f, 140f));
                    ApplyQuality(cover, ri, vm.rarity);
                }
                var vip = C(cell, "VIPIcon"); if (vip != null && vip.TryGetComponent<Image>(out var vimg)) vimg.enabled = vm.isVip;
                RefreshCell(cell, vm);
            }

            private void ApplyQuality(Transform cover, Transform ri, int rarity)
            {
                bool on = rarity != 0;
                if (ri != null) ri.gameObject.SetActive(on);
                if (on) RecoveredRarity.Apply(rarityData, cover != null ? cover.GetComponent<Image>() : null, ri != null ? ri.GetComponent<Image>() : null, new RecoveredServerRole { rarity_v2 = rarity });
            }

            // Init b__1 (fondo por tipo / seleccion), b__2 (Selected = elegido), b__3 (hint oculto si elegido), b__5 (precio vs hint).
            private void RefreshCell(GameObject cell, VM vm)
            {
                if (cell == null) return;
                if (cell.TryGetComponent<Image>(out var bg))
                {
                    string n = vm.selected ? (vm.bg == 0 ? "quxiao-xz" : "xuanzhong_xin") : vm.bg == 0 ? "quxiao" : vm.bg == 1 ? "yiyongyou" : "shangpindi";
                    var s = RecoveredUiPacks.Find(pack, n); if (s != null) bg.sprite = s;
                }
                var sel = C(cell, "Selected"); if (sel != null) sel.gameObject.SetActive(vm.chosen);
                var hint = C(cell, "HintText"); bool noPrice = string.IsNullOrEmpty(vm.diamond);
                if (hint != null) { RecoveredRenameDialog.SetText(hint, vm.text); hint.gameObject.SetActive(noPrice && !vm.chosen); }
                var dd = C(cell, "DiamondDisplay"); if (dd != null) dd.gameObject.SetActive(!noPrice);
                var dt = C(cell, "DiamondText"); if (dt != null) RecoveredRenameDialog.SetText(dt, vm.diamond);
            }

            private void SetSortText()
            {
                var sb = Deep(root, "SortButton"); var sortText = sb != null ? Deep(sb, "Text") : null;
                if (sortText != null) RecoveredRenameDialog.SetText(sortText, sortMethod == 0 ? RecoveredLocalization.Text("order_by_default", "Default") : RecoveredLocalization.Text("order_by_rarity", "Rarity"));
            }

            private void RefreshAll()
            {
                for (int i = 0; i < cells.Count && i < vms.Count; i++) RefreshCell(cells[i], vms[i]);
                var vm = selectedIdx >= 0 && selectedIdx < vms.Count ? vms[selectedIdx] : null;
                bool vipSel = vm != null && vm.isVip;
                if (chooseButton != null) chooseButton.SetActive(vm != null && !vipSel && chosenIdx != selectedIdx);
                if (inUse != null) inUse.gameObject.SetActive(vm != null && !vipSel && chosenIdx == selectedIdx);
                if (vipParent != null) vipParent.SetActive(vipSel);
                if (vipSel)
                {
                    if (buyVip != null) buyVip.SetActive(!vm.owned);
                    if (equipVip != null) equipVip.SetActive(vm.owned);
                    if (vipEquipText != null) vipEquipText.text = chosenEf[1] == VipEfid ? unequipStr : equipStr;
                }
                ShowPreview(vm);
            }

            // RoleModel del BF equipado (OwnRolesManager: Profile.bf entre own bfs, o el default): mismo origen que la pantalla de skins.
            // LoadRoleWithDecor del dialogo (0x2A52F20): copia de UserModel.BattleBFs[0] (0x48), el primer rol del equipo de VS; si falta se usa el BF equipado.
            private RecoveredServerRole EquippedBf()
            {
                var su = f.Account.ServerProfile != null ? f.Account.ServerProfile.user : null; var first = su != null && su.battle_bfs != null && su.battle_bfs.Length > 0 ? su.battle_bfs[0] : null;
                var own = f.Account.ServerRoles; if (own == null) return first;
                string rid = first != null && !string.IsNullOrEmpty(first.rid) ? first.rid : f.Account.Profile != null ? f.Account.Profile.bf : null;
                if (!string.IsNullOrEmpty(rid) && own.bfs != null) foreach (var r in own.bfs) if (r != null && r.role != null && r.role.rid == rid) return r.role;
                return own.default_bf;
            }

            // EntryEffectShopDialog.SetDisplay / SelectAsPreviewHandler / PurchasedHandler -> BeginPlayEntryEffectAsync -> RoleDecorEntryEffectSequencePart.PlayEntryEffectsAsync(displayDataSource):
            // reproduce el bundle del efecto (CDN, animation.url/md5) en el RoleDecorContainer del dialogo. Efectos de Rango/VIP (Resources) y el rol del usuario: pendientes (ESTADO_PORT).
            private RecoveredEntryEffectPreview eePreview; private string previewKey = null;
            private void ShowPreview(VM vm)
            {
                if (preview == null) return;
                if (eePreview == null) { eePreview = RecoveredEntryEffectPreview.Create(preview, new Vector2(-175f, 54f)); var su = f.Account.ServerProfile != null ? f.Account.ServerProfile.user : null; eePreview.UserRole = EquippedBf() ?? (su != null ? su.bf : null); }
                RemoteSongFile anim = vm != null && vm.kind == 3 && vm.model != null ? vm.model.animation : null;
                if (vm != null && vm.kind == 3 && anim == null) Debug.LogWarning("[BBPC.EntryEffect] " + vm.model.efid + " sin descriptor animation");
                string key = anim != null ? anim.md5 : vm != null ? vm.shipped : null;
                if ((key ?? "") == previewKey) return; // Use/VIP no relanzan la animacion; solo cambiar de efecto (SelectAsPreviewHandler)
                previewKey = key ?? "";
                if (anim != null) eePreview.Show(anim, false); else if (vm != null && vm.shipped != null) eePreview.ShowShipped(vm.shipped, false); else eePreview.ShowRoleOnly();
            }

            // EntryEffectDisplayCell.<Awake>b__22_0.
            private void OnCell(int idx)
            {
                var vm = vms[idx];
                RecoveredSoundManager.PlayOneShot("SE_Tap"); // EntryEffectDisplayCell.<Awake>b__22_0
                previewKey = ""; // SelectAsPreviewHandler: CancelLoadAllEntryEffects + replay aunque sea el mismo slot
                if (vm.isVip) { Select(idx); return; }
                if (vm.owned) { Select(idx); return; }
                if (Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_EE_TEST") == "1") { Debug.Log("[BBPC.EntryEffect] BBPC_EE_TEST: previsualiza sin comprar " + vm.model.efid); Select(idx); return; }
                AskPurchase(idx);
            }

            private void Select(int idx)
            {
                foreach (var v in vms) v.selected = false;
                selectedIdx = idx; vms[idx].selected = true; RefreshAll();
            }

            // MakePreviewedAsChosen: slot 0 = efid del seleccionado (null para "quitar").
            private void UseSelected()
            {
                if (selectedIdx < 0) return; var vm = vms[selectedIdx]; if (vm.isVip) return;
                foreach (var v in vms) if (!v.isVip) v.chosen = false;
                vm.chosen = true; chosenIdx = selectedIdx; chosenEf[0] = vm.kind == 0 ? null : vm.model.efid; RefreshAll();
            }

            private void FlipVip()
            {
                var v = vms[0]; v.chosen = !v.chosen; chosenEf[1] = v.chosen ? VipEfid : null; RefreshAll();
            }

            // BuyEntryEffectInquiryDialog: PriceText + portada, Cancel/Close cierran, Done compra (POST solo con este clic).
            private void AskPurchase(int idx)
            {
                var vm = vms[idx];
                var t = RecoveredRenameDialog.Build(f, PackMd5, "BuyEntryEffectInquiryDialog", 950); if (t == null) return;
                var tr = t.Root.transform;
                RecoveredRenameDialog.SetText(Deep(tr, "PriceText"), vm.price.ToString());
                var raw = Deep(tr, "RawImage"); if (raw != null && raw.TryGetComponent<RawImage>(out var ri) && vm.cover != null) RecoveredVisibleBind.Defer(raw.gameObject, covers, vm.cover, ri, new Vector2(300f, 300f));
                Action close = () => RecoveredRenameDialog.Close(t);
                RecoveredRenameDialog.Wire(Deep(tr, "CancelButton") != null ? Deep(tr, "CancelButton").gameObject : null, close);
                RecoveredRenameDialog.Wire(Deep(tr, "CloseButton") != null ? Deep(tr, "CloseButton").gameObject : null, close);
                RecoveredRenameDialog.Wire(Deep(tr, "DoneButton") != null ? Deep(tr, "DoneButton").gameObject : null, () =>
                {
                    close();
                    int have = f.Account.Wealth != null ? f.Account.Wealth.diamond : 0;
                    if (have < vm.price) { Debug.Log("[BBPC.EntryEffect] diamantes insuficientes (" + have + " < " + vm.price + "): InquiryAppendDiamond no portado"); return; }
                    f.StartCoroutine(Buy(idx));
                });
            }

            private IEnumerator Buy(int idx)
            {
                var vm = vms[idx]; bool ok = false;
                yield return f.Services.PurchaseEntryEffect(vm.model.efid, vm.price, r => ok = r);
                Debug.Log("[BBPC.EntryEffect] compra " + vm.model.efid + " ok=" + ok);
                if (!ok || root == null) yield break;
                // EntryEffectDisplayCell.RequestPurchaseEntryEffect: DiamondText = "", Model.Owned = true, BGType = 1, PurchasedHandler (previsualiza y elige).
                vm.owned = true; vm.diamond = ""; vm.bg = 1;
                selectedIdx = idx; foreach (var v in vms) v.selected = false; vm.selected = true; UseSelected();
            }

            // Dismiss: si algun slot cambio, ReportSelectionUpdate -> UpdateEntryEffectAsync.
            private void Dismiss()
            {
                RecoveredRenameDialog.Close(tree); open = false;
                if (chosenEf[0] == origEf[0] && chosenEf[1] == origEf[1]) { Debug.Log("[BBPC.EntryEffect] cerrado sin cambios (no se envia role/config)"); return; }
                string Q(string s) { return s == null ? "null" : "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""; }
                string json = "{\"client_id\":\"" + Guid.NewGuid().ToString("N") + "\",\"mflag\":64,\"entry_effects\":[" + Q(chosenEf[0]) + "," + Q(chosenEf[1]) + "]}";
                if (Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_DRYRUN_TEAM") == "1") { Debug.Log("[BBPC.EntryEffect] DRYRUN POST role/config body=" + json + " (sin POST)"); return; }
                f.StartCoroutine(f.Services.PostEntryEffects(json, ok => Debug.Log("[BBPC.EntryEffect] guardado=" + ok)));
            }
        }
    }
}
