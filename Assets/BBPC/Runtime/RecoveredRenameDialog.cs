using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace BBPC.UnityRuntime
{
    // Cambio de nombre / marco de nombre de la pagina Character (CustomBfPanel.<Start>b__50_0, Ghidra):
    //   UserNameManager.canBox (= GET /user/box/list devolvio items) ? ChooseChangeDialog (Nombre | Marco) : ChangeNameDialog.
    // ChangeNameDialog (pack 0cda37e7..., lessuseddialog): InputField 1..20 caracteres, precio change_name_price (perfil), POST /beatmusic/user/profile/v2 {screen_name,diamond,client_id,type:0}.
    // El POST solo sale al pulsar Confirmar (Yes) con confirmacion implicita del dialogo original ("Cambiar tu apodo por N gemas?"); nunca en pruebas (BBPC_DRYRUN_TEAM=1 lo omite con log).
    public static class RecoveredRenameDialog
    {
        public const string NameMd5 = "0cda37e76f47a0dbc15dddada2c4efc9", BorderMd5 = "16abc1e3d64c8a1423b404090313faf9";
        private static List<RecoveredBoxItem> boxes; // ultimo GET /user/box/list (UserNameManager.boxModels)
        public static List<RecoveredBoxItem> Boxes => boxes;

        // Sin [Serializable]: se leen con DataContractJsonSerializer, que con ese atributo exige todos los campos (un campo ausente = SerializationException).
        public sealed class RecoveredBoxItem { public string box_id, box_title, color, unlock_text; public SongImage fore_box; public bool unlock_status; public long unlock_ts; }
        public sealed class RecoveredBoxList { public RecoveredBoxItem[] items; }

        // Raiz authored sin tamano (Canvas 0x0): se estira y se sube de orden, como el resto de dialogos de pack.
        public static RecoveredUiTree Build(RecoveredFrontend f, string md5, string sceneName, int sort)
        {
            var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = md5 });
            var scene = pack != null ? Array.Find(pack.scenes, s => s.name == sceneName) : null;
            if (scene == null) { Debug.LogWarning("[BBPC.NameChange] " + sceneName + ": " + RecoveredUiPacks.LastError); return null; }
            var tree = RecoveredUiBuilder.Build(pack, scene, f.transform, f.PortraitCamera);
            var root = tree.Root; root.SetActive(true); root.transform.SetAsLastSibling();
            Stretch(root.transform as RectTransform);
            foreach (var cv in root.GetComponentsInChildren<Canvas>(true))
            {
                cv.overrideSorting = true; cv.sortingOrder = sort; if (cv.GetComponent<GraphicRaycaster>() == null) cv.gameObject.AddComponent<GraphicRaycaster>();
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

        public static void Wire(GameObject go, Action act)
        {
            if (go == null || !go.TryGetComponent<Button>(out var b)) return;
            b.interactable = true; b.transition = Selectable.Transition.None; b.onClick.RemoveAllListeners(); b.onClick.AddListener(() => act());
        }

        public static void SetText(Transform t, string text) { if (t != null && t.TryGetComponent<Text>(out var x)) { x.supportRichText = true; x.text = text; } }

        public static void Close(RecoveredUiTree tree) { if (tree != null && tree.Root != null) { tree.Root.SetActive(false); UnityEngine.Object.Destroy(tree.Root); } }

        // DialogTool.CreateDialog (BaseDialog generico): titulo + mensaje + OK. Sobre el dialogo de nombre (orden 1000 > 900).
        public static GameObject Info(RecoveredFrontend f, string title, string message, bool left, Action ok = null)
        {
            var root = RecoveredTipsDialog.Show(f, f.transform, message, ok, null, false);
            if (root == null) return null;
            // ShowResultDialog: ShowWithOKSE (vslot 0x178) = SE_Tap al abrir; boton OK = DismissWithOKSE (0x1c0/0x1b8) = SE_Tap.
            RecoveredSoundManager.PlayOneShot("SE_Tap");
            foreach (var b in root.GetComponentsInChildren<Button>(true)) if (b.name == "DoneButton") b.onClick.AddListener(() => RecoveredSoundManager.PlayOneShot("SE_Tap"));
            foreach (var t in root.GetComponentsInChildren<Text>(true))
            {
                if (t.name == "TitleText") t.text = title;
                else if (t.name == "MessageText" && left) t.alignment = TextAnchor.MiddleLeft; // Text.set_alignment(3) en <Start>b__50_2 (introduccion)
            }
            return root;
        }

        // CustomBfPanel.<Start>b__50_0: UserNameManager.canBox ? CreateChooseChangeDialog : CreateChangeNameDialog.
        public static IEnumerator OpenChange(RecoveredFrontend f, Action changed)
        {
            bool canBox = false;
            if (f.Services != null)
                yield return f.Services.GetUserBoxes(body =>
                {
                    if (body == null) return;
                    try { var list = RecoveredReadContracts.Data<RecoveredBoxList>(body); if (list != null && list.items != null && list.items.Length > 0) { boxes = new List<RecoveredBoxItem>(list.items); canBox = true; } }
                    catch (Exception e) { Debug.LogWarning("[BBPC.NameChange] box/list: " + e.Message); }
                });
            Debug.Log("[BBPC.NameChange] canBox=" + canBox + " cajas=" + (boxes != null ? boxes.Count : 0));
            if (canBox) OpenChoose(f, changed); else OpenRename(f, changed);
        }

        // ChooseChangeDialog (lightdialog9): NameButton -> ChangeNameDialog, BorderButton -> ChangeBorderDialog (LoadData), CloseButton cierra.
        public static void OpenChoose(RecoveredFrontend f, Action changed)
        {
            var tree = Build(f, BorderMd5, "ChooseChangeDialog", 900); if (tree == null) return;
            SetText(tree.Find("TitleText")?.transform, RecoveredLocalization.Text("change_something", "Change"));
            foreach (var pair in tree.Objects)
            {
                var go = pair.Value; if (go == null || go.transform.parent == null) continue;
                var label = go.transform.Find("Text");
                if (go.name == "NameButton") { SetText(label, RecoveredLocalization.Text("change_your_name", "Your Name")); Wire(go, () => { Close(tree); OpenRename(f, changed); }); }
                else if (go.name == "BorderButton") { SetText(label, RecoveredLocalization.Text("change_your_frame", "Name Frame")); Wire(go, () => { Close(tree); RecoveredNameFrameDialog.Open(f, changed); }); }
            }
            Wire(tree.Find("CloseButton"), () => Close(tree));
            Debug.Log("[BBPC.NameChange] ChooseChangeDialog abierto");
        }

        // ChangeNameDialog.ShowResultDialog(UpdateProfileResult): tabla de claves I18N (Success, NameFormat, NameRule, NameUpdateLimit, NameInterval, LengthLimit, NotChange; resto -> loading_fail_retry_later).
        public static string ResultText(int? r)
        {
            switch (r ?? -9999)
            {
                case 0: return RecoveredLocalization.Text("name_change_success", "Name changed");
                case 1: return RecoveredLocalization.Text("name_wrongformat", "Format incorrect");
                case 2: return RecoveredLocalization.Text("name_illegal", "Illegal name");
                case 3: return RecoveredLocalization.Text("name_change_nochance", "Name changes exhausted");
                case 4: return RecoveredLocalization.Text("tip_operation_is_too_often", "Operation is too often, please try again later");
                case 5: return RecoveredLocalization.Text("name_lengthlimits", "Limit 20 characters.");
                case 6: return RecoveredLocalization.Text("name_not_change", "New name can not be the same as your current name.");
                default: return RecoveredLocalization.Text("loading_fail_retry_later", "Server is busy. Please try later.");
            }
        }

        // DialogTool.CreateLoadingMaskDialog -> LoadingDialog.prefab (lightdialog 1431501a..., igual que la tienda): se muestra durante UpdateScreenNameAsync.
        internal static GameObject ShowMask(RecoveredFrontend f)
        {
            try
            {
                var pack = RecoveredUiPacks.Load(new RemoteSongFile { md5 = "1431501a796586d0795ad2757fea789c" });
                var scene = pack == null ? null : Array.Find(pack.scenes, sc => sc.name == "LoadingDialog");
                if (scene == null) { Debug.LogWarning("[BBPC.NameChange] LoadingDialog: " + RecoveredUiPacks.LastError); return null; }
                var tree = RecoveredUiBuilder.Build(pack, scene, f.transform, f.PortraitCamera);
                var root = tree.Root; root.transform.SetAsLastSibling(); root.transform.localScale = Vector3.one;
                var rt = root.transform as RectTransform;
                if (rt != null) { rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; }
                root.transform.localPosition = new Vector3(root.transform.localPosition.x, root.transform.localPosition.y, 0);
                var cv = root.GetComponentInChildren<Canvas>(true); if (cv != null) { cv.overrideSorting = true; cv.sortingOrder = 1100; }
                var spin = tree.Find("Loading"); if (spin != null && spin.GetComponent<RecoveredLoadingIndicator>() == null) spin.AddComponent<RecoveredLoadingIndicator>();
                return root;
            }
            catch (Exception e) { Debug.LogWarning("[BBPC.NameChange] LoadingMask: " + e.Message); return null; }
        }

        public static string Quote(string v) { return "\"" + (v ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""; }

        public static void OpenRename(RecoveredFrontend f, Action changed)
        {
            var tree = Build(f, NameMd5, "ChangeNameDialog", 900); if (tree == null) return;
            var profile = f.Account.Profile; int price = profile != null ? profile.change_name_price : 0; string current = profile != null ? profile.screen_name ?? "" : "";
            SetText(tree.Find("TitleText")?.transform, RecoveredLocalization.Text("nickname_change_desc", "Change Your Name"));
            SetText(tree.Find("IntroduceText")?.transform, RecoveredLocalization.Text("change_name_price", "Change your nickname for _$$_ gem(s)?").Replace("_$$_", "<color=#FF0010>" + price.ToString(CultureInfo.InvariantCulture) + "</color>"));
            SetText(tree.Find("YText")?.transform, RecoveredLocalization.Text("name_change_confirm", "Confirm"));
            SetText(tree.Find("NText")?.transform, RecoveredLocalization.Text("cancel", "Cancel")); // LocalizedText key "cancel" (typetree lessuseddialog)
            var fieldGo = tree.Find("InputField"); InputField field = null;
            if (fieldGo != null)
            {
                var ph = fieldGo.transform.Find("Placeholder"); var tx = fieldGo.transform.Find("Text");
                // Placeholder GO inactivo en el prefab (typetree ChangeNameDialog): el original no lo muestra nunca, ni al borrar el nombre.
                field = fieldGo.GetComponent<InputField>() ?? fieldGo.AddComponent<InputField>();
                field.targetGraphic = fieldGo.GetComponent<Graphic>(); field.lineType = InputField.LineType.SingleLine;
                if (tx != null) field.textComponent = tx.GetComponent<Text>();
                if (ph != null) field.placeholder = ph.GetComponent<Graphic>();
                if (fieldGo.GetComponent<NoSelectAllOnFocus>() == null) fieldGo.AddComponent<NoSelectAllOnFocus>().field = field;
                field.text = current; // UserNameManager.userName.Subscribe -> nameField.text
            }
            var clean = tree.Find("ClearButton") ?? tree.Find("cleanButton");
            if (clean != null && field != null)
            {
                clean.SetActive(!string.IsNullOrEmpty(field.text));
                field.onValueChanged.AddListener(v => clean.SetActive(!string.IsNullOrEmpty(v)));
                Wire(clean, () => { field.text = ""; });
            }
            bool busy = false;
            Wire(tree.Find("NoButton"), () => { if (busy) return; RecoveredSoundManager.PlayOneShot("SE_Tap"); /* _Start_b__4_4 = DismissWithOKSE */ Close(tree); });
            Wire(tree.Find("YesButton ") ?? tree.Find("YesButton"), () => /* el GameObject del prefab se llama "YesButton " (con espacio) */
            {
                if (busy || field == null) return;
                string name = field.text ?? "";
                // <Start>b__4_3: 1..20 caracteres y distinto del nombre actual; si no, ShowResultDialog(LengthLimit/NotChange).
                if (name.Length < 1 || name.Length > 20) { Info(f, RecoveredLocalization.Text("nickname_change", "Change"), ResultText(5), false); return; }
                if (name == current) { Info(f, RecoveredLocalization.Text("nickname_change", "Change"), ResultText(6), false); return; }
                f.StartCoroutine(Change(f, tree, name, price, changed, b => busy = b));
            });
            Debug.Log("[BBPC.NameChange] ChangeNameDialog abierto precio=" + price + " actual=" + current);
        }

        // ChangeNameDialog.ChangeName (d__5): sin gemas -> dialogo de error (ir a la tienda); si no POST, resultado, y se cierra con Success/NameUpdateLimit.
        private static IEnumerator Change(RecoveredFrontend f, RecoveredUiTree tree, string name, int price, Action changed, Action<bool> setBusy)
        {
            var wealth = f.Account.Wealth; int gems = wealth != null ? wealth.diamond : 0;
            Debug.Log("[BBPC.NameChange] Confirmar nombre=" + name + " precio=" + price + " gemas=" + gems);
            if (gems < price)
            {
                RecoveredTipsDialog.Show(f, f.transform, RecoveredLocalization.Text("gem_not_enough", "Not enough gems. Go to purchase?"), () => { Close(tree); f.Navigation.Select(MainPage.Shop); });
                yield break;
            }
            setBusy(true);
            var mask = ShowMask(f);
            string json = "{\"screen_name\":" + Quote(name) + ",\"diamond\":" + price.ToString(CultureInfo.InvariantCulture) + ",\"client_id\":\"" + Guid.NewGuid().ToString("N") + "\",\"type\":0}";
            int? result = null;
            if ((Debug.isDebugBuild && Environment.GetEnvironmentVariable("BBPC_DRYRUN_TEAM") == "1")) { Debug.Log("[BBPC.Profile] DRYRUN POST profile/v2 body=" + json + " (sin POST)"); result = 6; }
            else yield return f.Services.PostProfileChange(json, r => result = r);
            if (mask != null) { mask.SetActive(false); UnityEngine.Object.Destroy(mask); }
            setBusy(false);
            Info(f, RecoveredLocalization.Text("nickname_change", "Change"), ResultText(result), false);
            if (result == 0 || result == 3) { Close(tree); if (changed != null) changed(); }
        }
    }

    // InputField legacy hace SelectAll() al activarse (OnFocus) salvo en teclado tactil (Android: MoveTextEnd). El original (Android) no selecciona: caret al final.
    public class NoSelectAllOnFocus : MonoBehaviour
    {
        public InputField field; bool was;
        void LateUpdate() { if (field == null) return; bool f = field.isFocused; if (f && !was) { field.caretPosition = field.text.Length; field.selectionAnchorPosition = field.caretPosition; } was = f; }
    }
}
