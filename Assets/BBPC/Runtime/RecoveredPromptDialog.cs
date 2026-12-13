using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // PromptManager (Game.Manager, Ghidra 0x2C23E4C..0x2C24820) + PromptDialog (GameBase.Dialog, prefab Assets/NMNH/GameBase/Prompt/PromptDialog.prefab, bundle lessuseddialog = pack 0cda37e7...).
    // Cuando: MainViewController.Start (home) -> PromptManager.VerifyAppAvailable: GET /common/prompt (timeout 5 s).
    // Respuesta (callback <VerifyAppAvailable>b__5_0), PlayerPrefs "PromptManager.LAID" (ultimo id) y "PromptManager.LSAM" (ultimo modelo JSON):
    //   error / texto null / data null  -> DealLatestAlertModel: si LSAM guardado tiene type==1 (NeedRepeat) se muestra; si no, nada.
    //   id vacio                          -> LSAM = "" y no se muestra.
    //   id == LAID y !is_repeat           -> LSAM = "" y no se muestra (ya visto).
    //   si no                             -> SaveAlertModel (LAID=id, LSAM=json) y se muestra PromptDialog.SetData/Show.
    // SetData: Title/Content; oculta los botones del prefab y activa uno por ButtonItem: texto = name, sprite = greenSprite (type 1 OpenURL) / redSprite (type 0 Normal y 2 CloseApp)
    //   -> en el prefab ambos campos son null (typetree), asi que el Image queda sin sprite (rect blanco), igual que el original.
    //   type 0: ClickAction (ninguna) + Dismiss; type 1: local_open_url -> OpenUrlManager (no portado, log) o open_url -> Application.OpenURL (+ Dismiss si hubo local); type 2: Application.Quit.
    // No portado: fundido DOFade 0.2 s de Show/Dismiss (el prefab no trae CanvasGroup exportable) y OpenUrlManager.
    public static class RecoveredPromptDialog
    {
        public const string PackMd5 = "0cda37e76f47a0dbc15dddada2c4efc9";
        private const string KeyLast = "PromptManager.LSAM", KeyId = "PromptManager.LAID";
        private static bool requested;

        [Serializable] public sealed class Button { public int type; public string name, open_url, local_open_url; }
        [Serializable] public sealed class Alert { public string id, title, content; public Button[] buttons; public bool is_repeat, force; public int type; }
        [Serializable] private sealed class Env { public int status; public Alert data; }

        // Una vez por sesion de home (MainViewController.Start).
        public static void CheckOnce(RecoveredFrontend f)
        {
            if (requested || f == null) return; requested = true;
            f.StartCoroutine(Check(f));
        }

        private static IEnumerator Check(RecoveredFrontend f)
        {
            string body = null; bool done = false;
            float t0 = Time.realtimeSinceStartup;
            while ((f.Services == null || !f.Services.TimeSynced) && Time.realtimeSinceStartup - t0 < 90f) yield return new WaitForSecondsRealtime(1f);
            if (f.Services == null || !f.Services.TimeSynced) { Debug.Log("[BBPC.Prompt] sin servicios: sin GET /common/prompt"); yield break; }
            Debug.Log("[BBPC.Prompt] GET /common/prompt");
            yield return f.Services.GetCommonPrompt(b => { body = b; done = true; });
            if (!done) yield break;
            Debug.Log("[BBPC.Prompt] respuesta: " + (body == null ? "null" : body.Length > 300 ? body.Substring(0, 300) : body));
            Alert a2 = Parse(body);
            // Dev (BBPC_PROMPT_SAMPLE=<json grabado>): si la real no trae aviso se usa la grabada, sin tocar LAID/LSAM (PlayerPrefs del usuario).
            string sample = Debug.isDebugBuild ? Environment.GetEnvironmentVariable("BBPC_PROMPT_SAMPLE") : null;
            if ((a2 == null || string.IsNullOrEmpty(a2.id)) && !string.IsNullOrEmpty(sample) && File.Exists(sample))
            {
                try { var t = File.ReadAllText(sample); int i = t.IndexOf("\"response\"", StringComparison.Ordinal); if (i >= 0) { int a = t.IndexOf('{', i); int d = 0, e = a; for (; e < t.Length; e++) { if (t[e] == '{') d++; else if (t[e] == '}' && --d == 0) break; } t = t.Substring(a, e - a + 1); } a2 = Parse(t); } catch (Exception ex) { Debug.LogWarning("[BBPC.Prompt] muestra: " + ex.Message); }
                if (a2 != null) { Debug.Log("[BBPC.Prompt] respuesta real sin aviso: se usa la grabada (Dev, sin guardar LAID/LSAM)"); Show(f, a2); yield break; }
            }
            Alert show = Decide(a2);
            if (show == null) { Debug.Log("[BBPC.Prompt] sin aviso que mostrar"); yield break; }
            Show(f, show);
        }

        private static Alert Parse(string body)
        {
            if (string.IsNullOrEmpty(body)) return null;
            try { var e = JsonUtility.FromJson<Env>(body); return e != null ? e.data : null; } catch (Exception ex) { Debug.LogWarning("[BBPC.Prompt] respuesta ilegible: " + ex.Message); return null; }
        }

        // <VerifyAppAvailable>b__5_0: devuelve el aviso a mostrar o null.
        private static Alert Decide(Alert data)
        {
            if (data == null) return Latest();
            if (string.IsNullOrEmpty(data.id)) { RecoveredPreferences.SetString(KeyLast, ""); return null; }
            if (data.id == RecoveredPreferences.GetString(KeyId, "") && !data.is_repeat) { RecoveredPreferences.SetString(KeyLast, ""); return null; }
            RecoveredPreferences.SetString(KeyId, data.id); RecoveredPreferences.SetString(KeyLast, JsonUtility.ToJson(data)); RecoveredPreferences.Save();
            return data;
        }

        // LatestAlertModel + DealLatestAlertModel: LSAM guardado con id y type == NeedRepeat(1).
        private static Alert Latest()
        {
            var s = RecoveredPreferences.GetString(KeyLast, ""); if (string.IsNullOrEmpty(s)) return null;
            try { var a = JsonUtility.FromJson<Alert>(s); return a != null && !string.IsNullOrEmpty(a.id) && a.type == 1 ? a : null; } catch { return null; }
        }

        private static void Show(RecoveredFrontend f, Alert a)
        {
            var tree = RecoveredRenameDialog.Build(f, PackMd5, "PromptDialog", 1000); if (tree == null) return;
            RecoveredRenameDialog.SetText(tree.Find("Title") != null ? tree.Find("Title").transform : null, a.title);
            RecoveredRenameDialog.SetText(tree.Find("Content") != null ? tree.Find("Content").transform : null, a.content);
            // Los Text del prefab referencian la fuente builtin "unity default resources:10102" (typetree m_FontData.m_Font fileID 3); el worker la deja vacia -> LegacyRuntime, como RecoveredUiBuilder.Asset.
            foreach (var tx0 in tree.Root.GetComponentsInChildren<Text>(true)) if (tx0.font == null) tx0.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var slots = new[] { tree.Find("BaseButton"), tree.Find("BaseButton (1)") };
            foreach (var s in slots) if (s != null) s.SetActive(false);
            int n = a.buttons != null ? Math.Min(a.buttons.Length, slots.Length) : 0;
            for (int i = 0; i < n; i++)
            {
                var b = a.buttons[i]; var go = slots[i]; if (go == null) continue; go.SetActive(true);
                var tx = go.GetComponentInChildren<Text>(true); if (tx != null) tx.text = b.name ?? "";
                var img = go.GetComponent<Image>(); if (img != null) img.sprite = null; // greenSprite/redSprite == null en el prefab
                var bb = b;
                RecoveredRenameDialog.Wire(go, () =>
                {
                    RecoveredSoundManager.PlayOneShot("SE_Tap");
                    if (bb.type == 2) { Debug.Log("[BBPC.Prompt] CloseApp"); Application.Quit(); return; }
                    if (bb.type == 1)
                    {
                        if (!string.IsNullOrEmpty(bb.local_open_url)) { Debug.Log("[BBPC.Prompt] local_open_url (OpenUrlManager no portado): " + bb.local_open_url); RecoveredRenameDialog.Close(tree); }
                        else if (!string.IsNullOrEmpty(bb.open_url)) { Debug.Log("[BBPC.Prompt] OpenURL " + bb.open_url); Application.OpenURL(bb.open_url); }
                        return;
                    }
                    RecoveredRenameDialog.Close(tree);
                });
            }
            Debug.Log("[BBPC.Prompt] PromptDialog abierto id=" + a.id + " botones=" + n);
        }
    }
}
