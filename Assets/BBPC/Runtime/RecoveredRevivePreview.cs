using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // Revive preview of the Skins page: the server's default_revive role is the "bf_death" UI prefab of the CDN bundle
    // android_0609_death_eliteoctoling (md5 971dd34e1ba1c9f8e9add2e8e60b05fb): GameObject bf_death = RectTransform 471x417 at (47,-20)
    // + Image (no preserveAspect) + Animator. Controller: DeathAni (clip Death1, 9 fps, 2.444 s, no loop) -> DeathLoop (clip Death2, 6 fps, loop)
    // with exit time 0.939 (normalized). The only animated property is Image.sprite (PPtr curve).
    // The converter (tools, UnityPy) wrote Resources/RecoveredSkins606/Revive/eliteoctoling/{revive.json, <sprite>.bytes (PNG), bf_death_sound.wav}.
    public sealed class RecoveredRevivePreview : MonoBehaviour
    {
        [Serializable] private sealed class Key { public float time; public string sprite; }
        [Serializable] private sealed class Clip { public float rate, duration; public bool loop; public Key[] keys; }
        [Serializable] private sealed class Rect2 { public float w, h, x, y; }

        private const string Folder = "RecoveredSkins606/Revive/eliteoctoling/";
        private const float TapSoundDelay = .7f; // CustomBfPanel death tap: sound is played 0.7 s after the restart.
        private Image image; private AudioSource source; private AudioClip sound;
        private readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
        private Clip clip1, clip2; private float exit; private int state; private float time; private float soundAt = -1f;
        private bool loaded, failed; private GameObject host;

        public bool Active => image != null && image.enabled;

        public static RecoveredRevivePreview Create(Transform parent)
        {
            var go = new GameObject("BBPCRevivePreview", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var c = go.AddComponent<RecoveredRevivePreview>();
            c.image = go.GetComponent<Image>(); c.image.raycastTarget = false; c.image.enabled = false; c.image.preserveAspect = false;
            c.source = go.AddComponent<AudioSource>(); c.source.playOnAwake = false; c.source.spatialBlend = 0;
            c.host = parent.gameObject;
            return c;
        }

        private bool Load()
        {
            if (loaded) return true;
            if (failed) return false;
            failed = true;
            var text = Resources.Load<TextAsset>(Folder + "revive");
            if (text == null) { Debug.LogWarning("[BBPC.Skins] Falta Resources/" + Folder + "revive.json (animación del Revive por defecto)."); return false; }
            var pack = JsonUtility.FromJson<Raw>(text.text);
            if (pack == null || pack.clips == null) return false;
            clip1 = Find(pack, pack.first); clip2 = Find(pack, pack.next);
            if (clip1 == null || clip2 == null) return false;
            exit = pack.exitTime;
            foreach (var clip in new[] { clip1, clip2 })
                foreach (var key in clip.keys)
                {
                    if (sprites.ContainsKey(key.sprite)) continue;
                    var bytes = Resources.Load<TextAsset>(Folder + key.sprite);
                    if (bytes == null) { Debug.LogWarning("[BBPC.Skins] Falta el sprite " + key.sprite + " del Revive."); return false; }
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = key.sprite };
                    if (!tex.LoadImage(bytes.bytes, false)) { Destroy(tex); return false; }
                    sprites[key.sprite] = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(.5f, .5f), 100f);
                }
            sound = Resources.Load<AudioClip>(Folder + pack.audio);
            var rt = image.rectTransform; rt.anchorMin = rt.anchorMax = new Vector2(.5f, .5f); rt.pivot = new Vector2(.5f, .5f);
            rt.sizeDelta = new Vector2(pack.rect.w, pack.rect.h); rt.anchoredPosition = new Vector2(pack.rect.x, pack.rect.y);
            loaded = true; failed = false;
            return true;
        }

        [Serializable] private sealed class Raw { public string source, first, next, audio; public float exitTime; public Rect2 rect; public RawClips clips; }
        [Serializable] private sealed class RawClips { public Clip Death1, Death2; }
        private static Clip Find(Raw pack, string name) => name == "Death1" ? pack.clips.Death1 : name == "Death2" ? pack.clips.Death2 : null;

        public bool Show()
        {
            if (!Load()) return false;
            host.SetActive(true);
            if (!image.enabled) Restart();
            image.enabled = true;
            return true;
        }

        public void Hide() { if (image != null) image.enabled = false; soundAt = -1f; }

        private void Restart() { state = 0; time = 0; Apply(); }

        public void Tap()
        {
            if (!loaded) return;
            Restart();
            soundAt = Time.unscaledTime + TapSoundDelay;
        }

        private void Apply()
        {
            var clip = state == 0 ? clip1 : clip2;
            float t = clip.loop && clip.duration > 0 ? time % clip.duration : time;
            string name = null;
            foreach (var key in clip.keys) { if (key.time <= t + 1e-4f) name = key.sprite; else break; }
            if (name != null && sprites.TryGetValue(name, out var s) && image.sprite != s) image.sprite = s;
        }

        private void Update()
        {
            if (!image.enabled || !loaded) return;
            time += Time.unscaledDeltaTime;
            if (state == 0 && time >= exit * clip1.duration) { state = 1; time = 0; }
            Apply();
            if (soundAt >= 0 && Time.unscaledTime >= soundAt) { soundAt = -1f; if (sound != null) { source.Stop(); source.PlayOneShot(sound); } }
        }

        private void OnDestroy() { foreach (var s in sprites.Values) { if (s != null) { Destroy(s.texture); Destroy(s); } } sprites.Clear(); }
    }
}
