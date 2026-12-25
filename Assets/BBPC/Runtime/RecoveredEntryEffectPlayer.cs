using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // Entry Effects (bundles CDN android_entry_effect_* / android_*_effect_*; descriptor "animation":{url,md5} de shop/goods/entryeffect y de user.entry_effects).
    // Original: EntryEffectManager.LoadAsync -> CheckLocal (cache md5) -> BuildCacheFromBundle: entry_effect_config (EntryEffectConfig: prefab, prefabOnLeftSide, roleAnimatorController,
    // animDurationMs...). RoleDecorEntryEffectPart.PlayAll activa el prefab (Animator "entry_effect") dentro del contentContainer de RoleDecorContainer y el controller del rol (ShowEffect).
    // Port: EntryEffectWorker.exe (AssetStudio, separado de StagePackWorker para no invalidar el cache de canciones) convierte el bundle a ee.json + sprites/audio wav;
    // este archivo lo descarga, convierte, reconstruye la jerarquia (SpriteRenderer, SpriteMask, AudioSource, ParticleSystem via RecoveredParticleBuilder.ApplySystem por reflexion)
    // y reproduce las curvas del AnimationClip tal cual (Hermite). API: Prepare(...) -> Pack; Play(pack, parent, left, onFinished).
    // Diferencias conocidas (ESTADO_PORT.md): el controller del rol (entry_right: escala/color/_BloomingColor del rol, RoleEntryAnim.DealTransfer) no se aplica todavia; sin combo (UI Canvas).
    public sealed class RecoveredEntryEffectPlayer : MonoBehaviour
    {
        public const int EffectLayer = 29;
        public sealed class Pack
        {
            public string dir; public Dictionary<string, object> root;
            public readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
            public readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
            public readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
            public readonly Dictionary<string, AudioClip> audio = new Dictionary<string, AudioClip>();
            public readonly Dictionary<string, Dictionary<string, object>> clips = new Dictionary<string, Dictionary<string, object>>();
            public readonly Dictionary<string, Dictionary<string, object>> controllers = new Dictionary<string, Dictionary<string, object>>();
            public readonly List<Texture2D> textures = new List<Texture2D>(); public Material bloom;
            public float DurationSec { get { var c = root["config"] as Dictionary<string, object>; return (float)Num(c, "animDurationMs") / 1000f; } }
        }

        static readonly Dictionary<string, Pack> cache = new Dictionary<string, Pack>();
        static readonly Dictionary<string, string> failures = new Dictionary<string, string>();

        // ---- JSON helpers (MiniJson de RecoveredParticleBuilder, por reflexion: archivo de otra zona) ----
        static MethodInfo jsonParse;
        internal static object ParseJson(string t)
        {
            if (jsonParse == null) jsonParse = typeof(RecoveredParticleBuilder).GetNestedType("MiniJson", BindingFlags.NonPublic).GetMethod("Parse", BindingFlags.Public | BindingFlags.Static);
            return jsonParse.Invoke(null, new object[] { t });
        }
        internal static double Num(Dictionary<string, object> d, string k) { object o; if (d != null && d.TryGetValue(k, out o)) { if (o is double) return (double)o; if (o is bool) return (bool)o ? 1 : 0; } return 0; }
        internal static bool Bool(Dictionary<string, object> d, string k, bool def = false) { object o; if (d != null && d.TryGetValue(k, out o)) { if (o is bool) return (bool)o; if (o is double) return (double)o != 0; } return def; }
        internal static string Str(Dictionary<string, object> d, string k) { object o; return d != null && d.TryGetValue(k, out o) ? o as string : null; }
        internal static Dictionary<string, object> Dic(Dictionary<string, object> d, string k) { object o; return d != null && d.TryGetValue(k, out o) ? o as Dictionary<string, object> : null; }
        internal static List<object> Lst(Dictionary<string, object> d, string k) { object o; return d != null && d.TryGetValue(k, out o) ? o as List<object> : null; }
        static Vector3 V3(List<object> l) { return l == null || l.Count < 3 ? Vector3.zero : new Vector3((float)(double)l[0], (float)(double)l[1], (float)(double)l[2]); }
        static float Fl(object o) { return o is double ? (float)(double)o : 0f; }

        // ---- Descarga + conversion + carga ----------------------------------------------------------------------------------------
        public static string Failure(string md5) { string e; return md5 != null && failures.TryGetValue(md5, out e) ? e : null; }
        // Efectos de Rango/VIP/God/WorldBoss: viven en Resources del APK (EntryEffectManager.CheckLocal); convertidos con EntryEffectWorker + ee_fill_particles.py y enviados en StreamingAssets/Recovered606/EntryEffects/<nombre>.
        // Carpeta ya convertida por otro modo del worker (pk_bar/display). null si no existe: no es un error.
        public static Pack FromDirectory(string dir, string key)
        {
            Pack p; if (cache.TryGetValue(dir, out p)) return p; if (!File.Exists(Path.Combine(dir, "ee.json"))) return null;
            try { p = Load(dir, key); cache[dir] = p; return p; } catch (Exception e) { Debug.LogException(e); return null; }
        }
        public static Pack Shipped(string name)
        {
            Pack p; string key = "shipped:" + name; if (cache.TryGetValue(key, out p)) return p;
            string dir = Path.Combine(Application.streamingAssetsPath, "Recovered606/EntryEffects/" + name);
            if (!File.Exists(Path.Combine(dir, "ee.json"))) { Debug.LogWarning("[BBPC.EntryEffect] efecto empaquetado ausente: " + name); return null; }
            try { p = Load(dir, name); cache[key] = p; return p; } catch (Exception e) { Debug.LogException(e); return null; }
        }
        public static Pack Cached(string md5) { Pack p; return md5 != null && cache.TryGetValue(md5, out p) ? p : null; }

        public static IEnumerator Prepare(RemoteSongFile anim, Action<Pack> done, Action<string> failed, Func<bool> cancelled = null)
        {
            if (!RecoveredReadContracts.ValidRemoteFile(anim)) { failed("descriptor animation invalido"); yield break; }
            string md5 = anim.md5.ToLowerInvariant();
            Pack hit; if (cache.TryGetValue(md5, out hit)) { done(hit); yield break; }
            string cached; if (failures.TryGetValue(md5, out cached)) { failed(cached); yield break; }
            string converter = Path.Combine(Application.streamingAssetsPath, "Recovered606/StageConverter"), exe = Path.Combine(converter, "EntryEffectWorker.exe");
            if (!File.Exists(exe)) { failed("EntryEffectWorker.exe no incluido en esta build"); yield break; }
            string transport = Path.Combine(RecoveredStorage.Root, "BBPC.Content606/transport"), bundle = Path.Combine(transport, md5);
            string dir = Path.Combine(RecoveredStorage.Root, "BBPC.Content606/entry-effects/" + md5 + "-v5"); // v5: targetSpriteMaskInteraction
            bool haveSource = File.Exists(Path.Combine(dir, "ee.json")) && File.Exists(Path.Combine(dir, "result.json"));
            if (!haveSource)
            {
                bool valid = File.Exists(bundle) && RecoveredContentBytes.Hash(File.ReadAllBytes(bundle), true) == md5;
                if (!valid)
                {
                    using (var req = UnityWebRequest.Get(anim.url))
                    {
                        req.timeout = 30; var op = req.SendWebRequest();
                        while (!op.isDone) { if (cancelled != null && cancelled()) { req.Abort(); yield break; } yield return null; }
                        if (req.result != UnityWebRequest.Result.Success || req.responseCode != 200) { Fail(md5, failed, "descarga " + req.responseCode + " " + req.error); yield break; }
                        var bytes = req.downloadHandler.data;
                        if (RecoveredContentBytes.Hash(bytes, true) != md5) { Fail(md5, failed, "md5 del bundle no coincide"); yield break; }
                        Directory.CreateDirectory(transport); string tmp = bundle + ".part"; File.WriteAllBytes(tmp, bytes); if (File.Exists(bundle)) File.Delete(bundle); File.Move(tmp, bundle);
                    }
                }
                string err = null; var task = Task.Run(() => { try { RunWorker(converter, exe, bundle, md5, dir); } catch (Exception e) { err = e.GetType().Name + ": " + e.Message; } });
                while (!task.IsCompleted) { if (cancelled != null && cancelled()) yield break; yield return null; }
                if (err != null) { Fail(md5, failed, err); yield break; }
            }
            Pack pack = null; string loadError = null;
            try { pack = Load(dir, md5); } catch (Exception e) { loadError = e.GetType().Name + ": " + e.Message; Debug.LogException(e); }
            if (pack == null) { Fail(md5, failed, loadError ?? "carga"); yield break; }
            cache[md5] = pack; done(pack);
        }
        static void Fail(string md5, Action<string> failed, string why) { failures[md5] = why; Debug.LogWarning("[BBPC.EntryEffect] " + md5 + ": " + why); failed(why); }

        static void RunWorker(string converter, string exe, string bundle, string md5, string dir)
        {
            Directory.CreateDirectory(dir);
            string job = Path.Combine(dir, "job.json");
            File.WriteAllText(job, "{\"bundle\":\"" + bundle.Replace("\\", "/") + "\",\"md5\":\"" + md5 + "\"}");
            string schema = Path.Combine(converter, "schema.bundle");
            var start = new ProcessStartInfo(exe, "\"" + job + "\" \"" + dir + "\" \"" + schema + "\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = converter, RedirectStandardError = true, RedirectStandardOutput = true };
            using (var p = Process.Start(start))
            {
                var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(120000)) { p.Kill(); throw new TimeoutException("EntryEffectWorker > 120 s"); }
                Task.WaitAll(o, e); File.WriteAllText(Path.Combine(dir, "conversion.log"), o.Result + e.Result);
                if (p.ExitCode != 0) { string r = Path.Combine(dir, "result.json"); throw new NotSupportedException(File.Exists(r) ? File.ReadAllText(r) : "worker sin receipt"); }
            }
        }

        static Pack Load(string dir, string md5)
        {
            var receipt = ParseJson(File.ReadAllText(Path.Combine(dir, "result.json"))) as Dictionary<string, object>;
            if (!Bool(receipt, "success")) throw new InvalidDataException("conversion fallida: " + Str(receipt, "error"));
            var p = new Pack { dir = dir };
            p.root = ParseJson(File.ReadAllText(Path.Combine(dir, "ee.json"))) as Dictionary<string, object>;
            if (Str(p.root, "bundleMd5") != md5) throw new InvalidDataException("ee.json de otro bundle");
            var texByFile = new Dictionary<string, Texture2D>();
            foreach (var o in Lst(p.root, "sprites"))
            {
                var s = (Dictionary<string, object>)o; string res = Str(s, "resource"); Texture2D tex;
                if (!texByFile.TryGetValue(res, out tex)) { tex = LoadTex(Path.Combine(dir, res)); tex.name = res; texByFile[res] = tex; p.textures.Add(tex); }
                var rl = Lst(s, "rect"); var rect = rl == null ? new Rect(0, 0, tex.width, tex.height) : new Rect(Fl(rl[0]), Fl(rl[1]), Fl(rl[2]), Fl(rl[3]));
                rect = Rect.MinMaxRect(Mathf.Max(0, rect.xMin), Mathf.Max(0, rect.yMin), Mathf.Min(tex.width, rect.xMax), Mathf.Min(tex.height, rect.yMax));
                var pv = Lst(s, "pivot"); var bl = Lst(s, "border"); float ppu = Fl(s["ppu"]);
                var spr = Sprite.Create(tex, rect, new Vector2(Fl(pv[0]), Fl(pv[1])), ppu, 0, SpriteMeshType.FullRect, bl == null ? Vector4.zero : new Vector4(Fl(bl[0]), Fl(bl[1]), Fl(bl[2]), Fl(bl[3])));
                var vs = Lst(s, "vertices"); var ts = Lst(s, "triangles");
                if (vs != null && ts != null)
                {
                    var real = spr.rect; var pivotPx = new Vector2(Fl(pv[0]) * real.width, Fl(pv[1]) * real.height);
                    var pts = new Vector2[vs.Count]; for (int i = 0; i < pts.Length; i++) { var v = (List<object>)vs[i]; pts[i] = new Vector2(Mathf.Clamp(Fl(v[0]) * ppu + pivotPx.x, 0, real.width), Mathf.Clamp(Fl(v[1]) * ppu + pivotPx.y, 0, real.height)); }
                    var tri = new ushort[ts.Count]; for (int i = 0; i < tri.Length; i++) tri[i] = (ushort)Fl(ts[i]);
                    spr.OverrideGeometry(pts, tri);
                }
                spr.name = Str(s, "name") ?? Str(s, "id"); p.sprites[Str(s, "id")] = spr;
            }
            foreach (var o in Lst(p.root, "audio"))
            {
                var a = (Dictionary<string, object>)o; string f = Str(a, "file"); if (f == null) continue;
                var clip = WavClip(Path.Combine(dir, f), Str(a, "name")); if (clip != null) p.audio[Str(a, "id")] = clip;
            }
            foreach (var o in Lst(p.root, "materials"))
            {
                var m = (Dictionary<string, object>)o; var mat = MakeMaterial(m, dir, p); if (mat != null) { p.materials[Str(m, "id")] = mat; if (Str(m, "shader") == "Unlit/Blooming2D" && p.bloom == null) p.bloom = mat; }
            }
            foreach (var o in Lst(p.root, "clips")) { var c = (Dictionary<string, object>)o; p.clips[Str(c, "id")] = c; }
            foreach (var o in Lst(p.root, "controllers")) { var c = (Dictionary<string, object>)o; p.controllers[Str(c, "id")] = c; }
            var warn = Lst(p.root, "warnings"); if (warn != null && warn.Count > 0) { var sb = new System.Text.StringBuilder(); foreach (var w in warn) sb.Append("\n  ").Append(w); Debug.Log("[BBPC.EntryEffect] " + warn.Count + " avisos de conversion " + md5 + ":" + sb); } // una sola entrada (antes 1 Debug.Log con stack por aviso: parecian excepciones)
            return p;
        }

        static Texture2D LoadTex(string path)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            if (!ImageConversion.LoadImage(t, File.ReadAllBytes(path), true)) throw new InvalidDataException("PNG no decodifica: " + path);
            return t;
        }

        // RIFF/WAVE PCM 16 (salida de FMOD en el conversor).
        static AudioClip WavClip(string path, string name)
        {
            var b = File.ReadAllBytes(path);
            if (b.Length < 44 || b[0] != 'R' || b[8] != 'W') { Debug.LogWarning("[BBPC.EntryEffect] wav invalido " + path); return null; }
            int pos = 12, ch = 0, rate = 0, bits = 0, fmt = 0, dataPos = -1, dataLen = 0;
            while (pos + 8 <= b.Length)
            {
                string id = System.Text.Encoding.ASCII.GetString(b, pos, 4); int len = BitConverter.ToInt32(b, pos + 4);
                if (id == "fmt ") { fmt = BitConverter.ToInt16(b, pos + 8); ch = BitConverter.ToInt16(b, pos + 10); rate = BitConverter.ToInt32(b, pos + 12); bits = BitConverter.ToInt16(b, pos + 22); }
                else if (id == "data") { dataPos = pos + 8; dataLen = Math.Min(len, b.Length - dataPos); break; }
                pos += 8 + len + (len & 1);
            }
            if (dataPos < 0 || ch < 1 || (fmt != 1 && fmt != 3)) { Debug.LogWarning("[BBPC.EntryEffect] wav no soportado fmt=" + fmt + " " + path); return null; }
            int bytes = bits / 8, n = dataLen / bytes; var f = new float[n];
            for (int i = 0; i < n; i++) f[i] = bits == 16 ? BitConverter.ToInt16(b, dataPos + i * 2) / 32768f : bits == 32 && fmt == 3 ? BitConverter.ToSingle(b, dataPos + i * 4) : bits == 8 ? (b[dataPos + i] - 128) / 128f : 0f;
            var clip = AudioClip.Create(name ?? "ee", n / ch, ch, rate, false); clip.SetData(f, 0); return clip;
        }

        static Material MakeMaterial(Dictionary<string, object> m, string dir, Pack p)
        {
            string shader = Str(m, "shader"); Shader sh = null;
            if (shader == "?" || shader == null) return null; // Sprites-Default (builtin): material por defecto del SpriteRenderer
            sh = Shader.Find(shader == "Unlit/Blooming2D" ? "BBPC/Blooming2D" : shader == "Sprites/Color" ? "BBPC/SpritesColor" : shader == "Sprites/Overlay" ? "BBPC/SpritesOverlay" : shader == "Particles/Standard Unlit" ? "BBPC/ParticlesStandardUnlit"
                : shader == "TapMusic/S29/Spreading Attack Mist" ? "BBPC/S29SpreadingMist" : shader == "TapMusic/S29/Full Background Fog" ? "BBPC/S29BackgroundFog" : shader == "TapMusic/S29/Corrosion Particles" ? "BBPC/S29CorrosionParticles" : shader); // shaders propios de los bundles win_animation de S29, transcritos en Resources/Shaders
            if (sh == null) { Debug.LogWarning("[BBPC.EntryEffect] shader no disponible: " + shader + " (material " + Str(m, "name") + "); se usa el material por defecto"); return null; }
            var mat = new Material(sh) { name = Str(m, "name") };
            var cols = Dic(m, "colors"); if (cols != null) foreach (var kv in cols) { var l = kv.Value as List<object>; if (l != null && l.Count == 4 && mat.HasProperty(kv.Key)) mat.SetColor(kv.Key, new Color(Fl(l[0]), Fl(l[1]), Fl(l[2]), Fl(l[3]))); }
            var fl = Dic(m, "floats"); if (fl != null) foreach (var kv in fl) if (kv.Value is double && mat.HasProperty(kv.Key)) mat.SetFloat(kv.Key, (float)(double)kv.Value);
            foreach (var o in Lst(m, "textures"))
            {
                var t = (Dictionary<string, object>)o; string prop = Str(t, "prop"); if (!mat.HasProperty(prop)) continue;
                var tex = LoadTex(Path.Combine(dir, Str(t, "file"))); p.textures.Add(tex); mat.SetTexture(prop, tex);
                var sc = Lst(t, "scale"); var of = Lst(t, "offset"); mat.SetTextureScale(prop, new Vector2(Fl(sc[0]), Fl(sc[1]))); mat.SetTextureOffset(prop, new Vector2(Fl(of[0]), Fl(of[1])));
            }
            return mat;
        }

        // ---- Instanciacion + reproduccion ------------------------------------------------------------------------------------------
        sealed class Track
        {
            public Transform target; public string comp, prop; public AnimationCurve curve; public float[] times; public Sprite[] sprites; public bool stepSprite;
            public Component renderer;
        }
        sealed class Anim
        {
            public Transform owner; public Dictionary<string, object> controller, state; public Dictionary<string, object> clip; public List<Track> tracks = new List<Track>(); public float time, played; public bool finished;
        }

        int layer = EffectLayer; Pack pack; Action onFinished; readonly List<Anim> anims = new List<Anim>(); readonly List<AudioSource> sources = new List<AudioSource>(); readonly List<ParticleSystem> systems = new List<ParticleSystem>();
        readonly Dictionary<Renderer, MaterialPropertyBlock> blocks = new Dictionary<Renderer, MaterialPropertyBlock>(); readonly Dictionary<string, Color> matColors = new Dictionary<string, Color>(); readonly Dictionary<Transform, Vector3> eulers = new Dictionary<Transform, Vector3>(); readonly List<AudioSource> autoPlay = new List<AudioSource>(); readonly HashSet<AudioSource> animatedAudio = new HashSet<AudioSource>();
        Anim roleAnim; Transform roleDummy; GameObject role; Vector3 roleOrigScale, roleOrigPos, roleOrigEuler; SpriteRenderer[] roleSrs; ParticleSystemRenderer[] rolePrs; SpriteMaskInteraction[] roleSrMask, rolePrMask; int exMask; Material[] roleOrigMats; Material roleSwapMat; string roleSwapId; bool hidDbg; readonly Dictionary<string, Color> roleProps = new Dictionary<string, Color>(); bool roleMatApplied;
        float elapsed, duration; bool done; public bool Finished { get { return done; } }

        // parent: contentContainer (el prefab del efecto se instancia en su origen, como RoleDecorEntryEffectPart.LoadContent). left: usa prefabOnLeftSide si existe.
        public static RecoveredEntryEffectPlayer Play(Pack pack, Transform parent, bool left, Action onFinished, int layer = EffectLayer)
        {
            var go = new GameObject("BBPC EntryEffect"); go.transform.SetParent(parent, false); go.layer = layer;
            var pl = go.AddComponent<RecoveredEntryEffectPlayer>(); pl.pack = pack; pl.onFinished = onFinished; pl.layer = layer;
            var node = left ? Dic(pack.root, "prefabLeft") : null; if (node == null) node = Dic(pack.root, "prefab");
            pl.duration = pack.DurationSec;
            pl.Build(node, go.transform);
            return pl;
        }

        Mesh OwnMesh(Dictionary<string, object> d)
        {
            string id = Str(d, "id"); if (id != null && pack.meshes.TryGetValue(id, out var m) && m != null) return m;
            int n = (int)Num(d, "count"); m = new Mesh { name = Str(d, "name") }; if (n > 65535) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            var v = Lst(d, "vertices"); var vs = new Vector3[n]; for (int i = 0; i < n; i++) vs[i] = new Vector3(Fl(v[i * 3]), Fl(v[i * 3 + 1]), Fl(v[i * 3 + 2])); m.vertices = vs;
            var o = Lst(d, "normals"); if (o != null) { int c = o.Count / n; var ns = new Vector3[n]; for (int i = 0; i < n; i++) ns[i] = new Vector3(Fl(o[i * c]), Fl(o[i * c + 1]), Fl(o[i * c + 2])); m.normals = ns; }
            o = Lst(d, "uv"); if (o != null) { int c = o.Count / n; var us = new Vector2[n]; for (int i = 0; i < n; i++) us[i] = new Vector2(Fl(o[i * c]), Fl(o[i * c + 1])); m.uv = us; }
            o = Lst(d, "colors"); if (o != null && o.Count == n * 4) { var cs = new Color[n]; for (int i = 0; i < n; i++) cs[i] = new Color(Fl(o[i * 4]), Fl(o[i * 4 + 1]), Fl(o[i * 4 + 2]), Fl(o[i * 4 + 3])); m.colors = cs; }
            var subs = Lst(d, "submeshes"); m.subMeshCount = subs.Count; for (int k = 0; k < subs.Count; k++) { var ix = (List<object>)subs[k]; var tr = new int[ix.Count]; for (int i = 0; i < tr.Length; i++) tr[i] = (int)Fl(ix[i]); m.SetTriangles(tr, k); }
            m.RecalculateBounds(); if (id != null) pack.meshes[id] = m; return m;
        }

        void Build(Dictionary<string, object> node, Transform parent)
        {
            var root = BuildNode(node, parent, null);
            // arranca el Animator del prefab en el estado por defecto (RoleDecorEntryEffectPart.PlayAll activa el contenido y su Animator)
            foreach (var a in anims) StartAnim(a);
            foreach (var au in autoPlay) PlayAuto(au);
        }
        // playOnAwake: Unity solo reproduce al habilitarse (GO activo + componente habilitado); Play() sobre uno inactivo no suena ("Can not play a disabled audio source").
        int audioStarted;
        void PlayAuto(AudioSource au) { if (au == null || au.clip == null || animatedAudio.Contains(au) || au.isPlaying || !au.isActiveAndEnabled) return; au.Play(); if (audioStarted++ == 0) Debug.Log("[BBPC.EntryEffect] audio: Play clip=" + au.clip.name + " mute=" + au.mute + " (1ª de " + autoPlay.Count + " AudioSource playOnAwake)"); }

        Transform BuildNode(Dictionary<string, object> n, Transform parent, string path)
        {
            var go = new GameObject(Str(n, "name")); go.layer = layer; var t = go.transform; t.SetParent(parent, false);
            t.localPosition = V3(Lst(n, "position")); var r = Lst(n, "rotation"); t.localRotation = new Quaternion(Fl(r[0]), Fl(r[1]), Fl(r[2]), Fl(r[3])); t.localScale = V3(Lst(n, "scale"));
            go.SetActive(false);
            var sr = Dic(n, "spriteRenderer");
            if (sr != null)
            {
                var c = go.AddComponent<SpriteRenderer>(); string sid = Str(sr, "sprite"); Sprite sp; if (sid != null && pack.sprites.TryGetValue(sid, out sp)) c.sprite = sp;
                var col = Lst(sr, "color"); c.color = new Color(Fl(col[0]), Fl(col[1]), Fl(col[2]), Fl(col[3])); c.flipX = Bool(sr, "flipX"); c.flipY = Bool(sr, "flipY"); c.sortingOrder = (int)Num(sr, "sortingOrder");
                int dm = (int)Num(sr, "drawMode"); c.drawMode = (SpriteDrawMode)dm; var sz = Lst(sr, "size"); if (dm != 0 && sz != null) c.size = new Vector2(Fl(sz[0]), Fl(sz[1]));
                c.maskInteraction = (SpriteMaskInteraction)(int)Num(sr, "maskInteraction"); c.enabled = Bool(sr, "enabled", true);
                string mid = Str(sr, "material"); Material mat; if (mid != null && pack.materials.TryGetValue(mid, out mat)) c.sharedMaterial = mat;
            }
            var sg = Dic(n, "sortingGroup"); if (sg != null) { var c = go.AddComponent<UnityEngine.Rendering.SortingGroup>(); c.sortingOrder = (int)Num(sg, "order"); c.enabled = Bool(sg, "enabled", true); }
            var mr = Dic(n, "meshRenderer");
            if (mr != null)
            {
                if (Str(n, "mesh") == "Quad") go.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx"); // malla incorporada de Unity (fileID 10210)
                else if (Dic(n, "meshData") != null) go.AddComponent<MeshFilter>().sharedMesh = OwnMesh(Dic(n, "meshData")); // malla propia del paquete (godentry g1/g2)
                var c = go.AddComponent<MeshRenderer>(); string mid = Str(mr, "material"); Material mat; if (mid != null && pack.materials.TryGetValue(mid, out mat)) c.sharedMaterial = mat;
                c.sortingOrder = (int)Num(mr, "sortingOrder"); c.enabled = Bool(mr, "enabled", true); c.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; c.receiveShadows = false;
            }
            var sm = Dic(n, "spriteMask");
            if (sm != null)
            {
                var c = go.AddComponent<SpriteMask>(); string sid = Str(sm, "sprite"); Sprite sp; if (sid != null && pack.sprites.TryGetValue(sid, out sp)) c.sprite = sp;
                c.alphaCutoff = (float)Num(sm, "alphaCutoff"); c.isCustomRangeActive = Bool(sm, "isCustomRange");
                c.frontSortingOrder = (int)Num(sm, "frontSortingOrder"); c.backSortingOrder = (int)Num(sm, "backSortingOrder"); c.enabled = Bool(sm, "enabled", true);
            }
            var au = Dic(n, "audioSource");
            if (au != null)
            {
                var a = go.AddComponent<AudioSource>(); a.playOnAwake = false; a.spatialBlend = 0; a.volume = (float)Num(au, "volume"); a.pitch = (float)Num(au, "pitch"); a.loop = Bool(au, "loop"); a.mute = Bool(au, "mute");
                string cid = Str(au, "clip"); AudioClip ac; if (cid != null && pack.audio.TryGetValue(cid, out ac)) a.clip = ac;
                // GroupedAudio.Awake (0x2C6DB5C): AudioSource.outputAudioMixerGroup = AudioManager.MixerGroup[mixerGroupType] (BGM=0, SFX=10000, SFX_PlayRoom=15000, MidEffect=17500). El port no tiene AudioMixer: el grupo solo equivale a los interruptores BGM/SE de ajustes.
                if (n.ContainsKey("mixerGroupType")) { int mg = (int)Num(n, "mixerGroupType"); if (mg == 0 ? !RecoveredSoundManager.BgmOn : !RecoveredSoundManager.EffectOn) a.mute = true; }
                // El original lo anima con m_Enabled: playOnAwake arranca al habilitarse. Aqui: bandera 'enabled' inicial; Play lo dispara la curva o, sin curva, al activarse.
                sources.Add(a); if (Bool(au, "enabled", true) && Bool(au, "playOnAwake", true)) autoPlay.Add(a);
            }
            var ps = Dic(n, "particleSystem");
            if (ps != null)
            {
                var sys = go.GetComponent<ParticleSystem>() ?? go.AddComponent<ParticleSystem>(); var psr = go.GetComponent<ParticleSystemRenderer>();
                sys.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                ParticleApplySystem(sys, ps, Str(n, "name"));
                RecoveredStageParticles.LinkSubEmitters(go, sys, n, ps);
                var pr = Dic(n, "particleRenderer"); if (pr != null) { ParticleApplyRenderer(psr, pr); psr.enabled = Bool(pr, "m_Enabled", true); psr.sortingOrder = (int)Num(Dic(n, "particleSorting"), "order"); }
                string pm = Str(n, "particleMaterial"); Material mat; if (pm != null && pack.materials.TryGetValue(pm, out mat)) psr.sharedMaterial = mat;
                RecoveredStageParticles.ApplySprites(sys, psr, ps, pack.dir); // UVModule modo Sprites: tex/texRect del conversor
                var main = sys.main; main.playOnAwake = Bool(ps, "playOnAwake", true); main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate; systems.Add(sys);
            }
            var children = Lst(n, "children"); string np = path == null ? "" : (path == "" ? Str(n, "name") : path + "/" + Str(n, "name"));
            foreach (var c in children) BuildNode((Dictionary<string, object>)c, t, np);
            string ctl = Str(n, "animator");
            if (ctl != null && Bool(n, "animatorEnabled", true)) { Dictionary<string, object> cd; if (pack.controllers.TryGetValue(ctl, out cd)) anims.Add(new Anim { owner = t, controller = cd }); }
            go.SetActive(Bool(n, "active", true));
            return t;
        }

        static MethodInfo applySystem, applyRenderer;
        static void ParticleApplySystem(ParticleSystem ps, Dictionary<string, object> d, string name)
        {
            if (applySystem == null) applySystem = typeof(RecoveredParticleBuilder).GetMethod("ApplySystem", BindingFlags.NonPublic | BindingFlags.Static);
            RecoveredParticleBuilder.subExternal = true; // SubModule lo enlaza RecoveredStageParticles.LinkSubEmitters (BuildNode)
            try { applySystem.Invoke(null, new object[] { ps, d, "entry_effect/" + name }); } finally { RecoveredParticleBuilder.subExternal = false; }
        }
        static void ParticleApplyRenderer(ParticleSystemRenderer r, Dictionary<string, object> d)
        {
            if (applyRenderer == null) applyRenderer = typeof(RecoveredParticleBuilder).GetMethod("ApplyRenderer", BindingFlags.NonPublic | BindingFlags.Static);
            applyRenderer.Invoke(null, new object[] { r, d });
        }

        void StartAnim(Anim a)
        {
            int def = (int)Num(a.controller, "defaultState"); var states = Lst(a.controller, "states");
            if (def < 0 || def >= states.Count) return;
            a.state = (Dictionary<string, object>)states[def]; string cid = Str(a.state, "clip");
            if (string.IsNullOrEmpty(cid) || !pack.clips.TryGetValue(cid, out a.clip)) return;
            foreach (var o in Lst(a.clip, "curves")) AddTrack(a, (Dictionary<string, object>)o, false);
            foreach (var o in Lst(a.clip, "sprites")) AddTrack(a, (Dictionary<string, object>)o, true);
            Evaluate(a, 0f);
        }

        void AddTrack(Anim a, Dictionary<string, object> c, bool sprite)
        {
            string path = Str(c, "path"); var tr = string.IsNullOrEmpty(path) ? a.owner : a.owner.Find(path);
            if (tr == null) { Debug.LogWarning("[BBPC.EntryEffect] ruta de curva sin objeto: " + path); return; }
            var t = new Track { target = tr, comp = Str(c, "comp"), prop = Str(c, "prop") }; var keys = Lst(c, "keys"); if (t.comp == "AudioSource" && t.prop == "m_Enabled") { var aus = tr.GetComponent<AudioSource>(); if (aus != null) animatedAudio.Add(aus); }
            if (sprite)
            {
                t.stepSprite = true; t.times = new float[keys.Count]; t.sprites = new Sprite[keys.Count];
                for (int i = 0; i < keys.Count; i++) { var k = (Dictionary<string, object>)keys[i]; t.times[i] = (float)Num(k, "t"); string sid = Str(k, "sprite"); Sprite sp = null; if (sid != null) pack.sprites.TryGetValue(sid, out sp); t.sprites[i] = sp; }
            }
            else
            {
                var kf = new Keyframe[keys.Count];
                for (int i = 0; i < kf.Length; i++)
                {
                    var k = (Dictionary<string, object>)keys[i]; float inS = (float)Num(k, "i"), outS = (float)Num(k, "o");
                    if (Bool(k, "infIn")) inS = float.PositiveInfinity; if (Bool(k, "infOut")) outS = float.PositiveInfinity;
                    kf[i] = new Keyframe((float)Num(k, "t"), (float)Num(k, "v"), inS, outS);
                }
                t.curve = new AnimationCurve(kf);
            }
            a.tracks.Add(t);
        }

        // RoleDecorEntryEffectPart.InitEffectRoleAnim + PlayAll: el Animator con roleAnimatorController (ShowEffect) anima un objeto auxiliar (RoleEntryAnim) y DealTransfer copia
        // transform y propiedades de material (_Color/_BloomingColor, transferredShaderParams) a los SpriteRenderer del rol, que pasa a usar el material del efecto (Blooming2D).
        public void AttachRole(GameObject roleObj)
        {
            string ctl = Str(pack.root, "roleController"); Dictionary<string, object> cd;
            if (roleObj == null || ctl == null || !pack.controllers.TryGetValue(ctl, out cd)) return;
            role = roleObj; roleOrigScale = role.transform.localScale; roleOrigPos = role.transform.localPosition; roleOrigEuler = role.transform.localEulerAngles;
            roleSrs = role.GetComponentsInChildren<SpriteRenderer>(true); roleOrigMats = new Material[roleSrs.Length]; for (int i = 0; i < roleSrs.Length; i++) roleOrigMats[i] = roleSrs[i].sharedMaterial; SaveMask();
            var go = new GameObject("RoleEntryAnim"); go.layer = layer; roleDummy = go.transform; roleDummy.SetParent(transform, false);
            var a = new Anim { owner = roleDummy, controller = cd }; var states = Lst(cd, "states"); int idx = (int)Num(cd, "defaultState");
            var st = (Dictionary<string, object>)states[idx];
            if (string.IsNullOrEmpty(Str(st, "clip"))) { foreach (var o in Lst(st, "transitions")) { var tr = (Dictionary<string, object>)o; var cs = Lst(tr, "conditions"); if (cs != null && cs.Count > 0 && Str((Dictionary<string, object>)cs[0], "param") == "ShowEffect") { idx = (int)Num(tr, "destination"); break; } } } // trigger ShowEffect
            a.state = (Dictionary<string, object>)states[idx]; string cid = Str(a.state, "clip");
            if (string.IsNullOrEmpty(cid) || !pack.clips.TryGetValue(cid, out a.clip)) { Destroy(go); return; }
            foreach (var o in Lst(a.clip, "curves")) AddTrack(a, (Dictionary<string, object>)o, false);
            anims.Add(a); roleAnim = a; Evaluate(a, 0f); ApplyRoleTransfer();
        }

        // RoleEntryAnim.DealTransfer (config: disableSpriteMaterialTransfer / disableSpriteRendererColorTransfer / transform transfer flags).
        Vector3 exPos = Vector3.zero, exEul = Vector3.zero, exScl = Vector3.one; // RoleEntryAnimExtra.ResetValues (0x2640210): pos 0, euler 0, escala 1
        void ApplyRoleTransfer()
        {
            if (role == null || roleDummy == null) return; var cfg = Dic(pack.root, "config");
            // RoleEntryAnim.DealTransfer (0x263EF04): transferencia del helper al pivote del rol segun TransformType (bit0 pos, bit1 euler, bit2 escala; tipo = ~disabledType) y, con
            // EnableContainerTransformTransfer, RoleEntryAnimExtra.containerPosition/EulerAngles/Scale al contentContainer (set local*, tipo ~disabledContainerTransformTransferType).
            if (!Bool(cfg, "disableSpriteMaskInteractionTransfer")) TransferMask();
            int st = ~(int)Num(cfg, "disabledSpriteRendererTransformTransferType") & 7, ct = ~(int)Num(cfg, "disabledContainerTransformTransferType") & 7;
            bool sprT = !Bool(cfg, "disableSpriteRendererTransformTransfer"), conT = !Bool(cfg, "disableContainerTransformTransfer");
            if (sprT || conT)
            {
                var d = roleDummy; Vector3 pos = roleOrigPos, scl = roleOrigScale, eul = roleOrigEuler; Vector3 de; bool hasE = eulers.TryGetValue(d, out de);
                if (sprT) { if ((st & 1) != 0) pos += d.localPosition; if ((st & 4) != 0) scl = Vector3.Scale(scl, d.localScale); if ((st & 2) != 0 && hasE) eul += de; }
                if (conT) { if ((ct & 1) != 0) pos += exPos; if ((ct & 4) != 0) scl = Vector3.Scale(scl, exScl); if ((ct & 2) != 0) eul += exEul; }
                role.transform.localPosition = pos; role.transform.localScale = scl; role.transform.localEulerAngles = eul;
            }
            // Material del helper (selfSpriteRenderer.sharedMaterial): lo anima el clip (curva m_Material -> clip.matSwaps, p.ej. "corrupt" = Sprites/Color en S28 fase 0); sin swap, el material del efecto (Blooming2D).
            // Original (DealTransfer 0x263EF04): new Material(helperMaterial) cacheado mientras no cambie, set_material en cada SpriteRenderer del rol y propiedades de transferredShaderParams desde el property block del helper.
            Material want = pack.bloom; string swapId = null;
            if (roleAnim != null) { var sw = Lst(roleAnim.clip, "matSwaps"); if (sw != null) foreach (var o in sw) { var keys = Lst((Dictionary<string, object>)o, "keys"); if (keys == null) continue; foreach (var k in keys) { var kd = (Dictionary<string, object>)k; if (Num(kd, "t") <= roleAnim.time + 1e-5) swapId = Str(kd, "material"); } } }
            if (swapId != null) { Material pm; if (pack.materials.TryGetValue(swapId, out pm)) { if (roleSwapId != swapId) { roleSwapMat = new Material(pm); roleSwapId = swapId; roleMatApplied = false; Debug.Log("[BBPC.EntryEffect] rol: material del helper " + pm.name + " (shader " + pm.shader.name + ") -> " + roleSrs.Length + " SpriteRenderer"); } want = roleSwapMat; } }
            if (!Bool(cfg, "disableSpriteMaterialTransfer") && want != null)
            {
                var mpb = new MaterialPropertyBlock();
                for (int i = 0; i < roleSrs.Length; i++)
                {
                    var sr = roleSrs[i]; if (sr == null) continue; if (!roleMatApplied) sr.sharedMaterial = want;
                    sr.GetPropertyBlock(mpb); foreach (var kv in roleProps) mpb.SetColor(kv.Key, kv.Value); sr.SetPropertyBlock(mpb);
                }
                roleMatApplied = true;
            }
        }

        // DealTransfer (0x263EF04) con EnableSpriteMaskInteractionTransfer: RoleEntryAnimExtra.targetSpriteMaskInteraction a todos los SpriteRenderer y ParticleSystemRenderer del rol (godentry: 1 hasta cruzar el portal).
        void TransferMask()
        {
            var m = (SpriteMaskInteraction)exMask; foreach (var sr in roleSrs) if (sr != null && sr.maskInteraction != m) sr.maskInteraction = m;
            if (rolePrs != null) foreach (var pr in rolePrs) if (pr != null && pr.maskInteraction != m) pr.maskInteraction = m;
        }
        void SaveMask()
        {
            rolePrs = role.GetComponentsInChildren<ParticleSystemRenderer>(true); roleSrMask = System.Array.ConvertAll(roleSrs, x => x.maskInteraction); rolePrMask = System.Array.ConvertAll(rolePrs, x => x.maskInteraction);
        }
        void RestoreMask()
        {
            if (roleSrs != null && roleSrMask != null) for (int i = 0; i < roleSrs.Length && i < roleSrMask.Length; i++) if (roleSrs[i] != null) roleSrs[i].maskInteraction = roleSrMask[i];
            if (rolePrs != null && rolePrMask != null) for (int i = 0; i < rolePrs.Length; i++) if (rolePrs[i] != null) rolePrs[i].maskInteraction = rolePrMask[i];
            rolePrs = null; roleSrMask = rolePrMask = null;
        }

        // StopPlayEntryEffect: corta el efecto y devuelve el rol a su estado.
        public void Break() { if (!done) { done = true; RestoreRole(); if (onFinished != null) onFinished(); } Destroy(gameObject); }
        void RestoreRole()
        {
            if (victimHelper != null) { ReleaseVictim(); return; }
            if (role == null || roleSrs == null) return; RestoreMask();
            for (int i = 0; i < roleSrs.Length; i++) if (roleSrs[i] != null) { roleSrs[i].sharedMaterial = roleOrigMats[i]; roleSrs[i].SetPropertyBlock(null); }
            role.transform.localScale = roleOrigScale; role.transform.localPosition = roleOrigPos; role.transform.localEulerAngles = roleOrigEuler; roleMatApplied = false; roleSwapId = null; if (roleSwapMat != null) Destroy(roleSwapMat); roleSwapMat = null; role = null;
        }

        // Animator con triggers (PkDisplayConfig): Hold mantiene el objeto vivo tras acabar el clip y sigue las transiciones del controller (estado actual y AnyState). Sin mezcla: cambio en seco.
        public bool Hold; readonly HashSet<string> triggers = new HashSet<string>();
        public void SetTrigger(string name) { triggers.Add(name); }
        void StepState(Anim a)
        {
            if (a.state == null) return; var states = Lst(a.controller, "states");
            foreach (var list in new[] { Lst(a.controller, "anyState"), Lst(a.state, "transitions") })
            {
                if (list == null) continue;
                foreach (var o in list)
                {
                    var tr = (Dictionary<string, object>)o; int dest = (int)Num(tr, "destination"); var cs = Lst(tr, "conditions"); bool exit = Bool(tr, "hasExitTime"); if (dest < 0 || dest >= states.Count || (cs == null || cs.Count == 0) && !exit) continue;
                    bool ok = true; if (cs != null) foreach (var c in cs) { var cd = (Dictionary<string, object>)c; if (Num(cd, "mode") != 1 || !triggers.Contains(Str(cd, "param") ?? "")) { ok = false; break; } }
                    float len = a.clip != null ? (float)Num(a.clip, "duration") : 0f; if (!ok || exit && a.played < len * (float)Num(tr, "exitTime")) continue;
                    if (cs != null) foreach (var c in cs) triggers.Remove(Str((Dictionary<string, object>)c, "param"));
                    a.state = (Dictionary<string, object>)states[dest]; a.clip = null; a.tracks.Clear(); a.time = a.played = 0f; a.finished = false;
                    string cid = Str(a.state, "clip"); if (string.IsNullOrEmpty(cid) || !pack.clips.TryGetValue(cid, out a.clip)) return;
                    foreach (var k in Lst(a.clip, "curves")) AddTrack(a, (Dictionary<string, object>)k, false); foreach (var k in Lst(a.clip, "sprites")) AddTrack(a, (Dictionary<string, object>)k, true);
                    Evaluate(a, 0f); return;
                }
            }
        }

        // ---- Victima de Legacy II (S29). RoleEntryAnim.DealTransfer 6.1 (0x265C6D0), en LateUpdate: el Animator con roleAnimatorController mueve un auxiliar con SpriteRenderer y se copia al rol
        // color = auxiliar * original; material nuevo a partir del material del auxiliar + transferredShaderParams; _UVRect = GetOuterUV(sprite); posicion = original + auxiliar (x invertida a la izquierda);
        // giro = auxiliar * original; escala = original * auxiliar. Al acabar animDurationMs se destruye el prefab (KeepEffectInstance 0) y el rol sigue en la ultima pose hasta que se destruye este objeto (GhostTime).
        // Solo lo usa RecoveredLegacyPresentation: AttachRole (S28, VIP, rango) no cambia.
        SpriteRenderer victimHelper; Color[] victimColors; MaterialPropertyBlock[] victimBlocks; Quaternion victimRot; bool victimLeft; Material victimMat; string victimMatId;
        public void AttachVictim(GameObject roleObj, bool left)
        {
            string ctl = Str(pack.root, "roleController"); Dictionary<string, object> cd; victimLeft = left;
            if (roleDummy == null)
            {
                var go = new GameObject("RoleEntryAnim"); go.layer = layer; roleDummy = go.transform; roleDummy.SetParent(transform, false); victimHelper = go.AddComponent<SpriteRenderer>(); // sin sprite: no dibuja nada
                if (ctl != null && pack.controllers.TryGetValue(ctl, out cd)) { roleAnim = new Anim { owner = roleDummy, controller = cd }; anims.Add(roleAnim); StartAnim(roleAnim); }
            }
            BindVictim(roleObj);
        }
        // RoleDecorRolePart.RebindCurrentRoleEntryTarget: si el rol cambia de prefab (nota Switch) la transferencia sigue sobre el nuevo.
        public void BindVictim(GameObject roleObj)
        {
            ReleaseVictim(); if (roleObj == null) return; role = roleObj; var pv = RecoveredRolePresentation.Pivot(role); roleOrigPos = pv.localPosition; roleOrigScale = pv.localScale; victimRot = pv.localRotation;
            roleSrs = role.GetComponentsInChildren<SpriteRenderer>(true); int n = roleSrs.Length; roleOrigMats = new Material[n]; SaveMask(); victimColors = new Color[n]; victimBlocks = new MaterialPropertyBlock[n];
            for (int i = 0; i < n; i++) { roleOrigMats[i] = roleSrs[i].sharedMaterial; victimColors[i] = roleSrs[i].color; if (roleSrs[i].HasPropertyBlock()) { victimBlocks[i] = new MaterialPropertyBlock(); roleSrs[i].GetPropertyBlock(victimBlocks[i]); } }
            ApplyVictim();
        }
        public GameObject Victim { get { return role; } }
        public void ApplyVictim()
        {
            if (role == null || roleDummy == null || victimHelper == null) return; var cfg = Dic(pack.root, "config"); var pv = RecoveredRolePresentation.Pivot(role);
            if (!Bool(cfg, "disableSpriteRendererTransformTransfer"))
            {
                int st = ~(int)Num(cfg, "disabledSpriteRendererTransformTransferType") & 7; var d = roleDummy;
                if ((st & 1) != 0) pv.localPosition = roleOrigPos + new Vector3(victimLeft ? -d.localPosition.x : d.localPosition.x, d.localPosition.y, d.localPosition.z);
                if ((st & 2) != 0) pv.localRotation = d.localRotation * victimRot; if ((st & 4) != 0) pv.localScale = Vector3.Scale(roleOrigScale, d.localScale);
            }
            if (!Bool(cfg, "disableSpriteMaskInteractionTransfer")) TransferMask();
            bool tint = !Bool(cfg, "disableSpriteRendererColorTransfer"), uv = Bool(cfg, "writeUVRectToShader"); string swap = null;
            if (!Bool(cfg, "disableSpriteMaterialTransfer") && roleAnim != null && roleAnim.clip != null) { var sw = Lst(roleAnim.clip, "matSwaps"); if (sw != null) foreach (var o in sw) foreach (var k in Lst((Dictionary<string, object>)o, "keys")) { var kd = (Dictionary<string, object>)k; if (Num(kd, "t") <= roleAnim.time + 1e-5) swap = Str(kd, "material"); } }
            if (swap != null && swap != victimMatId)
            {
                Material pm; victimMatId = swap; var old = victimMat;
                if (pack.materials.TryGetValue(swap, out pm)) { victimMat = new Material(pm); if (Debug.isDebugBuild) Debug.Log("[BBPC.Legacy] rol: material " + pm.name + " (" + pm.shader.name + ") en " + roleSrs.Length + " SpriteRenderer t=" + roleAnim.time.ToString("0.00")); }
                foreach (var sr in roleSrs) if (sr != null && victimMat != null) sr.sharedMaterial = victimMat; if (old != null && old != victimMat) Destroy(old);
            }
            if (victimMat != null) { var ps = Lst(cfg, "transferredShaderParams"); if (ps != null) foreach (var o in ps) { var pd = (Dictionary<string, object>)o; string nm = Str(pd, "name"); Color c; if ((int)Num(pd, "type") == 0 && nm != null && roleProps.TryGetValue(nm, out c)) victimMat.SetColor(nm, c); } }
            MaterialPropertyBlock b = null;
            for (int i = 0; i < roleSrs.Length; i++)
            {
                var sr = roleSrs[i]; if (sr == null) continue; if (tint) sr.color = victimHelper.color * victimColors[i];
                if (uv && victimMat != null && sr.sprite != null) { if (b == null) b = new MaterialPropertyBlock(); sr.GetPropertyBlock(b); b.SetVector("_UVRect", UnityEngine.Sprites.DataUtility.GetOuterUV(sr.sprite)); sr.SetPropertyBlock(b); }
            }
        }
        void ReleaseVictim()
        {
            RestoreMask();
            if (roleSrs != null) for (int i = 0; i < roleSrs.Length; i++) if (roleSrs[i] != null) { roleSrs[i].sharedMaterial = roleOrigMats[i]; roleSrs[i].color = victimColors[i]; roleSrs[i].SetPropertyBlock(victimBlocks[i]); }
            if (role != null) { var pv = RecoveredRolePresentation.Pivot(role); pv.localPosition = roleOrigPos; pv.localRotation = victimRot; pv.localScale = roleOrigScale; }
            if (victimMat != null) Destroy(victimMat); victimMat = null; victimMatId = null; roleSrs = null; role = null;
        }
        // JudgeState (0x285D434): al terminar animDurationMs solo queda la transferencia al rol.
        void FinishVictimEffect()
        {
            done = true; foreach (var s in sources) if (s != null) s.Stop(); sources.Clear(); autoPlay.Clear(); systems.Clear(); anims.RemoveAll(a => a != roleAnim);
            foreach (Transform c in transform) if (c != roleDummy) Destroy(c.gameObject); if (onFinished != null) onFinished();
        }

        void Update()
        {
            if (done) return;
            float dt = Time.deltaTime; elapsed += dt; if (Hold) foreach (var a in anims) StepState(a);
            bool allDone = true;
            foreach (var a in anims)
            {
                if (a.clip == null || a.finished) continue;
                float adv = dt * (float)(Num(a.state, "speed") == 0 ? 1 : Num(a.state, "speed")); a.time += adv; a.played += adv; float len = (float)Num(a.clip, "duration");
                if (a.time >= len) { a.time = Bool(a.clip, "loop") ? a.time % Mathf.Max(len, 0.0001f) : len; if (!Bool(a.clip, "loop")) a.finished = true; }
                Evaluate(a, a.time); if (!a.finished) allDone = false;
            }
            if (victimHelper != null) { if (elapsed >= duration) FinishVictimEffect(); return; } // ApplyVictim lo llama RecoveredLegacyPresentation justo antes del render del stage
            ApplyRoleTransfer();
            if (Debug.isDebugBuild && !hidDbg && Environment.GetEnvironmentVariable("BBPC_EE_HIDE_PREFAB") == "1") { hidDbg = true; foreach (var rr in GetComponentsInChildren<Renderer>(true)) rr.enabled = false; } // solo pruebas: ver el rol sin los popups del prefab
            if (!Hold && allDone && elapsed >= Mathf.Max(duration, 0f)) { done = true; RestoreRole(); if (onFinished != null) onFinished(); }
        }

        void Evaluate(Anim a, float time)
        {
            foreach (var t in a.tracks)
            {
                if (t.target == null) continue;
                if (t.stepSprite)
                {
                    int idx = -1; for (int i = 0; i < t.times.Length; i++) if (t.times[i] <= time + 1e-5f) idx = i;
                    if (idx < 0) continue; var sr = t.target.GetComponent<SpriteRenderer>(); if (sr != null) sr.sprite = t.sprites[idx]; continue;
                }
                float v = t.curve.Evaluate(time);
                switch (t.comp)
                {
                    case "Transform": ApplyTransform(t, v); break;
                    case "GameObject": { bool on = v > 0.5f; if (t.target.gameObject.activeSelf != on) { t.target.gameObject.SetActive(on); if (on) foreach (var au in t.target.GetComponentsInChildren<AudioSource>()) if (autoPlay.Contains(au)) PlayAuto(au); } break; }
                    case "SpriteRenderer": ApplySprite(t, v); break;
                    case "RoleEntryAnimExtra": { if (t.prop == "targetSpriteMaskInteraction") { int mk = 0; foreach (var kk in t.curve.keys) if (kk.time <= time + 1e-5f) mk = Mathf.RoundToInt(kk.value); exMask = mk; break; } int ax = t.prop[t.prop.Length - 1] - 'x'; if (t.prop.StartsWith("containerPosition")) exPos[ax] = v; else if (t.prop.StartsWith("containerScale")) exScl[ax] = v; else exEul[ax] = v; break; }
                    case "Material": ApplyMaterial(t, v); break;
                    case "AudioSource": { var au = t.target.GetComponent<AudioSource>(); if (au == null) break; if (t.prop == "m_Enabled") { bool on = v > 0.5f; if (on && !t.renderer) { if (au.clip != null) au.Play(); t.renderer = au; } } else if (t.prop == "m_Volume") au.volume = v; else if (t.prop == "m_Pitch") au.pitch = v; break; }
                    case "SpriteMask": { var sm = t.target.GetComponent<SpriteMask>(); if (sm == null) break; if (t.prop == "m_Enabled") sm.enabled = v > 0.5f; else if (t.prop == "m_AlphaCutoff") sm.alphaCutoff = v; break; }
                }
            }
        }

        void ApplyTransform(Track t, float v)
        {
            var tr = t.target; char last = t.prop[t.prop.Length - 1]; int c = last == 'w' ? 3 : last - 'x';
            if (t.prop.StartsWith("m_LocalPosition")) { var p = tr.localPosition; p[c] = v; tr.localPosition = p; }
            else if (t.prop.StartsWith("m_LocalScale")) { var s = tr.localScale; s[c] = v; tr.localScale = s; }
            else if (t.prop.StartsWith("localEulerAnglesRaw")) { Vector3 e; if (!eulers.TryGetValue(tr, out e)) e = tr.localEulerAngles; e[c] = v; eulers[tr] = e; tr.localRotation = Quaternion.Euler(e); }
            else if (t.prop.StartsWith("m_LocalRotation")) { var q = tr.localRotation; q[c] = v; tr.localRotation = q; }
        }

        void ApplySprite(Track t, float v)
        {
            var sr = t.target.GetComponent<SpriteRenderer>(); if (sr == null) return;
            switch (t.prop)
            {
                case "m_Color.r": { var c = sr.color; c.r = v; sr.color = c; break; }
                case "m_Color.g": { var c = sr.color; c.g = v; sr.color = c; break; }
                case "m_Color.b": { var c = sr.color; c.b = v; sr.color = c; break; }
                case "m_Color.a": { var c = sr.color; c.a = v; sr.color = c; break; }
                case "m_Enabled": sr.enabled = v > 0.5f; break;
                case "m_FlipX": sr.flipX = v > 0.5f; break;
                case "m_FlipY": sr.flipY = v > 0.5f; break;
                case "m_SortingOrder": sr.sortingOrder = Mathf.RoundToInt(v); break;
            }
        }

        // Propiedades de material animadas (MaterialPropertyBlock del renderer: como Animator con binding de Renderer material).
        void ApplyMaterial(Track t, float v)
        {
            if (roleDummy != null && t.target == roleDummy)
            {
                int dt = t.prop.LastIndexOf('.'); string nm = dt > 0 && t.prop.Length - dt == 2 ? t.prop.Substring(0, dt) : t.prop; Color c; if (!roleProps.TryGetValue(nm, out c)) c = nm == "_Color" ? new Color(.5f, .5f, .5f, 1f) : nm == "_BloomingColor" ? new Color(1, 0, 0, 1) : Color.white;
                if (dt > 0 && t.prop.Length - dt == 2) switch (t.prop[dt + 1]) { case 'r': c.r = v; break; case 'g': c.g = v; break; case 'b': c.b = v; break; case 'a': c.a = v; break; }
                roleProps[nm] = c; return;
            }
            var r = t.target.GetComponent<Renderer>(); if (r == null) return;
            int dot = t.prop.LastIndexOf('.'); string name = dot > 0 && t.prop.Length - dot == 2 ? t.prop.Substring(0, dot) : t.prop; string key = r.GetInstanceID() + name;
            MaterialPropertyBlock b; if (!blocks.TryGetValue(r, out b)) { b = new MaterialPropertyBlock(); r.GetPropertyBlock(b); blocks[r] = b; }
            if (dot > 0 && t.prop.Length - dot == 2)
            {
                Color c; if (!matColors.TryGetValue(key, out c)) { var sm = r.sharedMaterial; c = sm != null && sm.HasProperty(name) ? sm.GetColor(name) : Color.white; }
                switch (t.prop[dot + 1]) { case 'r': c.r = v; break; case 'g': c.g = v; break; case 'b': c.b = v; break; case 'a': c.a = v; break; }
                matColors[key] = c; b.SetColor(name, c);
            }
            else b.SetFloat(name, v);
            r.SetPropertyBlock(b);
        }

        public void Stop() { done = true; RestoreRole(); foreach (var s in sources) if (s != null) s.Stop(); }
        void OnDestroy() { RestoreRole(); foreach (var s in sources) if (s != null) s.Stop(); }
    }

    // Vista previa en el dialogo: el original instancia el efecto dentro de RoleDecorContainer (Preview/RoleDecorContainer, pos (-175,54), escala 120 unidades de canvas por unidad de mundo,
    // lightdialog31 typetree). Aqui un mundo aparte (camara ortografica -> RenderTexture -> RawImage) con esa misma escala y ancla.
    public sealed class RecoveredEntryEffectPreview : MonoBehaviour
    {
        const float Unit = 120f, W = 1656f, H = 1792f; static int seq;
        public RecoveredServerRole UserRole; GameObject roleGo; RawImage image; GameObject world; Camera cam; RenderTexture rt; RecoveredEntryEffectPlayer player; int gen; string showing;

        public static RecoveredEntryEffectPreview Create(Transform host, Vector2 anchored)
        {
            var go = new GameObject("BBPCEntryEffectPreview", typeof(RectTransform), typeof(RawImage)); go.transform.SetParent(host, false);
            var rtf = (RectTransform)go.transform; rtf.anchorMin = rtf.anchorMax = new Vector2(.5f, .5f); rtf.anchoredPosition = anchored; rtf.sizeDelta = new Vector2(W, H);
            var c = go.AddComponent<RecoveredEntryEffectPreview>(); c.image = go.GetComponent<RawImage>(); c.image.raycastTarget = false; c.image.enabled = false;
            return c;
        }

        public void ShowShipped(string name, bool left)
        {
            gen++; Clear(); if (name == null) return; StartCoroutine(RunShipped(name, left, gen));
        }

        IEnumerator RunShipped(string name, bool left, int my)
        {
            yield return PrepareUserRole(my); if (my != gen) yield break;
            var pack = RecoveredEntryEffectPlayer.Shipped(name); if (pack == null) yield break; Begin(pack, left, name);
        }

        // Skin de pago equipada: mismo PrepareRole (descarga + conversion) que la pantalla de skins/partida, antes de instanciar el rol (RoleDecorBasePart.Load).
        IEnumerator PrepareUserRole(int my)
        {
            var an = UserRole != null ? UserRole.animation : null;
            if (an == null || string.IsNullOrEmpty(an.url) || string.IsNullOrEmpty(an.md5) || RecoveredDynamicRoles.HasRolePrefab(an.md5, "bf_play")) yield break;
            string err = null;
            yield return RecoveredDynamicRoles.PrepareRole(UserRole.rid, an.url, an.md5, null, e => err = e, () => my != gen, "BF");
            if (err != null) Debug.LogWarning("[BBPC.EntryEffect] PrepareRole " + UserRole.rid + ": " + err);
        }

        // Sin efecto seleccionado (quitar / sin descriptor): solo el rol del usuario, como el display del dialogo tras LoadRoleWithDecor.
        public void ShowRoleOnly()
        {
            gen++; Clear(); StartCoroutine(RunRoleOnly(gen));
        }

        IEnumerator RunRoleOnly(int my)
        {
            yield return PrepareUserRole(my); if (my != gen) yield break;
            Begin(null, false, "role");
        }

        public void Show(RemoteSongFile anim, bool left)
        {
            string key = anim != null ? anim.md5 : null; gen++; Clear();
            if (key == null) return;
            StartCoroutine(Run(anim, left, gen));
        }

        IEnumerator Run(RemoteSongFile anim, bool left, int my)
        {
            RecoveredEntryEffectPlayer.Pack pack = null; string err = null; bool end = false;
            yield return RecoveredEntryEffectPlayer.Prepare(anim, p => { pack = p; end = true; }, e => { err = e; end = true; }, () => my != gen);
            if (my != gen) yield break;
            yield return PrepareUserRole(my);
            if (my != gen) yield break;
            if (pack == null) { Debug.LogWarning("[BBPC.EntryEffect] preview " + anim.md5 + " no disponible: " + err); yield break; }
            Begin(pack, left, anim.md5);
        }

        void Begin(RecoveredEntryEffectPlayer.Pack pack, bool left, string label)
        {
            world = new GameObject("BBPC entry effect world"); world.transform.position = new Vector3(60000 + 100 * (seq++ % 50), 60000, 0);
            var camGo = new GameObject("camera", typeof(Camera)); camGo.transform.SetParent(world.transform, false); camGo.transform.localPosition = new Vector3(0, 0, -10);
            cam = camGo.GetComponent<Camera>(); cam.orthographic = true; cam.orthographicSize = H / 2f / Unit; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0, 0, 0, 0); cam.cullingMask = 1 << RecoveredEntryEffectPlayer.EffectLayer;
            rt = new RenderTexture((int)W, (int)H, 24 /* con stencil: sin el, SpriteMask no recorta */, RenderTextureFormat.ARGB32) { name = "BBPC entry effect" }; rt.Create(); cam.targetTexture = rt; image.texture = rt; image.enabled = true;
            roleGo = SpawnRole();
            if (pack == null) { Debug.Log("[BBPC.EntryEffect] preview solo rol (" + label + ") rol=" + (roleGo != null)); return; } // sin efecto (quitar): RoleDecorContainer.LoadRoleWithDecor ya cargo el rol en Start
            player = RecoveredEntryEffectPlayer.Play(pack, world.transform, left, () => Debug.Log("[BBPC.EntryEffect] efecto terminado " + label));
            if (roleGo != null) player.AttachRole(roleGo);
            StartCoroutine(Diag(label));
            Debug.Log("[BBPC.EntryEffect] reproduciendo " + label + " dur=" + pack.DurationSec + "s");
        }

        // RoleDecorContainer.LoadRoleWithDecor: el rol equipado del usuario (bf) en el origen del contenedor. Skin de pago: bundle ya preparado por PrepareRole; si no, el BF por defecto.
        string roleMd5;
        GameObject SpawnRole()
        {
            GameObject go = null;
            try
            {
                var an = UserRole != null ? UserRole.animation : null;
                bool dyn = false; if (an != null && !string.IsNullOrEmpty(an.md5)) { go = RecoveredDynamicRoles.InstantiateRole(an.md5, "bf_play", world.transform); dyn = go != null; } // roles dinamicos: dict roles (HasRolePrefab), no bundles de stage
                if (go == null) { var pf = Resources.Load<GameObject>(RecoveredRoleAssets.PrefabResource(RecoveredSkinPreview.DefaultBfBundle, "BF_Default")); if (pf != null) go = Instantiate(pf, world.transform, false); }
                if (go == null) return null;
                foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = RecoveredEntryEffectPlayer.EffectLayer;
                if (dyn && go.GetComponent<RecoveredRolePlayer>() == null) RecoveredIdleReplay.Attach(go, RecoveredRolePlayer.Attach(go));
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.EntryEffect] rol del preview: " + e.Message); }
            return go;
        }

        IEnumerator Diag(string label)
        {
            yield return new WaitForSeconds(0.8f);
            if (rt == null || image == null) yield break;
            var prev = RenderTexture.active; RenderTexture.active = rt; var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false); tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply(); RenderTexture.active = prev;
            int n = 0; var px = tex.GetPixels32(); for (int i = 0; i < px.Length; i += 7) if (px[i].a > 8) n++; Destroy(tex);
            var cv = image.canvas; var rr = (RectTransform)image.transform; var corners = new Vector3[4]; rr.GetWorldCorners(corners);
            Debug.Log("[BBPC.EntryEffect] diag " + label + " pixelsVisibles(1/7)=" + n + " imgEnabled=" + image.enabled + " activeInH=" + image.gameObject.activeInHierarchy + " canvas=" + (cv != null ? cv.name + " order=" + cv.sortingOrder + " mode=" + cv.renderMode : "null") + " parent=" + rr.parent.name + " sib=" + rr.GetSiblingIndex() + "/" + rr.parent.childCount + " corner0=" + corners[0] + " corner2=" + corners[2] + " player=" + (player != null));
        }

        void Clear()
        {
            if (player != null) player.Stop();
            if (world != null) { world.SetActive(false); Destroy(world); world = null; }
            if (rt != null) { rt.Release(); Destroy(rt); rt = null; }
            player = null; if (image != null) image.enabled = false;
        }

        void OnDestroy() { gen++; Clear(); }
    }

    // EE en partida VS (VSPlayRoomPresenter/OnlineVSPlayRoomPresenter -> EntryEffectPresenter.Init + ShowBothPlayerEntryEffect): efectos de ambos jugadores en el contenedor de su rol.
    // Hook: RecoveredPlayRoom.StartPreparedPlaybackVs. Rival: RecoveredRoomBattle.Rival() por reflexion (su dueño es otro obrero). Sin zoom de camara (DOOrthoSize) ni espera previa a la cuenta atras todavia.
    public static class RecoveredEntryEffectVs
    {
        public static bool Managed;
        // EntryEffectCacheItem de un jugador (EntryEffectManager): hasta 2 efectos; solo los que tienen runtime (Rango queda pendiente, como en Run).
        public static IEnumerator Resolve(RecoveredServerEntryEffect[] effects, string who, List<RecoveredEntryEffectPlayer.Pack> into, int rank = 0)
        {
            if (effects == null) yield break;
            for (int i = 0; i < effects.Length && i < 2; i++)
            {
                var e = effects[i]; if (e == null || string.IsNullOrEmpty(e.efid)) continue;
                RecoveredEntryEffectPlayer.Pack pack = null;
                if (e.efid == RecoveredEntryEffectDialog.VipEfid) pack = RecoveredEntryEffectPlayer.Shipped("vip");
                else if (e.efid == RecoveredEntryEffectDialog.RankEfid) { string rn = rank == 100 ? "bronze" : rank == 200 ? "silver" : rank == 300 ? "gold" : rank == 400 ? "platinum" : rank == 500 ? "diamond" : rank == 550 ? "crown" : rank == 600 ? "master" : rank == 700 ? "legend" : rank == 800 ? "beatgod" : null; pack = rn != null ? RecoveredEntryEffectPlayer.Shipped(rn) : null; Debug.Log("[BBPC.EntryEffect] VS " + who + ": efecto de rango " + rank + " -> " + rn); } // EntryEffectManager rank/<n> (mismo mapa que EntryEffectShopDialog.RankShipped)
                else if (e.animation != null) yield return RecoveredEntryEffectPlayer.Prepare(e.animation, p => pack = p, err => Debug.LogWarning("[BBPC.EntryEffect] VS " + who + " " + e.efid + ": " + err));
                if (pack != null) into.Add(pack);
            }
        }
        // VSRoleAsset.GetCalculatedEffectMetaData: (suma de animDurationMs, algun isGodEntry); VSRoleAssets.CalculateOffsetTs: flags iguales -> Max, distintos -> suma; +200 si > 1000.
        public static bool Meta(List<RecoveredEntryEffectPlayer.Pack> l, out long ms)
        {
            ms = 0; bool god = false;
            foreach (var p in l) { var c = p.root["config"] as Dictionary<string, object>; ms += (long)RecoveredEntryEffectPlayer.Num(c, "animDurationMs"); if (RecoveredEntryEffectPlayer.Num(c, "isGodEntry") > 0) god = true; }
            return god;
        }
        public static long OffsetMs(List<RecoveredEntryEffectPlayer.Pack> self, List<RecoveredEntryEffectPlayer.Pack> rival)
        {
            long a, b; bool fa = Meta(self, out a), fb = Meta(rival, out b);
            long v = fa == fb ? System.Math.Max(a, b) : a + b; return v > 1000 ? v + 200 : v;
        }
        // EntryEffectPresenter.ShowBothPlayerEntryEffect: Delay 1000 ms, DOOrthoSize(effectSize, 0,3 s), efectos (flags iguales: en paralelo; distintos: uno tras otro), DOOrthoSize(normalSize, 0,3 s).
        // Init (_Init_d__14 0x2D52168): normalSize = camera.orthographicSize; effectSize = (max con signo de cameraScale de ambos jugadores (+0x70/+0x80), 1 si ~0) * normalSize. DOTween por defecto: OutQuad.
        public static float MaxCameraScale(List<RecoveredEntryEffectPlayer.Pack> a, List<RecoveredEntryEffectPlayer.Pack> b)
        {
            float m = float.MinValue; foreach (var l in new[] { a, b }) foreach (var p in l) { float s = (float)RecoveredEntryEffectPlayer.Num(p.root["config"] as Dictionary<string, object>, "cameraScale"); if (s > m) m = s; } if (m == float.MinValue) m = 0f;
            return Mathf.Abs(m) <= 1e-5f ? 1f : m;
        }
        static IEnumerator DoOrtho(Camera cam, float to, float sec)
        {
            if (cam == null) yield break; float from = cam.orthographicSize;
            for (float t = 0f; t < sec; t += Time.unscaledDeltaTime) { float k = t / sec; cam.orthographicSize = Mathf.LerpUnclamped(from, to, 1f - (1f - k) * (1f - k)); yield return null; }
            cam.orthographicSize = to;
        }
        public static IEnumerator ShowBoth(GameObject selfRole, List<RecoveredEntryEffectPlayer.Pack> self, GameObject rivalRole, List<RecoveredEntryEffectPlayer.Pack> rival, Action<bool> state = null, Camera cam = null)
        {
            long a, b; bool fa = Meta(self, out a), fb = Meta(rival, out b);
            float normal = cam != null ? cam.orthographicSize : 0f, effect = normal * MaxCameraScale(self, rival);
            Debug.Log("[BBPC.EntryEffect] VS zoom normalSize=" + normal + " effectSize=" + effect);
            if (state != null) state(true);
            yield return new WaitForSecondsRealtime(1f);
            yield return DoOrtho(cam, effect, 0.3f);
            bool d1 = false, d2 = false;
            var c1 = PlayAll(selfRole, self, "self", () => d1 = true); var c2 = PlayAll(rivalRole, rival, "rival", () => d2 = true);
            if (fa == fb) { RecoveredFrontend fe = UnityEngine.Object.FindObjectOfType<RecoveredFrontend>(); fe.StartCoroutine(c1); fe.StartCoroutine(c2); while (!d1 || !d2) yield return null; }
            else { yield return c1; yield return c2; }
            yield return DoOrtho(cam, normal, 0.3f);
            if (state != null) state(false);
        }
        // VS: hijo de EntryEffectCommon del lado, en su origen. RoleDecorEntryEffectPart.UpdateEntryEffectFromCacheItem 0x263806C: lado izquierdo (Boss) -> prefabLeft y, si no hay, el normal con localScale.x = -|x|.
        static void Place(RecoveredEntryEffectPlayer.Pack pack, RecoveredFrontend fe, GameObject role, Action done)
        {
            var roles = fe != null && fe.PlayRoom != null ? fe.PlayRoom.Roles : null; var slot = roles == null ? null : role == roles.BossRoot ? roles.Slot(true) : role == roles.BfRoot ? roles.Slot(false) : null;
            var parent = slot != null ? slot.effects : role.transform.parent != null ? role.transform.parent : role.transform; bool left = slot != null && slot.boss;
            var t = RecoveredEntryEffectPlayer.Play(pack, parent, left, done, role.layer).transform;
            if (slot == null) t.position = role.transform.position; else if (left && !(pack.root.ContainsKey("prefabLeft") && pack.root["prefabLeft"] is Dictionary<string, object>)) t.localScale = new Vector3(-1f, 1f, 1f);
        }
        static IEnumerator PlayAll(GameObject role, List<RecoveredEntryEffectPlayer.Pack> packs, string who, Action done)
        {
            var fe = UnityEngine.Object.FindObjectOfType<RecoveredFrontend>();
            if (role != null)
                foreach (var pack in packs)
                {
                    bool fin = false; Place(pack, fe, role, () => fin = true);
                    Debug.Log("[BBPC.EntryEffect] VS " + who + " reproduce"); while (!fin) yield return null;
                }
            done();
        }
        public static void OnVsStart(RecoveredPlayRoom room, RecoveredFrontend fe)
        {
            if (Managed) return; // RecoveredRoomBattle lleva la secuencia completa (ShowBothPlayerEntryEffect + desplazamiento de start_ts)
            try
            {
                var self = fe != null && fe.Account.ServerProfile != null && fe.Account.ServerProfile.user != null ? fe.Account.ServerProfile.user.entry_effects : null;
                if (Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_EE_VS") == "vip") self = new[] { new RecoveredServerEntryEffect { efid = RecoveredEntryEffectDialog.VipEfid } }; // solo pruebas
                RecoveredServerEntryEffect[] rival = null;
                var rb = UnityEngine.Object.FindObjectOfType<RecoveredRoomBattle>();
                if (rb != null)
                {
                    var m = typeof(RecoveredRoomBattle).GetMethod("Rival", BindingFlags.NonPublic | BindingFlags.Instance);
                    var rp = m != null ? m.Invoke(rb, null) as RecoveredBattlePlayer : null;
                    if (rp != null && rp.user != null) rival = rp.user.entry_effects;
                }
                if (room == null || room.Roles == null) return;
                fe.StartCoroutine(Run(fe, room.Roles.BfRoot, self, "self"));
                fe.StartCoroutine(Run(fe, room.Roles.BossRoot, rival, "rival"));
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.EntryEffect] VS: " + e.Message); }
        }

        static IEnumerator Run(RecoveredFrontend fe, GameObject role, RecoveredServerEntryEffect[] effects, string who)
        {
            if (role == null || effects == null) yield break;
            foreach (var e in effects)
            {
                if (e == null || string.IsNullOrEmpty(e.efid)) continue;
                RecoveredEntryEffectPlayer.Pack pack = null;
                if (e.efid == RecoveredEntryEffectDialog.VipEfid) pack = RecoveredEntryEffectPlayer.Shipped("vip");
                else if (e.efid == RecoveredEntryEffectDialog.RankEfid) { Debug.Log("[BBPC.EntryEffect] VS " + who + ": efecto de rango (nivel segun rank del jugador, pendiente de resolver rank del rival)"); continue; }
                else if (e.animation != null) { yield return RecoveredEntryEffectPlayer.Prepare(e.animation, p => pack = p, err => Debug.LogWarning("[BBPC.EntryEffect] VS " + who + " " + e.efid + ": " + err)); }
                if (pack == null) continue;
                bool done = false; Place(pack, fe, role, () => done = true);
                Debug.Log("[BBPC.EntryEffect] VS " + who + " reproduce " + e.efid);
                while (!done) yield return null;
            }
        }
    }
}
