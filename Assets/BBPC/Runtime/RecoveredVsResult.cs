using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    [Serializable] public sealed class VsRevData { public string[] rev, extra, hlg, swA, swB, xswA, xswB; }
    public sealed class VsSideResult { public string name, guild; public int score, perfect, great, good, miss; public RecoveredBattlePlayer player; }

    // Pantalla de resultado VS (escena VersusPlayRoomEnd = level9, VSPlayRoomEndPresenter). Pack 5f0c2a7e... (level_to_pack + level_vsrev.py).
    // Ghidra: InitUI (titulo/artista/dificultad, OK="ok"), UpdatePlayerResult/UpdateScores (score + P/G/g/M en %, 1 decimal, AwayFromZero; "0%" si total 0), VSMatchResult.GetPlayerResultType (Win si propio>rival,
    // Draw si iguales (redondeado), Lose si menor), IsNarrowScore (|dif| <= narrow_win_score_gap; defecto del original 100, valor de servidor no confirmado), VSResultComponent.UpdateRoleBF (vs_you_win/vs_narrow_win/vs_you_lose/vs_narrow_lose),
    // SetResultBackground + VSReversController (Revers si playType 1; ExtraRevers si Lose en playType 2 / no-Lose en playType 1; SetDraw oculta los 2 primeros reversibles).
    // NO portado: iconos de rango, cola de roles, NameBox decorado, emoji/like/amigo, barra de diamantes, favoritos, nombre de role.
    public sealed class RecoveredVsResult : MonoBehaviour
    {
        public const string Pack = "5f0c2a7e9b1d4e38a6c4d2f0b7e91a35";
        private RecoveredUiTree tree; private Transform root; private RecoveredVsLoading helper; private SongMetadata song;
        private Transform P(string p) { return root != null ? root.Find(p) : null; }

        public static RecoveredVsResult Show(RecoveredFrontend fe, RecoveredPlayRoom pr, SongMetadata song, int playType, string title, string artist, int difficulty, VsSideResult own, VsSideResult rival, Action ok)
        {
            var r = pr.gameObject.AddComponent<RecoveredVsResult>();
            try { r.song = song; r.Build(fe, pr, playType, title, artist, difficulty, own, rival, ok); } catch (Exception e) { Debug.LogWarning("[BBPC.VsResult] " + e); }
            return r;
        }

        private static string Pct(int n, int total) { if (total == 0) return "0%"; decimal d = Math.Round((decimal)((float)n / total * 100f), 1, MidpointRounding.AwayFromZero); return d.ToString(CultureInfo.InvariantCulture) + "%"; }
        private void Txt(string path, string v) { var t = P(path); if (t != null) { var x = t.GetComponent<Text>(); if (x != null) x.text = v; } }
        private void Off(string path) { var t = P(path); if (t != null) t.gameObject.SetActive(false); }

        private void Side(string side, VsSideResult s, int type, bool narrow)
        {
            string b = "Content/Reversible/Content/" + side;
            Txt(b + "/ScoreInfos/ScoreText", s.score.ToString()); int tot = s.perfect + s.great + s.good + s.miss;
            Txt(b + "/ScoreInfos/PerfectImg/PerfectScoreText", Pct(s.perfect, tot)); Txt(b + "/ScoreInfos/GreatImg/GreatScoreText", Pct(s.great, tot));
            Txt(b + "/ScoreInfos/GoodImg/GoodScoreText", Pct(s.good, tot)); Txt(b + "/ScoreInfos/MissImg/MissScoreText", Pct(s.miss, tot));
            { string[] hi = { "PerfectImg", "GreatImg", "GoodImg", "MissImg" }; for (int q = 0; q < 4; q++) { var him = P(b + "/ScoreInfos/" + hi[q]); var cv = RecoveredUiConfig.ResultCover(q); if (him != null && cv != null && him.TryGetComponent<Image>(out var hm)) hm.sprite = cv; } } // PlayerResultComponent.hitResultImages[i].sprite = SceneConfig.result[i].cover (variante ui_config)
            Off(b + "/ScoreInfos/NotObtainedImg");
            // UpdatePlayerInfos: RoleText (= RoleRankInfo/NameText "as <bf/boss>"), RankImageComponent, RankEffect, NameBoxComponent; UpdateRoleBF -> RoleQueue. Se reutiliza el relleno de RoleRankInfo de la pantalla de carga.
            var info = P(b + "/RoleRankInfo");
            if (info != null && s.player != null && helper != null)
            {
                helper.FillInfo(info, s.player, false, s.player.play_type != 1); // play_type 1 = BFName, si no BossName (InitPlayerResult / GetRivalPlayType)
                helper.StartCoroutine(helper.LoadRoles(info.Find("RoleQueue"), RecoveredVsLoading.RolesOf(s.player), null, type == 1)); // UpdateRoleBF: RefreshAnimators act=Fail si Lose
                Off(b + "/RoleRankInfo/RoleContainer");
            }
            else if (info != null)
            {
                foreach (var h in new[] { "RightTextBgImage/NameBoxComponentR", "LeftTextBgImage/NameBoxComponentL" }) Txt(b + "/RoleRankInfo/" + h + "/NameParent/NameText", s.name);
                Off(b + "/RoleRankInfo/NameText"); Off(b + "/RoleRankInfo/RoleQueue"); Off(b + "/RoleRankInfo/RoleContainer");
            }
            Off(b + "/LoadingSlider"); Off(b + "/ArenaWins"); Off(b + "/RoleRankInfo/LeftTextBgImage/LikeButton");
            // UpdateRoleBF: solo el resultado propio se ve (RivalResult/MainResult viene apagado en el prefab).
            foreach (var k in new[] { "WIn", "Lose", "Draw" }) Off(b + "/MainResult/" + k);
            string tip = type == 0 ? "WIn" : type == 1 ? "Lose" : "Draw"; var tg = P(b + "/MainResult/" + tip); if (tg != null) tg.gameObject.SetActive(true);
            if (type != 2) { string key = type == 0 ? (narrow ? "vs_narrow_win" : "vs_you_win") : (narrow ? "vs_narrow_lose" : "vs_you_lose"); var tt = tg != null ? tg.Find(type == 0 ? "WinResultText" : "LoseResultText") : null; if (tt != null) tt.GetComponent<Text>().text = RecoveredLocalization.Text(key, key); }
        }

        private void Flip(string[] ids, string[] pa, string[] pb, string[] hlg)
        {
            if (ids != null) foreach (var id in ids) { Transform t; if (tree.Transforms.TryGetValue(id, out t)) { var s = t.localScale; t.localScale = new Vector3(-s.x, s.y, s.z); } }
            if (pa != null) for (int i = 0; i < pa.Length; i++) { GameObject a, b; if (tree.Objects.TryGetValue(pa[i], out a) && tree.Objects.TryGetValue(pb[i], out b)) { bool x = a.activeSelf, y = b.activeSelf; a.SetActive(!x); b.SetActive(!y); } }
            if (hlg != null) foreach (var id in hlg) { GameObject g; if (tree.Objects.TryGetValue(id, out g)) { var l = g.GetComponent<HorizontalLayoutGroup>(); if (l != null) l.reverseArrangement = true; } }
        }

        private void Build(RecoveredFrontend fe, RecoveredPlayRoom pr, int playType, string title, string artist, int difficulty, VsSideResult own, VsSideResult rival, Action ok)
        {
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = Pack }); if (pack == null) { Debug.LogWarning("[BBPC.VsResult] " + RecoveredUiPacks.LastError); return; }
            tree = RecoveredUiBuilder.Build(pack, pack.scenes[0], pr.transform, fe.PortraitCamera); tree.Root.transform.SetAsLastSibling();
            var cgo = tree.Find("Canvas"); root = cgo.transform; cgo.transform.SetParent(tree.Root.transform, false);
            var cv = cgo.GetComponent<Canvas>(); cv.overrideSorting = true; cv.sortingOrder = 120;
            var r = (RectTransform)root; r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.offsetMin = r.offsetMax = Vector2.zero; r.localScale = Vector3.one;
            helper = RecoveredVsLoading.Helper(fe, pr.transform, song, 120);
            int o = Mathf.RoundToInt(own.score), v = Mathf.RoundToInt(rival.score); int type = o > v ? 0 : (v <= o ? 2 : 1); bool narrow = Math.Abs(own.score - rival.score) <= 100f;
            Txt("Content/SongInfo/SongNameText", title ?? ""); Txt("Content/SongInfo/ArtistText", artist ?? "");
            var dt = P("Content/SongInfo/DifficultyText"); if (dt != null) RecoveredDifficultyStyles.ApplyLabel(dt.GetComponent<Text>(), difficulty);
            Off("Content/SongInfo/FavoritesButton"); Off("Content/Reward"); Off("Content/BlackMask"); Off("Content/OKButton/LoadingIndicator");
            Side("PlayerResult", own, type, narrow); Side("RivalResult", rival, type == 0 ? 1 : type == 1 ? 0 : 2, narrow);
            var rev = JsonUtility.FromJson<VsRevData>(System.IO.File.ReadAllText(System.IO.Path.Combine(RecoveredUiPacks.FindDirectory(Pack), "vsrev.json")));
            // SetResultBackground
            if (rev.rev != null && rev.rev.Length >= 2 && type == 2) foreach (var id in new[] { rev.rev[0], rev.rev[1] }) { Transform t; if (tree.Transforms.TryGetValue(id, out t)) t.gameObject.SetActive(false); }
            if (playType == 1) { Flip(rev.rev, rev.swA, rev.swB, rev.hlg); if (type != 1) Flip(rev.extra, rev.xswA, rev.xswB, null); }
            else if (type == 1) Flip(rev.extra, rev.xswA, rev.xswB, null);
            var okb = P("Content/OKButton"); if (okb != null)
            {
                var t = okb.Find("OKText"); if (t != null) t.GetComponent<Text>().text = RecoveredLocalization.Text("ok", "OK"); var b = okb.GetComponent<Button>();
                if (b != null) { b.interactable = true; b.onClick.AddListener(() => { if (ok != null) ok(); }); }
            }
            Debug.Log("[BBPC.VsResult] resultado montado tipo=" + (type == 0 ? "Win" : type == 1 ? "Lose" : "Draw") + " narrow=" + narrow + " " + o + " vs " + v + " playType=" + playType);
        }

        public void Dispose() { if (helper != null) helper.Dispose(); if (tree != null && tree.Root != null) Destroy(tree.Root); Destroy(this); }
    }
}
