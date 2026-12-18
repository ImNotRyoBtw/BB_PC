using UnityEngine;

namespace BBPC.UnityRuntime
{
    // Packs de Team VS por temporada. Cada temporada trae su bundle android_S<N>_config_teamvs (season_hotfix_bundle[N].teamvs) con los mismos prefabs
    // (S<N>_TEAMVS_PREPARE/LOADING/END_Remote) y sprites de faccion propios. Packs locales (UiPackWorker, ver ORIGEN.txt de cada carpeta):
    // S28 = ...91/92/93 (Metal Sonic vs Sonic), S29 = ...95/96/97 (Mr.L vs MX, android_S29_config_teamvs_5dc4d89547). Temporadas > 29 usan S29 hasta tener su pack.
    public static class RecoveredTeamVsSeason
    {
        public static int Id { get { try { var fe = Object.FindObjectOfType<RecoveredFrontend>(); if (fe != null && fe.Services != null && fe.Services.Season != null && fe.Services.Season.season_id > 0) return fe.Services.Season.season_id; } catch (System.Exception) { } return 28; } }
        private static bool S29 { get { return Id >= 29; } }
        public static string PreparePack { get { return S29 ? "7e4a1b0c2d9f4e8a8c5b3a1d6f0e2c95" : "7e4a1b0c2d9f4e8a8c5b3a1d6f0e2c91"; } }
        public static string LoadingPack { get { return S29 ? "7e4a1b0c2d9f4e8a8c5b3a1d6f0e2c96" : "7e4a1b0c2d9f4e8a8c5b3a1d6f0e2c92"; } }
        public static string EndPack { get { return S29 ? "7e4a1b0c2d9f4e8a8c5b3a1d6f0e2c97" : "7e4a1b0c2d9f4e8a8c5b3a1d6f0e2c93"; } }
        public static string PrepareScene { get { return S29 ? "S29_TEAMVS_PREPARE_Remote" : "S28_TEAMVS_PREPARE_Remote"; } }
        public static string LoadingScene { get { return S29 ? "S29_TEAMVS_LOADING_Remote" : "S28_TEAMVS_LOADING_Remote"; } }
        public static string EndScene { get { return S29 ? "S29_TEAMVS_END_Remote" : "S28_TEAMVS_END_Remote"; } }
        // sprites de faccion del pack End: faccion 0 / 1 (S28 Metal Sonic / Sonic; S29 Mr.L / MX)
        public static string Icon(int faction) { return S29 ? (faction == 0 ? "icon-Mr.L" : "icon-Mx") : (faction == 0 ? "icon-metalsonic" : "icon-sonic"); }
    }
}
