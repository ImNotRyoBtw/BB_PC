using UnityEngine;
using UnityEngine.UI;

namespace BBPC.UnityRuntime
{
    // BFCoverComponent.qualityBgDict / qualityIconDict (serialized in the original prefabs, sharedassets3):
    //   RarityV2Type 10 -> bg 1k / icon r      20 -> 2k / s      30 -> 3k / u      101..106 (EX) -> 3k / ex1..ex6
    //   key 0 (no rarity) -> bg bk, no icon.
    // Observed server data: rarity_v2 10 (rarity 3/4) and 20 (rarity 5). Old roles without rarity_v2 fall back to rarity >= 5 ? 20 : 10.
    public static class RecoveredRarity
    {
        // RoleModel.get_RarityV2 (Ghidra 0x28B363C): con EXLevel -> 100 + EXLevel (iconos ex1..ex6); sin EXLevel: rarity_v2 si es < 100, si es >= 100 -> 30; sin rarity_v2 -> null.
        public static int StrictV2(RecoveredServerRole role)
        {
            if (role == null) return 0; if (role.ex_level.HasValue) return 100 + role.ex_level.Value;
            if (!role.rarity_v2.HasValue) return 0; return role.rarity_v2.Value < 100 ? role.rarity_v2.Value : 30;
        }
        public static int V2(RecoveredServerRole role) => role == null ? 0 : role.ex_level.HasValue ? 100 + role.ex_level.Value : role.rarity_v2.HasValue ? StrictV2(role) : (role.rarity >= 5 ? 20 : role.rarity > 0 ? 10 : 0);

        public static Sprite Find(RecoveredUiData data, string name)
        {
            var r = Look(data, name); if (r != null) return r;
            // 1k/2k/3k/s/u/ex* viven en sharedassets3 (no en cada bundle): fallback al set de skins.
            if (fallback == null) { var ta = Resources.Load<TextAsset>("RecoveredSkins606/skins"); fallback = ta != null ? JsonUtility.FromJson<RecoveredUiData>(ta.text) : new RecoveredUiData(); }
            return ReferenceEquals(fallback, data) ? null : Look(fallback, name);
        }
        private static RecoveredUiData fallback;
        private static Sprite Look(RecoveredUiData data, string name)
        {
            if (data == null || data.assets == null) return null;
            foreach (var asset in data.assets) if (asset.type == "Sprite" && asset.name == name) return RecoveredUiBuilder.Asset<Sprite>(data, asset.id);
            return null;
        }

        // strict=true: RoleModel.get_RarityV2 (0x28B363C) sin rarity_v2 devuelve null (sin caer a "rarity"): UpdateQualityIcon usa qualityBgDict[0], sin icono.
        public static void Apply(RecoveredUiData data, Image background, Image icon, RecoveredServerRole role, bool strict = false)
        {
            int v2 = strict ? StrictV2(role) : V2(role);
            string bg = v2 == 10 ? "1k" : v2 == 20 ? "2k" : v2 == 30 ? "3k" : v2 >= 101 && v2 <= 106 ? "3k" : "bk";
            string ic = v2 == 10 ? "r" : v2 == 20 ? "s" : v2 == 30 ? "u" : v2 >= 101 && v2 <= 106 ? "ex" + (v2 - 100) : null;
            if (background != null) { var s = Find(data, bg); if (s != null) background.sprite = s; }
            if (icon != null)
            {
                var s = ic != null ? Find(data, ic) : null;
                if (s != null) icon.sprite = s;
                icon.enabled = s != null;
            }
        }
    }
}
