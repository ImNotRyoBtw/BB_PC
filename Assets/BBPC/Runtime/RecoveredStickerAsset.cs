using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // Sticker real del original: emoticon.asset.android {url,md5} = bundle android_sticker_* con el prefab "emoji_prefab" (Image + RectTransform propio) y el AudioClip "emoji_sound".
    // ShowEmoticonComponent.LoadEmojiObj instancia el prefab bajo EmojiTransform (tamano/escala propios del prefab: 138..512, escala negativa = volteado) y EmoticonAnimHandler.OnPlaySound reproduce el audio.
    // Convertido con StickerWorker.exe (tools\freeplay\StickerWorker.cs, AssetStudio; separado de StagePackWorker): sticker.json + sticker.png + sticker.wav en BBPC.Content606/stickers/<md5>-v1.
    public static class RecoveredStickerAsset
    {
        [Serializable] public sealed class Meta { public float width, height, scaleX, scaleY, posX, posY, pivotX, pivotY; public string sprite, audio; }
        public sealed class Sticker { public Meta meta; public Sprite sprite; public AudioClip clip; }
        private static readonly Dictionary<string, Sticker> cache = new Dictionary<string, Sticker>();
        private static readonly HashSet<string> failed = new HashSet<string>();

        [Serializable] private sealed class RawUrl { public string url, md5; }
        [Serializable] private sealed class RawAsset { public RawUrl android; }
        [Serializable] private sealed class RawItem { public RawAsset asset; }
        // asset.android de un emoticono (JSON crudo de emoticon/list o shop/goods/emoticon).
        public static RemoteSongFile AssetOf(string rawJson)
        {
            try { var r = JsonUtility.FromJson<RawItem>(rawJson); return r != null && r.asset != null && r.asset.android != null && !string.IsNullOrEmpty(r.asset.android.url) ? new RemoteSongFile { url = r.asset.android.url, md5 = r.asset.android.md5 } : null; } catch { return null; }
        }
        // ShowEmoticonComponent.LoadEmojiObj(emoticon): descarga/convierte y muestra el prefab bajo emojiTransform (con sonido si playSound).
        public static IEnumerator ShowInto(Transform emojiTransform, string rawJson, bool playSound)
        {
            var a = AssetOf(rawJson); if (a == null) yield break;
            Sticker st = null; yield return Prepare(a, r => st = r);
            if (st != null && emojiTransform != null) Show(emojiTransform, st, playSound);
        }

        public static Sticker Cached(string md5) { Sticker s; return md5 != null && cache.TryGetValue(md5, out s) ? s : null; }

        public static IEnumerator Prepare(RemoteSongFile asset, Action<Sticker> done)
        {
            if (asset == null || string.IsNullOrEmpty(asset.url) || string.IsNullOrEmpty(asset.md5)) { done(null); yield break; }
            string md5 = asset.md5.ToLowerInvariant(); Sticker hit;
            if (cache.TryGetValue(md5, out hit)) { done(hit); yield break; }
            if (failed.Contains(md5)) { done(null); yield break; }
            string converter = Path.Combine(Application.streamingAssetsPath, "Recovered606/StageConverter"), exe = Path.Combine(converter, "StickerWorker.exe");
            string transport = Path.Combine(RecoveredStorage.Root, "BBPC.Content606/transport"), bundle = Path.Combine(transport, md5);
            string dir = Path.Combine(RecoveredStorage.Root, "BBPC.Content606/stickers/" + md5 + "-v1");
            if (!File.Exists(Path.Combine(dir, "sticker.json")))
            {
                if (!File.Exists(exe)) { failed.Add(md5); Debug.LogWarning("[BBPC.Sticker] StickerWorker.exe no incluido en esta build"); done(null); yield break; }
                if (!(File.Exists(bundle) && RecoveredContentBytes.Hash(File.ReadAllBytes(bundle), true) == md5))
                {
                    using (var req = UnityWebRequest.Get(asset.url))
                    {
                        req.timeout = 30; var op = req.SendWebRequest(); while (!op.isDone) yield return null;
                        if (req.result != UnityWebRequest.Result.Success || req.responseCode != 200 || RecoveredContentBytes.Hash(req.downloadHandler.data, true) != md5) { failed.Add(md5); Debug.LogWarning("[BBPC.Sticker] descarga " + asset.url + ": " + req.responseCode + " " + req.error); done(null); yield break; }
                        Directory.CreateDirectory(transport); string tmp = bundle + ".part"; File.WriteAllBytes(tmp, req.downloadHandler.data); if (File.Exists(bundle)) File.Delete(bundle); File.Move(tmp, bundle);
                    }
                }
                string err = null;
                var task = Task.Run(() => { try { Run(converter, exe, bundle, md5, dir); } catch (Exception e) { err = e.GetType().Name + ": " + e.Message; } });
                while (!task.IsCompleted) yield return null;
                if (err != null) { failed.Add(md5); Debug.LogWarning("[BBPC.Sticker] conversion " + md5 + ": " + err); done(null); yield break; }
            }
            Sticker st = null;
            try
            {
                var m = JsonUtility.FromJson<Meta>(File.ReadAllText(Path.Combine(dir, "sticker.json")));
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                if (!ImageConversion.LoadImage(tex, File.ReadAllBytes(Path.Combine(dir, m.sprite)), true)) throw new InvalidDataException("PNG");
                st = new Sticker { meta = m, sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(.5f, .5f), 100f) };
                if (!string.IsNullOrEmpty(m.audio)) st.clip = WavClip(Path.Combine(dir, m.audio), "emoji_sound");
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.Sticker] carga " + md5 + ": " + e.Message); }
            if (st == null) failed.Add(md5); else cache[md5] = st;
            done(st);
        }

        private static void Run(string converter, string exe, string bundle, string md5, string dir)
        {
            Directory.CreateDirectory(dir);
            var start = new ProcessStartInfo(exe, "\"" + bundle + "\" \"" + dir + "\" " + md5) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = converter, RedirectStandardError = true, RedirectStandardOutput = true };
            using (var p = Process.Start(start))
            {
                var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(60000)) { p.Kill(); throw new TimeoutException("StickerWorker > 60 s"); }
                Task.WaitAll(o, e);
                if (p.ExitCode != 0) throw new InvalidDataException(File.Exists(Path.Combine(dir, "result.json")) ? File.ReadAllText(Path.Combine(dir, "result.json")) : e.Result);
            }
        }

        // Instancia el prefab emoji_prefab bajo EmojiTransform (anclas al centro, tamano y escala del prefab) y reproduce el sonido (OnPlaySound).
        public static GameObject Show(Transform emojiTransform, Sticker s, bool playSound = true)
        {
            for (int i = emojiTransform.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(emojiTransform.GetChild(i).gameObject);
            var li = emojiTransform.parent != null ? emojiTransform.parent.Find("SpriteLoadingIndicator") : null; if (li != null) li.gameObject.SetActive(false); // ShowLoadedEmoji: loadingObject.SetActive(false)
            var m = s.meta; var go = new GameObject("emoji_prefab", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)); go.transform.SetParent(emojiTransform, false); go.layer = emojiTransform.gameObject.layer;
            var rt = (RectTransform)go.transform; rt.anchorMin = rt.anchorMax = new Vector2(.5f, .5f); rt.pivot = new Vector2(m.pivotX, m.pivotY); rt.anchoredPosition = new Vector2(m.posX, m.posY); rt.sizeDelta = new Vector2(m.width, m.height); rt.localScale = new Vector3(m.scaleX, m.scaleY, 1f);
            var im = go.GetComponent<Image>(); im.sprite = s.sprite; im.raycastTarget = false;
            if (playSound && s.clip != null) { var cam = Camera.main; AudioSource.PlayClipAtPoint(s.clip, cam != null ? cam.transform.position : Vector3.zero, 1f); }
            return go;
        }

        private static AudioClip WavClip(string path, string name)
        {
            var b = File.ReadAllBytes(path);
            if (b.Length < 44 || b[0] != 'R' || b[8] != 'W') return null;
            int pos = 12, ch = 0, rate = 0, bits = 0, fmt = 0, dataPos = -1, dataLen = 0;
            while (pos + 8 <= b.Length)
            {
                string id = System.Text.Encoding.ASCII.GetString(b, pos, 4); int len = BitConverter.ToInt32(b, pos + 4);
                if (id == "fmt ") { fmt = BitConverter.ToInt16(b, pos + 8); ch = BitConverter.ToInt16(b, pos + 10); rate = BitConverter.ToInt32(b, pos + 12); bits = BitConverter.ToInt16(b, pos + 22); }
                else if (id == "data") { dataPos = pos + 8; dataLen = Math.Min(len, b.Length - dataPos); break; }
                pos += 8 + len + (len & 1);
            }
            if (dataPos < 0 || ch < 1 || (fmt != 1 && fmt != 3)) return null;
            int bytes = bits / 8, n = dataLen / bytes; var f = new float[n];
            for (int i = 0; i < n; i++) f[i] = bits == 16 ? BitConverter.ToInt16(b, dataPos + i * 2) / 32768f : bits == 32 && fmt == 3 ? BitConverter.ToSingle(b, dataPos + i * 4) : bits == 8 ? (b[dataPos + i] - 128) / 128f : 0f;
            var clip = AudioClip.Create(name, n / ch, ch, rate, false); clip.SetData(f, 0); return clip;
        }
    }
}
