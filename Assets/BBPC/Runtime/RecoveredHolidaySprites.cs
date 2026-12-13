using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // HolidayHelper.SpriteTools.LoadSprites + HolidaySpriteReplacer: con un evento vigente, el bundle holiday_background_replacement[id].background_pack
    // (LoadAllAssets<Sprite>, nombre = HolidaySprites en minusculas: vs_panel_bg, bossfight_top_bg/bottom_bg/center_bar/light_effect, teamvs_banner)
    // sustituye el sprite de las Image mapeadas (TryReplaceImmediately: set_sprite + color blanco). El pack se convierte con UiPackWorker (raiz "sprites:all").
    // BossFightPrepare (typetree x.txt): key1 BgImage, key2 Stage, key3 NameImage, key4 BgLightImage. BBPC_SIM_HOLIDAY=<id> fuerza el evento (diagnostico).
    public static class RecoveredHolidaySprites
    {
        private static Dictionary<string, object> D(object o, string k) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(k, out v) ? v as Dictionary<string, object> : null; }
        private static string S(object o, string k) { var d = o as Dictionary<string, object>; object v; return d != null && d.TryGetValue(k, out v) && v != null ? v.ToString() : null; }

        // Devuelve (por callback) sprites por nombre, o null si no hay evento/pack.
        public static IEnumerator Load(RecoveredFrontend fe, Action<Dictionary<string, Sprite>> done)
        {
            var s = fe.Services; float t0 = Time.unscaledTime;
            while ((s == null || s.Season == null || s.DynamicConfiguration == null) && Time.unscaledTime - t0 < 20f) { yield return null; s = fe.Services; }
            if (s == null || s.Season == null || s.DynamicConfiguration == null) { done(null); yield break; }
            string id = Environment.GetEnvironmentVariable("BBPC_SIM_HOLIDAY");
            if (string.IsNullOrEmpty(id))
            {
                long? now = s.CurrentServerTimestamp; id = s.Season.activity_id;
                if (string.IsNullOrEmpty(id) || now == null || now.Value > s.Season.activity_close_ts) { done(null); yield break; }
            }
            var android = D(D(D(D(s.DynamicConfiguration.Values, "holiday_background_replacement"), id), "background_pack"), "android");
            if (android == null) { Debug.Log("[BBPC.HolidaySprites] sin background_pack para " + id); done(null); yield break; }
            var pack = new RemoteSongFile { url = S(android, "url"), md5 = S(android, "md5") };
            if (!RecoveredReadContracts.ValidRemoteFile(pack)) { Debug.LogWarning("[BBPC.HolidaySprites] descriptor invalido"); done(null); yield break; }
            yield return RecoveredUiPacks.Ensure(pack, new[] { "sprites:all" });
            var data = RecoveredUiPacks.Load(pack);
            if (data == null) { Debug.LogWarning("[BBPC.HolidaySprites] pack: " + RecoveredUiPacks.LastError); done(null); yield break; }
            var r = new Dictionary<string, Sprite>();
            foreach (var a in data.assets) if (a.type == "Sprite") { var sp = RecoveredUiBuilder.Asset<Sprite>(data, a.id); if (sp != null) r[a.name] = sp; }
            Debug.Log("[BBPC.HolidaySprites] " + id + " sprites=" + r.Count);
            done(r);
        }

        // TryReplaceImmediately: por cada (clave, Image) con sprite disponible -> set_sprite + color blanco.
        public static void Replace(Dictionary<string, Sprite> sprites, string key, GameObject target)
        {
            Sprite sp; Image im;
            if (sprites == null || target == null || !sprites.TryGetValue(key, out sp) || sp == null || !target.TryGetComponent(out im)) return;
            im.sprite = sp; im.color = Color.white; Debug.Log("[BBPC.HolidaySprites] " + key + " -> " + target.name);
        }
    }
}
