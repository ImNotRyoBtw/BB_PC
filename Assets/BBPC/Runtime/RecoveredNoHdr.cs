using UnityEngine;

namespace BBPC.UnityRuntime
{
    // GraphicsSettings del original (data.unity3d): m_TierSettings_Tier1..3.useHDR = false. En Windows el nivel por defecto usa HDR y las particulas aditivas
    // pasan de 1: al oscurecer el fondo con un dialogo seguian brillando (chispas naranjas sobre Recompensa, Mi record y la ayuda de VS).
    internal static class RecoveredNoHdr
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install() { Camera.onPreCull -= Off; Camera.onPreCull += Off; }
        private static void Off(Camera camera) { if (camera != null && camera.allowHDR) camera.allowHDR = false; }
    }
}
