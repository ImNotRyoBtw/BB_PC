using System;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // Cancion diaria gratis con free_song_policy=0 (cuenta real): RecommendDialog.prefab del bundle lightdialog3 (c2896daa...),
    // convertido con UiPackWorker (raices RecommendDialog y ProgressiveFreeSongDialog). Ghidra RecommendDialog.RefreshUI 0x2D9EEA0:
    //   DifficultyStyleConfig.GetStyle(model.CurrentDifficulty): difficultText = description + color, difficultTextBorder = shadow color,
    //   borderImage.sprite = style.sprite, borderImageAnimator.controller = style.controller; songNAmeText/artistNameText; cover; si
    //   restriction.unlock_status && unlock_type==2 -> NextObject + PlaySoonButton (cuenta atras) en vez de CurrentObject + GetAndPlayButton + FavoritesButton.
    // Update 0x2D9F330: countDownText = HH:MM:SS (expiration - hora servidor). El animator del marco (controller del estilo) no se porta (sin runtime de AnimatorController).
    public static class RecoveredFreeSongDialog
    {
        public const string Md5 = "c2896daa5a05d0b4013b8900023ca4fc";

        public static RecoveredUiTree Build(RecoveredFrontend f, string scene)
        {
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = Md5 });
            var s = pack != null ? Array.Find(pack.scenes, x => x.name == scene) : null;
            if (s == null) { Debug.LogWarning("[BBPC.FreeSong] " + scene + ": " + RecoveredUiPacks.LastError); return null; }
            var tree = RecoveredUiBuilder.Build(pack, s, f.transform, f.PortraitCamera);
            tree.Root.SetActive(true); tree.Root.transform.SetAsLastSibling();
            Stretch(tree.Root.transform as RectTransform);
            foreach (var cv in tree.Root.GetComponentsInChildren<Canvas>(true))
            {
                cv.overrideSorting = true; cv.sortingOrder = 950; if (cv.GetComponent<GraphicRaycaster>() == null) cv.gameObject.AddComponent<GraphicRaycaster>();
                Stretch(cv.transform as RectTransform);
            }
            return tree;
        }

        private static void Stretch(RectTransform rt)
        {
            if (rt == null) return;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; rt.localScale = Vector3.one;
            rt.localPosition = new Vector3(rt.localPosition.x, rt.localPosition.y, 0);
        }

        private static void Wire(GameObject go, Action act)
        {
            if (go == null || !go.TryGetComponent<Button>(out var b)) return;
            b.interactable = true; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => act());
        }

        // RefreshUI con el modelo ya cargado. unlocked = restriction.unlock_status && unlock_type==2 (estado "vuelve pronto").
        public static void Bind(RecoveredFrontend f, RecoveredUiTree tree, SongMetadata song, bool unlocked, long expiration, Action<SongMetadata> play, Action close)
        {
            // DismissWithCancelSE: X y "Ahora no" suenan SE_Tap. Obtener&Jugar: SE_Confirm (SoundManager.Play(1), DealCellSelected b__0) lo emite PrepareRemoteStageFlow.
            Action cancel = () => { RecoveredSoundManager.PlayOneShot("SE_Tap"); close(); };
            Wire(tree.Find("Close"), cancel); Wire(tree.Find("Later"), cancel);
            tree.Find("SongText").GetComponent<Text>().text = song.title ?? "";
            tree.Find("ArtistText").GetComponent<Text>().text = song.artist ?? "";
            var diffText = tree.Find("DifficultyText").GetComponent<Text>();
            int diff = song.CurrentDifficulty;
            RecoveredDifficultyStyles.ApplyLabel(diffText, diff);
            RecoveredDifficultyStyle style;
            var border = tree.Find("BorderImage").GetComponent<Image>();
            if (RecoveredDifficultyStyles.TryGet(diff, out style)) { border.sprite = RecoveredUiBuilder.Asset<Sprite>(RecoveredDifficultyStyles.Data, style.resourceId); border.enabled = true; }
            var covers = f.GetComponent<RecoveredCoverCache>() ?? f.gameObject.AddComponent<RecoveredCoverCache>();
            var current = tree.Find("Current");
            var binding = current.GetComponent<RecoveredCoverBinding>() ?? current.AddComponent<RecoveredCoverBinding>();
            binding.Bind(covers, song.cover, tree.Find("CoverIcon").GetComponent<RawImage>(), tree.Find("CoverBackground"), true, true);
            // RecommendDialog.RefreshUI (Ghidra, rama Next): difficultText/songNAmeText/artistNameText = "" y nextObject activo; el "?" es el Texture2D original "wenhao" del bundle (el conversor no exporta texturas de RawImage).
            if (unlocked)
            {
                tree.Find("SongText").GetComponent<Text>().text = ""; tree.Find("ArtistText").GetComponent<Text>().text = ""; diffText.text = "";
                var qm = tree.Find("?"); var dir = RecoveredUiPacks.FindDirectory(Md5);
                if (qm != null && dir != null && qm.TryGetComponent<RawImage>(out var qri)) { var wp = System.IO.Path.Combine(dir, "Textures", "wenhao.png"); if (System.IO.File.Exists(wp)) { var wt = new Texture2D(2, 2, TextureFormat.RGBA32, false); if (wt.LoadImage(System.IO.File.ReadAllBytes(wp))) { qri.texture = wt; qri.enabled = true; } } }
            }
            tree.Find("Current").SetActive(!unlocked); tree.Find("Next").SetActive(unlocked);
            tree.Find("PlaySoonButton ").SetActive(unlocked); tree.Find("GetAndPlayButton").SetActive(!unlocked); tree.Find("FavoritesButton").SetActive(!unlocked);
            var fav = tree.Find("FavoritesButton");
            // FavoritesButton.ChangeUI: lightSprite (shoucangl, amarilla) = favorita; darkSprite (shoucangw, gris) = no favorita (campos del MonoBehaviour del prefab).
            var pk = RecoveredUiPacks.Load(new RemoteSongFile { md5 = Md5 });
            Action refresh = () =>
            {
                bool sel = f.FullCatalog?.IsFavorite(song) ?? false;
                tree.Find("FavoriteImageImage").GetComponent<Image>().sprite = RecoveredUiBuilder.Asset<Sprite>(pk, sel ? "Sprite:shoucangl_948320765966378383" : "Sprite:shoucangw_-1568211849923088573");
            };
            refresh();
            Wire(fav, () => { f.FullCatalog?.ToggleFavorite(song); refresh(); });
            Wire(tree.Find("GetAndPlayButton"), () => play(song));
            var cd = tree.Find("CountdownText");
            if (unlocked && cd != null)
            {
                var upd = tree.Root.AddComponent<Countdown>(); upd.Label = cd.GetComponent<Text>(); upd.Services = f.Services; upd.Expiration = expiration;
            }
        }

        private sealed class Countdown : MonoBehaviour
        {
            public Text Label; public RecoveredServiceClient Services; public long Expiration; private bool needRefresh;
            private void Update()
            {
                var now = Services?.CurrentServerTimestamp; if (Label == null || now == null) return;
                // Update 0x2D9F330: tiempo negativo -> needRefresh (+0x100): se vuelve a pedir stage/free (GET, sin POST).
                if (Expiration > 0 && now.Value > Expiration && !needRefresh) { needRefresh = true; Debug.Log("[BBPC.FreeSong] cuenta atras a 0: needRefresh, GET stage/free"); Services.StartCoroutine(Services.FetchFreeStage(v => { }, true)); }
                long s = Math.Max(0, (Expiration - now.Value) / 1000); /* expiration y reloj del servidor en ms */ // Update 0x2D9F330: segundos restantes -> HH:MM:SS
                Label.text = (s / 3600).ToString("00") + ":" + (s % 3600 / 60).ToString("00") + ":" + (s % 60).ToString("00");
            }
        }
    }
}
