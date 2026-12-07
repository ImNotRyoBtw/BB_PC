using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // RoleCollectionButton._OnClick (VSNormalPanel/SeasonPanel RoleCollect) -> DialogTool.CreateRoleCollectionDialogForSeason -> PlayRoom.RemoteSeasonRoleCollectionDialog (SeasonRoleCollectionDialogBase).
    // Prefab remoto: dynamic config data.collection_info.<season.collection_id>.remote_prefab.android {url, md5} (p. ej. collect_s28 -> S28RoleDialogRemote); celdas = RoleDisplayCellRemote (RoleDisplayCell.Init).
    // Datos: GET role/collection?season_id&collection_id -> data.roles[] (CollectionModel: role, desc, open_url, type, count, reward). OwnedText = "<propios>/<total>" de collection_descriptor.rids (CollectionManager.GetOwnedAndMaxRoleCount).
    // RoleDisplayCell.Init: BFCover = role; getMethodText = desc (o I18N already_obtained si lo posees); GetButton = !poseido (tipo 2 CollectCharacters: sin boton); OwnedImage = poseido.
    // RoleExhibitionCell (CellObjects/<rid>): cellSprite[0]=_z (sin) / [1]=_a (poseido) segun el rol. No portado: UpgradeIcon (OwnRolesManager.GetUnlockType), accion de GetButton (open_url).
    public sealed class RecoveredRoleCollectDialog : MonoBehaviour
    {
        public sealed class CollectionJ { public CollectionItemJ[] roles; }
        public sealed class CollectionItemJ { public RecoveredServerRole role; public string desc, open_url; public int type, count; }
        private RecoveredFrontend frontend; private RecoveredCoverCache covers; private RecoveredUiData rarityCells; private RecoveredUiTree tree; private IDisposable wheel; private bool opening;
        public bool IsOpen => tree != null || opening;

        public void Initialize(RecoveredFrontend host)
        {
            frontend = host; covers = host.GetComponent<RecoveredCoverCache>() ?? host.gameObject.AddComponent<RecoveredCoverCache>();
            var source = Resources.Load<TextAsset>("RecoveredShop606/shop"); if (source != null) rarityCells = JsonUtility.FromJson<RecoveredUiData>(source.text);
        }
        public void Open() { if (!IsOpen) StartCoroutine(OpenRoutine()); }

        private static Dictionary<string, object> M(object o, string key) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(key, out v) ? v as Dictionary<string, object> : null; }

        private IEnumerator OpenRoutine()
        {
            opening = true;
            var se = frontend.Services != null ? frontend.Services.Season : null;
            string cid = null;
            if (se != null && !string.IsNullOrEmpty(se.raw)) { try { object o; if (RecoveredConfiguration.Parse(se.raw).Values.TryGetValue("collection_id", out o)) cid = o as string; } catch (Exception) { } }
            var dyn = frontend.Services != null && frontend.Services.DynamicConfiguration != null ? frontend.Services.DynamicConfiguration.Values : null;
            var info = dyn != null ? M(M(dyn, "collection_info"), cid ?? "") : null;
            if (se == null || cid == null || info == null) { Debug.LogWarning("[BBPC.RoleCollect] sin season/collection_id/collection_info (cid=" + cid + ")"); opening = false; yield break; }
            var rp = M(M(info, "remote_prefab"), "android"); string md5 = null, url = null, sceneName = null;
            if (rp != null) { object o; if (rp.TryGetValue("md5", out o)) md5 = o as string; if (rp.TryGetValue("url", out o)) url = o as string; }
            { var rpp = M(info, "remote_prefab"); object o; if (rpp != null && rpp.TryGetValue("name", out o)) sceneName = o as string; }
            var rids = new List<string>(); { var cd = M(info, "collection_descriptor"); object o; if (cd != null && cd.TryGetValue("rids", out o)) { var l = o as System.Collections.IEnumerable; if (l != null) foreach (var x in l) if (x is string) rids.Add((string)x); } }
            var page = frontend.Navigation.Pages[MainPage.Versus];
            try { wheel = RecoveredClaimLoading.Begin(page.Root.transform, frontend.PortraitCamera); } catch (Exception e) { Debug.LogWarning("[BBPC.RoleCollect] rueda: " + e.Message); }
            yield return RecoveredUiPacks.Ensure(new RemoteSongFile { md5 = md5, url = url }, new[] { sceneName, "RoleDisplayCellRemote" });
            string body = null;
            var pars = new Dictionary<string, string> { { "season_id", se.season_id.ToString(CultureInfo.InvariantCulture) }, { "collection_id", cid } };
            yield return frontend.Services.FetchObserved(RecoveredReadContracts.RoleCollection, v => body = v, pars);
            if (body != null) { try { System.IO.File.WriteAllText(System.IO.Path.Combine(Application.persistentDataPath, "role_collection_" + cid + ".json"), body); } catch { } }
            try { Build(sceneName, md5, rids, body); } catch (Exception e) { Debug.LogWarning("[BBPC.RoleCollect] Open fallo: " + e); Close(); }
            if (wheel != null) { wheel.Dispose(); wheel = null; }
            opening = false;
        }

        private HashSet<string> OwnedRids()
        {
            var h = new HashSet<string>(); var own = frontend.Account.ServerRoles; if (own == null) return h;
            if (own.default_bf != null) h.Add(own.default_bf.rid);
            if (own.bfs != null) foreach (var it in own.bfs) if (it != null && it.role != null) h.Add(it.role.rid);
            return h;
        }

        private void Build(string sceneName, string md5, List<string> rids, string body)
        {
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = md5 }); if (pack == null) { Debug.LogWarning("[BBPC.RoleCollect] " + RecoveredUiPacks.LastError); return; }
            tree = RecoveredRenameDialog.Build(frontend, md5, sceneName, 41); if (tree == null) return;
            RecoveredSoundManager.PlayOneShot("SE_Tap");
            var owned = OwnedRids(); int ownedCount = 0; foreach (var r in rids) if (owned.Contains(r)) ownedCount++;
            RecoveredRenameDialog.SetText(tree.Find("OwnedText") != null ? tree.Find("OwnedText").transform : null, ownedCount + "/" + rids.Count);
            var li = tree.Find("LoadingIndicator"); if (li != null) li.SetActive(false);
            // RoleExhibitionCell: sprite _a (poseido) / _z.
            foreach (var go in tree.Objects.Values)
            {
                if (go == null || go.transform.parent == null || go.transform.parent.name != "CellObjects" || !go.TryGetComponent<Image>(out var im)) continue;
                var s = Sprite(pack, go.name + (owned.Contains(go.name) ? "_a" : "_z")); if (s != null) im.sprite = s;
            }
            var close = tree.Find("CloseButton"); RecoveredRenameDialog.Wire(close, () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); Close(); });
            var contentGo = tree.Find("Content"); var scene = Array.Find(pack.scenes, s => s.name == "RoleDisplayCellRemote");
            CollectionJ cj = null; if (body != null) { try { cj = RecoveredReadContracts.Data<CollectionJ>(body); } catch (Exception e) { Debug.LogWarning("[BBPC.RoleCollect] role/collection: " + e.Message); } }
            int n = 0;
            if (contentGo != null) { var crt0 = (RectTransform)contentGo.transform; crt0.anchorMin = crt0.anchorMax = new Vector2(0f, 1f); crt0.pivot = new Vector2(0f, 1f); crt0.sizeDelta = new Vector2(800f, 30f + 11 * 186f); crt0.anchoredPosition = Vector2.zero; foreach (var lg in contentGo.GetComponents<LayoutGroup>()) lg.enabled = false; foreach (var fit in contentGo.GetComponents<ContentSizeFitter>()) fit.enabled = false; }
            if (contentGo != null && scene != null && cj != null && cj.roles != null)
                foreach (var it in cj.roles)
                {
                    if (it == null || it.role == null) continue;
                    var cell = RecoveredUiBuilder.Build(pack, scene, contentGo.transform, frontend.PortraitCamera); RecoveredUiBuilder.UseAuthoredLayoutRoot(cell, scene.name, contentGo.transform); cell.Root.SetActive(true); // el wrapper del builder (estirado) se sustituye por la raiz autorada de 740x151
                    FillCell(cell, it, owned.Contains(it.role.rid));
                    // Content: VerticalLayoutGroup (typetree: padding L30/T30, spacing 35, alineacion superior-centro); el builder no crea el layout, se coloca a mano (celda 151 de alto).
                    var le = cell.Root.GetComponent<LayoutElement>() ?? cell.Root.AddComponent<LayoutElement>(); le.ignoreLayout = true; // posicion manual (si el builder dejo un VerticalLayoutGroup en Content)
                    var crt = (RectTransform)cell.Root.transform; crt.anchorMin = crt.anchorMax = new Vector2(0f, 1f); crt.pivot = new Vector2(0f, 1f); crt.sizeDelta = new Vector2(740f, 151f); crt.localScale = Vector3.one; crt.anchoredPosition = new Vector2(30f, -(30f + n * (151f + 35f))); if (n == 0) { var cc = new Vector3[4]; crt.GetWorldCorners(cc); var cv = new Vector3[4]; ((RectTransform)contentGo.transform).GetWorldCorners(cv); Debug.Log("[BBPC.RoleCollect] celda0 corners=" + cc[0] + cc[2] + " content=" + cv[0] + cv[2]); } n++;
                }
            if (contentGo != null && n > 0) { var rt = (RectTransform)contentGo.transform; rt.sizeDelta = new Vector2(800f, 30f + n * (151f + 35f)); }
            Debug.Log("[BBPC.RoleCollect] abierto " + sceneName + " owned=" + ownedCount + "/" + rids.Count + " celdas=" + n);
        }

        private static Sprite Sprite(RecoveredUiData pack, string name) { foreach (var a in pack.assets) if (a.type == "Sprite" && a.name == name) return RecoveredUiBuilder.Asset<Sprite>(pack, a.id); return null; }

        private void FillCell(RecoveredUiTree cell, CollectionItemJ it, bool owned)
        {
            var cover = cell.Find("BFCover"); var icon = cell.Find("BFIcon"); var rarity = cell.Find("RarityIcon");
            if (cover != null)
            {
                cover.SetActive(true);
                if (icon != null && icon.TryGetComponent<RawImage>(out var raw) && it.role.icon != null) { icon.SetActive(true); var b = icon.GetComponent<RecoveredCoverBinding>() ?? icon.AddComponent<RecoveredCoverBinding>(); b.useAuthoredBox = true; b.Bind(covers, it.role.icon, raw, null, false, true); }
                RecoveredRarity.Apply(rarityCells, cover.GetComponent<Image>(), rarity != null ? rarity.GetComponent<Image>() : null, it.role, true);
            }
            var up = cell.Find("UpgradeIcon"); if (up != null) up.SetActive(false);
            var gm = cell.Find("GetMethodText"); RecoveredRenameDialog.SetText(gm != null ? gm.transform : null, owned ? RecoveredLocalization.Text("already_obtained", "Already obtained") : (it.desc ?? ""));
            var gb = cell.Find("GetButton"); if (gb != null) { gb.SetActive(!owned && it.type != 2); RecoveredRenameDialog.Wire(gb, () => Debug.Log("[BBPC.RoleCollect] GetButton open_url=" + it.open_url + " (sin accion portada)")); }
            var ow = cell.Find("OwnedImage"); if (ow != null) ow.SetActive(owned);
        }

        private void Close() { if (tree != null) { RecoveredRenameDialog.Close(tree); tree = null; } }
    }
}
