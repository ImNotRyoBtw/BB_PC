using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // VSPanelBgPresident.TryReplaceForHolidayIfValid -> GetHolidayBGInfo -> HolidayHelper.GetVSDynamicBackground: con un evento vigente
    // (Season.activity_id) el fondo de la pagina VS se sustituye por el prefab de /app_config/dynamic holiday_background_replacement[activity_id].background_prefab_pack
    // (bundle android_<X>_VSBG; SpriteRenderers animados). El pack se convierte con UiPackWorker (raiz "bg:<name>" -> anim.json bgs[]) y se monta con RecoveredVsBackground.
    // Sin prefab: sprite VS_PANEL_BG del background_pack sobre la Image BackGround (school_2026, halloweenreturn_2026).
    // Prueba: BBPC_SIM_HOLIDAY=<activity_id> fuerza el id (solo diagnostico; sin la variable se usa el activity_id real del servidor).
    public sealed class RecoveredHolidayVsBackground : MonoBehaviour
    {
        private RecoveredFrontend frontend; private bool started; private float nextPoll;

        public void Initialize(RecoveredFrontend host) { frontend = host; }

        private static Dictionary<string, object> D(object o, string k) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(k, out v) ? v as Dictionary<string, object> : null; }
        private static string S(object o, string k) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(k, out v) && v != null ? v.ToString() : null; }

        private void Update()
        {
            if (started || Time.unscaledTime < nextPoll) return;
            nextPoll = Time.unscaledTime + 1f;
            var s = frontend.Services;
            if (s == null || s.Season == null || s.DynamicConfiguration == null) return;
            started = true; StartCoroutine(Run(s));
        }

        private IEnumerator Run(RecoveredServiceClient s)
        {
            string id = Environment.GetEnvironmentVariable("BBPC_SIM_HOLIDAY");
            if (string.IsNullOrEmpty(id))
            {
                long? now = s.CurrentServerTimestamp; id = s.Season.activity_id;
                if (string.IsNullOrEmpty(id) || now == null || now.Value > s.Season.activity_close_ts) yield break; // sin evento vigente: fondo normal
            }
            // El evento sustituye al fondo de la season: esperar al hotfix de season (si aplica) para montar despues.
            var hl = GetComponent<RecoveredSeasonHotfixLoader>(); float t0 = Time.unscaledTime;
            while (hl != null && Time.unscaledTime - t0 < 90f && (hl.Pending || Time.unscaledTime - t0 < 5f)) yield return null;
            var all = D(s.DynamicConfiguration.Values, "holiday_background_replacement");
            var android = D(D(D(all, id), "background_prefab_pack"), "android"); string name = S(D(D(all, id), "background_prefab_pack"), "name");
            if (android == null || name == null)
            {
                // GetHolidayBGInfo: sin prefab de fondo -> BgInfo(sprite VS_PANEL_BG del background_pack, null); SetBG: Image.sprite = sprite, color blanco.
                Debug.Log("[BBPC.HolidayBg] sin background_prefab_pack para " + id + ": VS_PANEL_BG del background_pack");
                Dictionary<string, Sprite> sps = null; yield return RecoveredHolidaySprites.Load(frontend, r => sps = r);
                Sprite vp; var page0 = frontend.Navigation.Pages[MainPage.Versus]; var bg0 = page0 != null ? page0.Find("BackGround") : null; Image im0;
                if (sps == null || !sps.TryGetValue("vs_panel_bg", out vp) || vp == null || bg0 == null || !bg0.TryGetComponent(out im0)) { Debug.Log("[BBPC.HolidayBg] sin sprite vs_panel_bg"); yield break; }
                var old = bg0.GetComponent<RecoveredVsBackground>(); if (old != null && old.Instance != null) { Destroy(old.Instance); old.Instance = null; }
                im0.sprite = vp; im0.color = Color.white; Debug.Log("[BBPC.HolidaySprites] vs_panel_bg -> BackGround (" + vp.rect.width + "x" + vp.rect.height + ")"); yield break;
            }
            var pack = new RemoteSongFile { url = S(android, "url"), md5 = S(android, "md5") };
            if (!RecoveredReadContracts.ValidRemoteFile(pack)) { Debug.LogWarning("[BBPC.HolidayBg] descriptor invalido"); yield break; }
            yield return RecoveredUiPacks.Ensure(pack, new[] { "bg:" + name });
            var data = RecoveredUiPacks.Load(pack);
            if (data == null) { Debug.LogWarning("[BBPC.HolidayBg] pack: " + RecoveredUiPacks.LastError); yield break; }
            var anim = RecoveredUiAnim.Load(RecoveredUiPacks.FindDirectory(pack.md5.ToLowerInvariant()));
            var bg = frontend.Navigation.Pages[MainPage.Versus].Find("BackGround");
            if (anim == null || bg == null) { Debug.LogWarning("[BBPC.HolidayBg] sin anim.json o sin BackGround"); yield break; }
            RecoveredVsBackground.Attach(bg, anim, data, frontend.PortraitCamera);
            Debug.Log("[BBPC.HolidayBg] fondo de evento " + id + " -> " + name);
        }
    }
}
