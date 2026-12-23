using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // Original: SeasonHotfixManager downloads season_hotfix_bundle[season].main (SeasonHotfixSo) and SeasonPanelSelector instantiates
    // seasonPanelOverride into overrideContainer instead of the default container (S25). Windows: the Android bundle is converted once by
    // UiConverter/UiPackWorker.exe into a ui-v1 pack (see RecoveredUiPacks) and the override is built with RecoveredUiBuilder.
    // Never blocks: UnityWebRequest (async) -> Task.Run(write + worker process, bounded) -> one-frame Build. Any failure leaves the S25 container.
    public sealed class RecoveredSeasonHotfixLoader : MonoBehaviour
    {
        [Serializable] private sealed class Receipt { public string seasonPanelOverride; }
        private const int DownloadTimeoutSeconds = 30, ConvertTimeoutSeconds = 60;
        private RecoveredFrontend frontend;
        private bool started, pageOpen; private float nextPoll;
        private IDisposable wheel; private CancellationTokenSource cancel;
        public bool Pending { get; private set; }
        public bool Applied { get; private set; }

        public void Initialize(RecoveredFrontend host) { frontend = host; }

        public void SetPageOpen(bool value) { pageOpen = value; RefreshWheel(); }

        private void Update()
        {
            if (!started && Time.unscaledTime >= nextPoll)
            {
                nextPoll = Time.unscaledTime + 1f;
                var s = frontend.Services;
                if (s != null && s.Season != null && s.DynamicConfiguration != null) { started = true; StartCoroutine(Run(s.Season.season_id)); }
            }
        }

        private void RefreshWheel()
        {
            bool want = Pending && pageOpen;
            if (want && wheel == null)
            {
                try { wheel = RecoveredClaimLoading.Begin(frontend.Navigation.Pages[MainPage.Versus].Root.transform, frontend.PortraitCamera); }
                catch (Exception e) { Debug.LogWarning("[BBPC.Hotfix] rueda: " + e.Message); }
            }
            else if (!want && wheel != null) { wheel.Dispose(); wheel = null; }
        }

        private void OnDestroy() { if (cancel != null) cancel.Cancel(); if (wheel != null) wheel.Dispose(); }

        private IEnumerator Run(int seasonId)
        {
            var hot = frontend.Services.SeasonHotfix;
            if (hot == null || hot.Main == null || !hot.Main.Valid) { Debug.Log("[BBPC.Hotfix] sin season_hotfix_bundle para season " + seasonId + ": se conserva el contenedor por defecto"); yield break; }
            var remote = new RemoteSongFile { url = hot.Main.url, md5 = hot.Main.md5 };
            if (!RecoveredReadContracts.ValidRemoteFile(remote)) { Debug.LogWarning("[BBPC.Hotfix] descriptor remoto invalido: " + hot.Main.url); yield break; }
            string md5 = remote.md5.ToLowerInvariant(); long t0 = RecoveredBoot.Begin();
            Pending = true; RefreshWheel(); cancel = new CancellationTokenSource();
            string failure = null;
            try
            {
                // A pack converted before anim.json existed (older worker) is stale: reconvert it from the bundle.
                string packed = RecoveredUiPacks.FindDirectory(md5);
                bool stale = packed != null && packed.StartsWith(Application.persistentDataPath, StringComparison.OrdinalIgnoreCase) && (!File.Exists(Path.Combine(packed, "anim.json")) || RecoveredUiPacks.Stale(packed));
                if (packed == null || stale) // el viejo no se borra: Convert lo sustituye solo si sale bien
                {
                    byte[] bytes = null; float t = Time.realtimeSinceStartup;
                    using (var request = UnityWebRequest.Get(remote.url))
                    {
                        request.timeout = DownloadTimeoutSeconds; request.redirectLimit = 3;
                        var op = request.SendWebRequest();
                        while (!op.isDone) yield return null;
                        if (request.result != UnityWebRequest.Result.Success || request.responseCode != 200) failure = "descarga HTTP " + request.responseCode + " " + request.error;
                        else bytes = request.downloadHandler.data;
                    }
                    Debug.Log("[BBPC.Hotfix] descarga " + hot.Main.name + " " + (bytes == null ? 0 : bytes.Length) + " B en " + (Time.realtimeSinceStartup - t).ToString("0.0") + " s");
                    if (failure == null)
                    {
                        string root = Path.Combine(Application.persistentDataPath, "BBPC.Content606", "ui-v1"), converter = Path.Combine(Application.streamingAssetsPath, "Recovered606", "UiConverter");
                        var token = cancel.Token; float c0 = Time.realtimeSinceStartup;
                        var task = Task.Run(() => Convert(root, converter, md5, bytes, token));
                        while (!task.IsCompleted) yield return null;
                        failure = task.IsFaulted ? task.Exception.GetBaseException().Message : task.Result;
                        Debug.Log("[BBPC.Hotfix] conversion " + (Time.realtimeSinceStartup - c0).ToString("0.0") + " s " + (failure ?? "OK"));
                        if (failure == null) RecoveredUiPacks.Forget(md5);
                    }
                    if (failure != null && stale) { Debug.LogWarning("[BBPC.Hotfix] " + failure + ": se conserva el pack anterior"); failure = null; }
                }
                if (failure == null) { var pre = RecoveredUiPacks.Load(remote); if (pre != null) yield return RecoveredUiPacks.Prewarm(pre); }
                if (failure == null) failure = Apply(remote);
            }
            finally { Pending = false; RefreshWheel(); }
            if (failure != null) Debug.LogWarning("[BBPC.Hotfix] " + hot.Main.name + " no aplicado, se conserva S25: " + failure);
            RecoveredBoot.End("SeasonHotfix.Run", t0);
        }

        // Runs off the main thread: md5 check, write the bundle, run UiPackWorker.exe (bounded), publish the pack atomically.
        private static string Convert(string root, string converter, string md5, byte[] bytes, CancellationToken token)
        {
            if (RecoveredContentBytes.Hash(bytes, true) != md5) return "MD5 del bundle no coincide";
            string exe = Path.Combine(converter, "UiPackWorker.exe");
            if (!File.Exists(exe)) return "falta UiPackWorker.exe";
            string stage = Path.Combine(root, md5 + ".tmp"), final = Path.Combine(root, md5), bundle = Path.Combine(root, md5 + ".bundle");
            Directory.CreateDirectory(root);
            if (Directory.Exists(stage)) Directory.Delete(stage, true);
            File.WriteAllBytes(bundle, bytes);
            try
            {
                var start = new ProcessStartInfo(exe, "\"" + bundle + "\" \"" + stage + "\" " + md5) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = converter, RedirectStandardOutput = true, RedirectStandardError = true };
                using (var process = Process.Start(start))
                {
                    var err = process.StandardError.ReadToEndAsync(); process.StandardOutput.ReadToEndAsync();
                    var clock = Stopwatch.StartNew();
                    while (!process.WaitForExit(100))
                    {
                        if (token.IsCancellationRequested || clock.Elapsed.TotalSeconds > ConvertTimeoutSeconds) { try { process.Kill(); } catch (Exception) { } return token.IsCancellationRequested ? "cancelado" : "timeout del conversor"; }
                    }
                    if (process.ExitCode != 0 || !File.Exists(Path.Combine(stage, "pack.json"))) { string e = err.Result; return "conversor fallo (" + process.ExitCode + ") " + (e.Length > 300 ? e.Substring(0, 300) : e); }
                }
                RecoveredUiPacks.Publish(stage, final);
                return null;
            }
            finally { try { File.Delete(bundle); } catch (Exception) { } }
        }

        // anim.json: Animator clips of the override buttons (RecoveredUiClipPlayer) and the vsPanelBgOverride SpriteRenderer prefab as Versus page background.
        private void AttachAnimations(RecoveredUiData data, string dir, RecoveredUiTree tree, RecoveredUiTree page)
        {
            var anim = RecoveredUiAnim.Load(dir); if (anim == null) { Debug.LogWarning("[BBPC.Hotfix] sin anim.json: sin animaciones"); return; }
            int players = 0;
            foreach (var a in anim.animators)
            {
                GameObject go; if (!tree.Objects.TryGetValue(a.owner, out go)) continue;
                RecoveredUiClipPlayer.Attach(go, anim, a, data); players++;
            }
            var bg = page.Find("BackGround");
            if (bg != null) RecoveredVsBackground.Attach(bg, anim, data, frontend.PortraitCamera);
            Debug.Log("[BBPC.Hotfix] animaciones: " + players + " botones, fondo " + (bg != null && anim.bgs != null && anim.bgs.Length > 0 ? anim.bgs[0].name : "ninguno"));
        }

        // Main thread: build the authored override under SeasonPanel (overrideContainer) and hide the default container.
        private string Apply(RemoteSongFile remote)
        {
            long t0 = RecoveredBoot.Begin();
            var data = RecoveredUiPacks.Load(remote); if (data == null) return RecoveredUiPacks.LastError;
            string dir = RecoveredUiPacks.FindDirectory(remote.md5);
            var receipt = JsonUtility.FromJson<Receipt>(File.ReadAllText(Path.Combine(dir, "result.json")));
            var scene = receipt == null ? null : Array.Find(data.scenes, s => s.name == receipt.seasonPanelOverride);
            if (scene == null) return "pack sin seasonPanelOverride";
            var page = frontend.Navigation.Pages[MainPage.Versus];
            var container = page.Find("S25"); if (container == null) return "falta el contenedor S25";
            var host = container.transform.parent; if (host == null) return "S25 sin SeasonPanel";
            var tree = RecoveredUiBuilder.Build(data, scene, host, frontend.PortraitCamera);
            RecoveredUiBuilder.UseAuthoredLayoutRoot(tree, scene.name, host);
            container.SetActive(false);
            if (frontend.SeasonPanel != null) frontend.SeasonPanel.UseOverride(tree);
            AttachAnimations(data, dir, tree, page);
            // RoleCollectionButton._OnClick -> CreateRoleCollectionDialogForSeason (RecoveredRoleCollectDialog); el boton vive en el override de la season.
            var rcb = tree.Find("RoleCollectionButton");
            if (rcb != null) { var rcd = gameObject.GetComponent<RecoveredRoleCollectDialog>() ?? gameObject.AddComponent<RecoveredRoleCollectDialog>(); rcd.Initialize(frontend); RecoveredRenameDialog.Wire(rcb, rcd.Open); rcd.BindButtonLabel(rcb); }
            Applied = true;
            RecoveredBoot.End("SeasonHotfix.Apply", t0);
            Debug.Log("[BBPC.Hotfix] override " + scene.name + " aplicado (" + tree.Objects.Count + " objetos)");
            return null;
        }
    }
}
