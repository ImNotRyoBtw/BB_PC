using System;
using System.Collections.Generic;
using UnityEngine;

namespace BBPC.UnityRuntime
{
    // GameUIConfig (ui_config) del original: UserProfileManager.LoadNoteConfig(ProfileModel.user_skin) baja el bundle
    // android_ui_config_{white|black}_* (md5 white 05ad65c9..., black 6915dc5c...) y expone bfClickSound/gfClickSound/matchAudio/seReplacements.
    // DIFERENCIA: el port no carga el bundle en runtime; los AudioClip de ambas variantes se extrajeron offline (UnityPy)
    // a Resources/RecoveredUiConfig/{white,black}/{bf,gf,se}/ y se elige la variante por user_skin del perfil (md5 o url).
    // En Development Build: env BBPC_UI_SKIN=white|black (o PlayerPrefs BBPC.UiSkinOverride) fuerza la variante.
    public static class RecoveredUiConfig
    {
        private const string WhiteMd5 = "05ad65c9de4b37b5aa7361662e3b5abb", BlackMd5 = "6915dc5c0f35dd773b478cce1f78c83f";
        [Serializable] private sealed class SkinFile { public string url, md5; }
        [Serializable] private sealed class SkinProbe { public SkinFile user_skin; }
        [Serializable] private sealed class Manifest { public string[] bf = new string[0]; public string[] gf = new string[0]; public string match; public string[] seKeys = new string[0], seValues = new string[0]; }
        private static string variant, lastProfile; private static readonly Dictionary<string, AudioClip[]> lists = new Dictionary<string, AudioClip[]>();
        private static readonly Dictionary<string, AudioClip> se = new Dictionary<string, AudioClip>();

        public static string Variant
        {
            get
            {
                string over = null;
                if (Debug.isDebugBuild) { over = Environment.GetEnvironmentVariable("BBPC_UI_SKIN"); if (string.IsNullOrEmpty(over)) over = RecoveredPreferences.GetString("BBPC.UiSkinOverride", ""); }
                if (over == "white" || over == "black") { Log(over, "override"); return over; }
                string json = RecoveredPreferences.GetString("BBPC.ServerProfile606", "");
                if (variant != null && json == lastProfile) return variant;
                lastProfile = json; string v = null, why = "sin perfil";
                try
                {
                    var us = JsonUtility.FromJson<SkinProbe>(json)?.user_skin;
                    if (us != null) { why = "user_skin md5=" + us.md5; if (us.md5 == WhiteMd5 || (us.url ?? "").Contains("_white_")) v = "white"; else if (us.md5 == BlackMd5 || (us.url ?? "").Contains("_black_")) v = "black"; }
                }
                catch (Exception) { }
                if (v == null) { v = "black"; why += " -> black por defecto"; }
                Log(v, why); return variant = v;
            }
        }
        private static string logged; private static void Log(string v, string why) { if (logged == v + why) return; logged = v + why; Debug.Log("[BBPC.Sound] ui_config variante=" + v + " (" + why + ")"); }

