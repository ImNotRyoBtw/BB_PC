using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace BBPC.UnityRuntime
{
    // NMNH.Utility.SoundManager (VA 0x2C72750) + NMNH.Game.SEPlayer (0x2CE8C7C) for Windows.
    // Settings keys: key_setting_sound_off / key_setting_bgm_off / key_setting_vibrate_off, 1 = OFF (IsBGMOn 0x2CE94DC: GetInt(key)!=1).
    // The BGM toggle only controls the lobby music ("latest" song); it never touches the gameplay song.
    public sealed class RecoveredSoundManager : MonoBehaviour
    {
        public const string SoundOffKey = "key_setting_sound_off", BgmOffKey = "key_setting_bgm_off", VibrateOffKey = "key_setting_vibrate_off";
        // Notifications live in PushManager (native) in the original; PC keeps only the preference.
        public const string NotificationOffKey = "BBPC.key_setting_notification_off";
        private const string LatestKey = "latest";
        private static RecoveredSoundManager instance;
        private AudioSource bgm, se;
        private readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        private AudioClip latestClip; private string latestClipPath;
        private int bgmGeneration; private bool needBgmPlaying;
        private string lastSe; private int lastSeFrame = -1;

        public static RecoveredSoundManager Instance
        {
            get
            {
                if (instance != null) return instance;
                var go = new GameObject("RecoveredSoundManager"); DontDestroyOnLoad(go);
                instance = go.AddComponent<RecoveredSoundManager>();
                instance.bgm = go.AddComponent<AudioSource>(); instance.bgm.playOnAwake = false; instance.bgm.loop = true;
                instance.se = go.AddComponent<AudioSource>(); instance.se.playOnAwake = false;
                Migrate();
                return instance;
            }
        }

        public static bool IsOn(string offKey) => RecoveredPreferences.GetInt(offKey, 0) != 1;
        public static void SetOn(string offKey, bool on) { RecoveredPreferences.SetInt(offKey, on ? 0 : 1); RecoveredPreferences.Save(); }
        public static bool EffectOn => IsOn(SoundOffKey);
        public static bool BgmOn => IsOn(BgmOffKey);

        // Old port keys (BBPC.Windows.Settings.SE/BGM/Vibrate/Notification, 1 = on) -> original keys (1 = off), once.
        private static void Migrate()
        {
            const string flag = "BBPC.SettingsMigrated606", old = "BBPC.Windows.Settings.";
            if (RecoveredPreferences.GetInt(flag, 0) == 1) return;
            var map = new[] { new[] { "SE", SoundOffKey }, new[] { "BGM", BgmOffKey }, new[] { "Vibrate", VibrateOffKey }, new[] { "Notification", NotificationOffKey } };
            foreach (var pair in map)
            {
                int v = RecoveredPreferences.GetInt(old + pair[0], -1);
                if (v >= 0 && RecoveredPreferences.GetInt(pair[1], -1) < 0) RecoveredPreferences.SetInt(pair[1], v == 0 ? 1 : 0);
            }
            RecoveredPreferences.SetInt(flag, 1); RecoveredPreferences.Save();
            Debug.Log("[BBPC.Sound] settings migrated: sound_off=" + RecoveredPreferences.GetInt(SoundOffKey, 0) + " bgm_off=" + RecoveredPreferences.GetInt(BgmOffKey, 0));
        }

        // ---- SE: SoundManager.Play(SoundType) (VA 0x2C72888) gate IsEnableForType(Effect); SEPlayer.PlayOneShot (0x2CE8E0C).
        private static readonly string[] SoundTypeNames =
        {
            "SE_Tap" /*Back*/, "SE_Confirm" /*Play*/, "SE_Loss_Sfx", "SE_Intro1", "SE_Intro2", "SE_Intro3", "SE_IntroGo",
            "SE_Tap" /*Next*/, "SE_Up_Level", "SE_Up_Star", "SE_Down_Level", "SE_Down_Star"
        };
        public static void Play(int soundType)
        {
            if (soundType < 0 || soundType >= SoundTypeNames.Length) return;
            PlayOneShot(SoundTypeNames[soundType]);
        }
        public static void PlayOneShot(string name)
        {
            if (!EffectOn) return;
            var m = Instance;
            // Same clip twice in a frame (double-bound handlers) plays once.
            if (m.lastSeFrame == Time.frameCount && m.lastSe == name) return;
            m.lastSe = name; m.lastSeFrame = Time.frameCount;
            AudioClip clip;
            // GameUIConfig.seReplacements de la variante (white/black) sustituye al SE por nombre.
            clip = RecoveredUiConfig.SeReplacement(name);
            bool replaced = clip != null;
            if (!replaced && !m.clips.TryGetValue(name, out clip)) { clip = Resources.Load<AudioClip>("RecoveredSE/" + name); m.clips[name] = clip; }
            if (clip == null) { Debug.LogWarning("[BBPC.Sound] SE sin clip: " + name); return; }
            m.se.PlayOneShot(clip);
            Debug.Log("[BBPC.Sound] SE " + name + (replaced ? " -> " + clip.name : ""));
        }

        // ---- Lobby BGM: SaveLatestSongFilePath (0x2C72CB0), PlayBGM (0x2C72EBC), TryPlayBGM (0x2C7315C), StopBGM (0x2C73230).
        public static void SaveLatest(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            RecoveredPreferences.SetString(LatestKey, path); RecoveredPreferences.Save();
            Debug.Log("[BBPC.Sound] latest=" + Path.GetFileName(path));
        }
        public static void PlayBGM()
        {
            var m = Instance;
            if (!BgmOn) { Debug.Log("[BBPC.Sound] PlayBGM omitido: bgm_off=1"); return; }
            string path = RecoveredPreferences.GetString(LatestKey, "");
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) { Debug.Log("[BBPC.Sound] PlayBGM: sin 'latest'"); return; }
            m.needBgmPlaying = true;
            if (m.bgm.isPlaying && m.latestClipPath == path) return;
            m.StartCoroutine(m.TryPlayBGM(path, ++m.bgmGeneration));
        }
        public static void StopBGM()
        {
            var m = Instance; m.needBgmPlaying = false; m.bgmGeneration++;
            if (m.bgm.isPlaying) Debug.Log("[BBPC.Sound] StopBGM");
            m.bgm.Stop();
        }
        private IEnumerator TryPlayBGM(string path, int gen)
        {
            if (latestClip == null || latestClipPath != path)
            {
                using (var req = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, AudioType.MPEG))
                {
                    yield return req.SendWebRequest();
                    if (req.result != UnityWebRequest.Result.Success) { Debug.LogWarning("[BBPC.Sound] TryPlayBGM error: " + req.error); yield break; }
                    var clip = DownloadHandlerAudioClip.GetContent(req);
                    if (latestClip != null) Destroy(latestClip);
                    latestClip = clip; latestClipPath = path;
                }
            }
            if (gen != bgmGeneration || !needBgmPlaying) yield break;
            bgm.clip = latestClip; bgm.loop = true; bgm.time = 0; bgm.Play();
            Debug.Log("[BBPC.Sound] BGM lobby play " + Path.GetFileName(path) + " len=" + latestClip.length.ToString("F1"));
        }
        // SetPanelDialog Voice item (case 1): on -> PlayBGM, off -> StopBGM.
        public static void ApplyBgmSetting() { if (BgmOn) PlayBGM(); else StopBGM(); }
    }
}
