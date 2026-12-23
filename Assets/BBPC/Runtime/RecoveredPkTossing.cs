using System;
using System.Collections;
using UnityEngine;

namespace BBPC.UnityRuntime
{
    // Caja/moneda del PK ("tossing"). Ghidra 6.1: VSLegacyController / TeamLegacyController. El objeto es PkDisplayConfig {Animator displayAnimator, long displayTs}, que viene en
    // SliderUIInfoConfig.PkConfig (+0x28) del bundle pk_bar de la fase (InitSettlementConfig 0x282BD20). box_id y keepsake_id no intervienen; el icono que sale al abrirse va dentro del prefab/clips.
    //  Aparece: PlayRoomPkPresenter._FinishPk_d__17 (0x2847128), al pasar el fin de la fase, segun CurrentSeasonModel.ThemeType:
    //    6 (LegacyMix, S29) StartLegacySettlement (VS 0x282C14C / Team 0x281EC78): solo PkConfig; nulo -> nada.
    //    5 (S25) StartSettlementEffect (0x282BD40 / 0x281E1C8): PkConfig o, si es nulo, s25Display del APK (la moneda, sharedassets8 #513).
    //    0/1/3 StartSettlementEffectWithoutDefault (0x282C3A0 / 0x281EEE0): solo PkConfig.   2 (S28): nada.   4 (S24): StartCoinTossing con HugeKillConfigs.displayConfig, NO portado.
    //  Se resuelve: DismissTossing (VS 0x282BC14 / MoveNext 0x282D730, Team 0x281DFA8) desde ExecutePk (fin + 2000 ms): trigger Fail -> derecha? RIGHT : LEFT, Win -> derecha? LEFT : RIGHT, resto UP;
    //    espera 1000 ms (theme 6) o max(0, displayTs - 500), lanza el efecto del ganador (Action, no se espera) y a los 500 ms destruye el objeto. Sin objeto el efecto sale al instante.
    // Instantiate(displayAnimator, LegacyController/DisplayParent): objeto de mundo en (0,0,0) escala 1 (level8/11/22).
    public sealed class RecoveredPkTossing : MonoBehaviour
    {
        private const int Layer = 30, LegacyMix = 6; // capa de la escena original del port
        private RecoveredFrontend fe; private int theme; private bool test; private string preparedKey; private RecoveredEntryEffectPlayer.Pack config; private RecoveredEntryEffectPlayer current;
        public bool Active { get { return current != null; } }

        public static RecoveredPkTossing Attach(GameObject host, RecoveredFrontend fe)
        {
            int theme = RecoveredLegacyRules.ThemeOf(fe != null && fe.Services != null ? fe.Services.SeasonRawJson : null), forced; bool test = false;
            if (Debug.isDebugBuild)
            {
                if (int.TryParse(Environment.GetEnvironmentVariable("BBPC_FORCE_THEME"), out forced)) theme = forced;
                test = Environment.GetEnvironmentVariable("BBPC_PK_TOSS_TEST") == "1"; // solo Development Build: ejercita el motor con la moneda de S25 en cualquier tema
            }
            var c = host.AddComponent<RecoveredPkTossing>(); c.fe = fe; c.theme = theme; c.test = test; return c;
        }

        // InitSettlementConfig (PreparePk): displayDir = <pk_bar convertido>/display; solo existe si el bundle trae PkConfig.
        public void Prepare(string displayDir, string md5)
        {
            string key = md5 ?? ""; if (preparedKey == key) return; preparedKey = key; config = null;
            if (!test && (theme < 0 || theme == 2 || theme == 4)) return;
            if (!string.IsNullOrEmpty(md5)) config = RecoveredEntryEffectPlayer.FromDirectory(displayDir, md5.ToLowerInvariant());
            if (config == null && (theme == 5 || test)) config = RecoveredEntryEffectPlayer.Shipped("pk_display_s25");
            if (Debug.isDebugBuild) Debug.Log("[BBPC.PkTossing] theme=" + theme + " pk_bar=" + key + (test ? " PRUEBA con la moneda de S25" : config != null ? " con PkConfig displayTs=" + config.DurationSec * 1000f : " sin PkConfig: no hay caja"));
        }

        // FinishPk: Instantiate(displayAnimator, displayParent); el Animator arranca en su estado por defecto.
        public void Show()
        {
            Clear(); if (config == null) return; var roles = fe != null && fe.PlayRoom != null ? fe.PlayRoom.Roles : null; var cam = roles != null ? roles.SceneCamera : null; if (cam == null) { Debug.LogWarning("[BBPC.PkTossing] sin camara de escena"); return; }
            current = RecoveredEntryEffectPlayer.Play(config, cam.transform.parent, false, null, Layer); current.Hold = true; current.name = "PkDisplay"; current.transform.localPosition = Vector3.zero;
            if (Debug.isDebugBuild) Debug.Log("[BBPC.PkTossing] aparece");
        }

        // DismissTossing: la corrutina acaba cuando toca lanzar el efecto; el objeto se destruye 500 ms despues.
        public IEnumerator Dismiss(int result, bool right)
        {
            var mine = current; if (mine == null) yield break; float wait = theme == LegacyMix || test ? 1f : Mathf.Max(0f, config.DurationSec - 0.5f);
            string trigger = result == 0 ? (right ? "RIGHT" : "LEFT") : result == 2 ? (right ? "LEFT" : "RIGHT") : "UP";
            mine.SetTrigger(trigger); if (Debug.isDebugBuild) Debug.Log("[BBPC.PkTossing] trigger " + trigger + " resultado=" + result + " derecha=" + right + " efecto en " + wait + " s");
            yield return new WaitForSeconds(wait); if (mine == null || current != mine) yield break;
            Destroy(mine.gameObject, 0.5f);
        }

        private void Clear() { if (current != null) Destroy(current.gameObject); current = null; }
        private void OnDestroy() { Clear(); }
    }
}