        private static Manifest Load(string v) { var t = Resources.Load<TextAsset>("RecoveredUiConfig/" + v + "/manifest"); return t != null ? JsonUtility.FromJson<Manifest>(t.text) : new Manifest(); }
        private static AudioClip[] List(string kind) // "bf" | "gf"
        {
            string v = Variant, k = v + "/" + kind; AudioClip[] r;
            if (lists.TryGetValue(k, out r)) return r;
            var m = Load(v); var names = kind == "bf" ? m.bf : m.gf; var l = new List<AudioClip>();
            foreach (var n in names) { var c = Resources.Load<AudioClip>("RecoveredUiConfig/" + v + "/" + kind + "/" + n); if (c != null) l.Add(c); }
            Debug.Log("[BBPC.Sound] ui_config " + v + " " + kind + "ClickSound=" + l.Count + " clips");
            return lists[k] = l.ToArray();
        }
        // SceneConfig.result[i].cover (PerfectImg/GreatImg/GoodImg/MissImg de PlayerResultComponent.hitResultImages): white = SICK/GREAT/BAD/MISS, black = PERFECT/NICE/OK/MISS. PNG exportados del bundle ui_config de cada variante (typetree).
        private static readonly Dictionary<string, Sprite> covers = new Dictionary<string, Sprite>();
        public static Sprite ResultCover(int i) => Png("result_" + i);
        // SceneConfig.hitResult/numbers/comboSprite/countDown (PlayRoomResultNodes.ReSetUIConfig, TipsMask/CountDownContainer): hit_i, num_i, combo, cd_i del bundle ui_config de la variante. null = usar el sprite base del prefab.
        public static Sprite Png(string name)
        {
            string v = Variant, k = v + "/" + name; Sprite sp; if (covers.TryGetValue(k, out sp) && sp != null) return sp;
            string f = System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/UiConfig/" + v + "/" + name + ".png"); sp = null;
            try
            {
                if (System.IO.File.Exists(f))
                {
                    var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    if (t.LoadImage(System.IO.File.ReadAllBytes(f)))
                    {
                        var m = Meta(v, name); Vector2 pv = m != null ? new Vector2(m.px, m.py) : new Vector2(0.5f, 0.5f);
                        var bd = m != null ? new Vector4(m.bl, m.bb, m.br, m.bt) : Vector4.zero;
                        sp = Sprite.Create(t, new Rect(0, 0, t.width, t.height), pv, m != null && m.ppu > 0 ? m.ppu : 100f, 0, SpriteMeshType.FullRect, bd);
                    }
                }
            }
            catch (Exception) { }
            return covers[k] = sp;
        }
        // sprites.json (exportado con UnityPy junto a los PNG): pivote (normalizado sobre el PNG recortado: pivot*rect - textureRectOffset), pixelsToUnits y border del Sprite original.
        [Serializable] private sealed class SpriteMeta { public string name; public float px = 0.5f, py = 0.5f, ppu = 100f, bl, bb, br, bt; }
        [Serializable] private sealed class SpriteMetaList { public SpriteMeta[] items = new SpriteMeta[0]; }
        private static readonly Dictionary<string, Dictionary<string, SpriteMeta>> metas = new Dictionary<string, Dictionary<string, SpriteMeta>>();
        private static SpriteMeta Meta(string v, string name)
        {
            Dictionary<string, SpriteMeta> d;
            if (!metas.TryGetValue(v, out d))
            {
                d = new Dictionary<string, SpriteMeta>();
                try
                {
                    string jf = System.IO.Path.Combine(Application.streamingAssetsPath, "Recovered606/UiConfig/" + v + "/sprites.json");
                    if (System.IO.File.Exists(jf)) foreach (var it in JsonUtility.FromJson<SpriteMetaList>(System.IO.File.ReadAllText(jf)).items) d[it.name] = it;
                }
                catch (Exception) { }
                metas[v] = d;
            }
            SpriteMeta r; return d.TryGetValue(name, out r) ? r : null;
        }
        public static AudioClip[] BfClickSound => List("bf");
        public static AudioClip[] GfClickSound => List("gf");

        // SEPlayer: seReplacements[name] -> clip de la variante (null si no hay reemplazo).
        public static AudioClip SeReplacement(string name)
        {
            string v = Variant, k = v + "/" + name; AudioClip c;
            if (se.TryGetValue(k, out c)) return c;
            var m = Load(v); string rep = null;
            for (int i = 0; i < m.seKeys.Length; i++) if (m.seKeys[i] == name) rep = m.seValues[i];
            c = rep != null ? Resources.Load<AudioClip>("RecoveredUiConfig/" + v + "/se/" + rep) : null;
            return se[k] = c;
        }
    }
}
