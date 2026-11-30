using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // RecordDialog (RecordButton "My Record" del panel VS). Prefab original Assets/VersusBattle/Prefabs/Dialog/RecordDialog (bundle dialog_assets_all_5d6a7e2b del APK),
    // convertido con UiPackWorker a StreamingAssets/Recovered606/UiPacks/7ecbb6f4... Sin endpoint propio: el original no hace ninguna peticion al pulsar el boton (LogReal606 l.7105-7117),
    // usa VSGameManager.Season (GET battle/season: title, record.wins/fails/boss_assault_kills/divinity_display_times, record.max_rank_info).
    // RecordDialog.RefreshData (Ghidra 0x273A760): titleText = "vs_season_num"(season_id) [+ "-" + title]; rankImageComponent.SetText(max_rank_info.rank_num); AssaultKillsText/DivinityDisplayTimesText visibles si > 0
    // ("vs_assault_kills"/"vs_divinity_times"); playText = wins+fails, winText = wins, failText = fails; PlayerRawImage = cover del rol 0 del equipo VS (oculto hasta cargar); RefreshMaxRankImage(max_rank_info).
    // No portado: particulas de RankEffectController (sin runtime ParticleSystem); NameBox: nombre + marco equipado; el clan (GuildParent, fuera) no se muestra: el port no tiene modelo de clan (NameBoxComponent.RefreshGuild usa GuildPlayerIntroModel).
    public sealed class RecoveredRecordDialog : MonoBehaviour
    {
        public const string PackMd5 = "7ecbb6f452d964c9e158ced1f60164cd";
        private RecoveredFrontend frontend; private RecoveredCoverCache covers; private RecoveredUiTree tree; private IDisposable wheel; private bool opening;
        public bool IsOpen => tree != null || opening;

        public void Initialize(RecoveredFrontend host) { frontend = host; covers = host.GetComponent<RecoveredCoverCache>() ?? host.gameObject.AddComponent<RecoveredCoverCache>(); }

        public void Open() { if (!IsOpen) StartCoroutine(OpenRoutine()); }

        private IEnumerator OpenRoutine()
        {
            opening = true;
            var se = frontend.Services != null ? frontend.Services.Season : null;
            if (se == null) { Debug.LogWarning("[BBPC.Record] sin season: no se abre"); opening = false; yield break; }
            var page = frontend.Navigation.Pages[MainPage.Versus];
            try { wheel = RecoveredClaimLoading.Begin(page.Root.transform, frontend.PortraitCamera); } catch (Exception e) { Debug.LogWarning("[BBPC.Record] rueda: " + e.Message); }
            yield return null; // deja pintar la rueda antes de cargar el pack
            try { Build(page, se); }
            catch (Exception e) { Debug.LogWarning("[BBPC.Record] Open fallo: " + e); Destroy_(); }
            if (wheel != null) { wheel.Dispose(); wheel = null; }
            opening = false;
        }

        private void Build(RecoveredUiTree page, RecoveredSeasonData se)
        {
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = PackMd5 });
            if (pack == null) { Debug.LogWarning("[BBPC.Record] " + RecoveredUiPacks.LastError); return; }
            var scene = Array.Find(pack.scenes, s => s.name == "RecordDialog");
            if (scene == null) { Debug.LogWarning("[BBPC.Record] escena RecordDialog ausente"); return; }
            tree = RecoveredUiBuilder.Build(pack, scene, page.Root.transform, frontend.PortraitCamera);
            tree.Root.transform.SetAsLastSibling();
            // "Canvas" es un Canvas con RectTransform de tamano 0 (pantalla completa en el original): se estira sobre el contenedor.
            var cgo = tree.Find("Canvas");
            if (cgo != null)
            {
                cgo.transform.SetParent(tree.Root.transform, false);
                if (cgo.TryGetComponent<Canvas>(out var cv)) { cv.overrideSorting = true; cv.sortingOrder = 40; }
                var r = (RectTransform)cgo.transform; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one; r.localPosition = new Vector3(r.localPosition.x, r.localPosition.y, 0);
            }
            var authored = tree.Find("RecordDialog"); if (authored != null && authored != tree.Root) authored.SetActive(false);
            foreach (var go in tree.Objects.Values) { if (go == null) continue; if (go.name == "EmoticonComponent" || go.name == "FriendButton") go.SetActive(false); } // emoji/amigos del NameBox: no aplican al propio jugador
            var close = tree.Find("Close");
            if (close != null && close.TryGetComponent<Button>(out var cb)) { cb.interactable = true; cb.transition = Selectable.Transition.None; cb.onClick.RemoveAllListeners(); cb.onClick.AddListener(Destroy_); }
            RefreshData(se);
            Debug.Log("[BBPC.Record] abierto season=" + se.season_id + " wins=" + se.wins + " fails=" + se.fails + " max=" + se.max_rank + "/" + se.max_level);
        }

        private Text T(string name, string parent = null)
        {
            foreach (var go in tree.Objects.Values)
            {
                if (go == null || go.name != name || !go.TryGetComponent<Text>(out var t)) continue;
                if (parent == null || (go.transform.parent != null && go.transform.parent.name == parent)) return t;
            }
            return null;
        }

        private static string Fmt(string key, string fallback, int value) { return RecoveredLocalization.Text(key, fallback).Replace("_$$_", value.ToString(System.Globalization.CultureInfo.InvariantCulture)); }

        // RecordDialog.RefreshData.
        private void RefreshData(RecoveredSeasonData se)
        {
            // RankHelper.GetTitleI18NText(season_id, title): "vs_season_num" [+ "-" + title].
            string title = Fmt("vs_season_num", "Season _$$_", se.season_id); if (!string.IsNullOrEmpty(se.title)) title += "-" + se.title;
            var tt = T("TitleText"); if (tt != null) { tt.supportRichText = false; tt.text = title; }
            ApplyRankText(se.max_rank_num);
            var ak = T("AssaultKillsText"); if (ak != null) { ak.gameObject.SetActive(se.assault_kills > 0); if (se.assault_kills > 0) ak.text = Fmt("vs_assault_kills", "Kills as Boss: _$$_", se.assault_kills); }
            var dv = T("DivinityDisplayTimesText"); if (dv != null) { dv.gameObject.SetActive(se.divinity_times > 0); if (se.divinity_times > 0) dv.text = Fmt("vs_divinity_times", "Divinity revealed to _$$_", se.divinity_times); }
            var p = T("TimesText", "PlayText"); if (p != null) p.text = (se.wins + se.fails).ToString();
            var w = T("TimesText", "WinText"); if (w != null) w.text = se.wins.ToString();
            var f = T("TimesText", "LoseText"); if (f != null) f.text = se.fails.ToString();
            RecoveredFrontend.ApplyProfileName(tree, frontend.Account.Profile != null ? frontend.Account.Profile.screen_name : "");
            // NameBoxComponent.RefreshBorder(UserNameManager box): marco equipado (name_box.fore_box) sobre el Image del NameBox.
            var box = tree.Find("NameBoxComponent");
            if (box != null && box.TryGetComponent<Image>(out var boxImg)) { var bb = box.GetComponent<RecoveredCoverBinding>() ?? box.AddComponent<RecoveredCoverBinding>(); var pu = frontend.Account.ServerProfile != null ? frontend.Account.ServerProfile.user : null; bb.BindLocalSprite(covers, pu != null && pu.name_box != null ? pu.name_box.fore_box : null, boxImg); }
            LoadCover();
            RefreshMaxRankImage(se);
        }

        // RankImageComponent.SetText(num): num < 1 oculta NumText (GodImage).
        private void ApplyRankText(int num)
        {
            var nt = T("NumText"); if (nt == null) return;
            nt.gameObject.SetActive(num > 0); if (num > 0) nt.text = num.ToString();
        }

        // RecordDialog.LoadTexture: portada del rol 0 del equipo VS (GetSelectedRole(0)); PlayerRawImage oculto hasta cargar.
        private void LoadCover()
        {
            var go = tree.Find("PlayerRawImage"); if (go == null || !go.TryGetComponent<RawImage>(out var raw)) return;
            go.SetActive(false);
            var role = SelectedRole0(); if (role == null || role.icon == null) return;
            go.SetActive(true); raw.enabled = false;
            var binding = go.GetComponent<RecoveredCoverBinding>() ?? go.AddComponent<RecoveredCoverBinding>(); binding.fitBox = new Vector2(400, 275); binding.Bind(covers, role.icon, raw, null, true, true); // b__0: textura -> tamano que cabe en 400x275
        }

        // VSTeamRolesManager.GetSelectedRole(0): battle_bfs[0] del perfil; vacio -> BF equipado; "__DEFAULT_BF__"/null -> BF por defecto.
        private RecoveredServerRole SelectedRole0()
        {
            var prof = frontend.Account.ServerProfile; var own = frontend.Account.ServerRoles; if (prof == null || prof.user == null) return null;
            var u = prof.user; string rid = null;
            if (u.battle_bfs != null && u.battle_bfs.Length > 0) rid = u.battle_bfs[0] != null ? u.battle_bfs[0].rid : null; else rid = u.bf != null ? u.bf.rid : null;
            if (string.IsNullOrEmpty(rid) || rid == "__DEFAULT_BF__") return own != null ? own.default_bf : null;
            if (own != null && own.bfs != null) foreach (var it in own.bfs) if (it != null && it.role != null && it.role.rid == rid) return it.role;
            if (own != null && own.default_bf != null && own.default_bf.rid == rid) return own.default_bf;
            return u.battle_bfs != null && u.battle_bfs.Length > 0 && u.battle_bfs[0] != null ? u.battle_bfs[0] : u.bf;
        }

        // RecordDialog.RefreshMaxRankImage(max_rank_info): sprite nulo -> oculta; si no SetSprite (Image solo si rank < 800, GodImage si >= 800) y activa el efecto del rango.
        private void RefreshMaxRankImage(RecoveredSeasonData se)
        {
            var go = tree.Find("RankImageComponent"); if (go == null) return;
            int rank = se.max_rank, level = se.max_level;
            var sprite = rank > 0 ? Resources.Load<Sprite>("Recovered606/Sprites/RankIcon_" + RecoveredVsHome.RankIconName(rank, level)) : null;
            go.SetActive(sprite != null); if (sprite == null) return;
            var img = go.GetComponent<Image>(); if (img != null) { img.sprite = sprite; img.enabled = rank < 800; }
            var god = go.transform.Find("GodImage"); if (god != null) { god.gameObject.SetActive(rank >= 800); if (rank >= 800) RecoveredSeasonDialog.ApplyGodSprites(god); }
            // RankEffectController: oculta los 4 efectos y activa uno (400 -> 1, 500/550 -> 2, 600/800 -> 3, 700 -> 4). Son ParticleSystem (sin runtime): solo se refleja el estado activo.
            var rec = tree.Find("RankEffectController");
            if (rec != null)
            {
                foreach (Transform c in rec.transform) c.gameObject.SetActive(false);
                string on = rank == 400 ? "1" : rank == 500 || rank == 550 ? "2" : rank == 600 || rank == 800 ? "3" : rank == 700 ? "4" : null;
                var t = on != null ? rec.transform.Find(on) : null; if (t != null) t.gameObject.SetActive(true);
            }
        }

        private void Destroy_()
        {
            if (tree != null && tree.Root != null) { tree.Root.SetActive(false); Destroy(tree.Root); }
            tree = null;
        }

        private void OnDestroy() { if (wheel != null) wheel.Dispose(); }
    }
}
