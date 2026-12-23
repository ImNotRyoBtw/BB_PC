using System.Collections;
using UnityEngine;
using UnityEngine.UI;
namespace BBPC.UnityRuntime
{
    // VSRacePresenter (PlayRoom.S16Effect, 0x280DB6C..0x280E244) para la temporada S22 (season_theme 2 = RunSeason; VSGameManager.IsSeason22).
    // Awake: isRacing = IsSeason22; camaras (Main+UI) a ortho 6,5 (el port: RecoveredRolePresentation.SetCameraSize); isRight = GetCurrentMatchPlayType()==1 (el propio es el BF, lado derecho).
    // SetScore -> CheckLead (0x280DD34): sin isRacing o con lockPkRace no hace nada; inPk nunca se activa en VS (StartPkRace no tiene llamadores); compara pScore/rScore:
    //   propio por delante -> status = !isRight; rival por delante -> status = isRight; empate -> nada. El que va por delante queda a la derecha.
    // SwitchPosition (0x280DDC4): si currentStatue==status o isChanging -> nada. PrepareSwitch (oculta el texto de nombre, emoji off). Sequence 0,5 s: BF.moveTransform.DOLocalMoveX(status ? -3,08 : 0) y
    //   Boss.moveTransform.DOLocalMoveX(status ? +3,08 : 0) (ease por defecto OutQuad); 0,25 s: SetDecorMirrorWithEffect; OnComplete: currentStatue=status, ResetPosition (reposiciona y muestra el texto), isChanging=false.
    // LockedPkRace (0x280E1FC, desde FinishPk): inPk=false, lockPkRace=true (nunca se libera: FinishPkRace no tiene llamadores en VS). RefreshPkRace(result) (0x280E208): 2 -> !isRight, 0 -> isRight, 1 -> nada.
    // Escala 0,75 / posicion (+-0,5;-0,5) del Role y de los nodos de efectos (SetScaleAndPosition), espejo e intercambio izquierda/derecha: RecoveredRolePresentation.SetVsRace/SetVsMirror. NO portado: DealPlayEffect de los decors, SetEmojiPos/SetEmojiEnable y SetScore(finish=true) de ProcessToNext.
    public sealed class RecoveredVsRace : MonoBehaviour
    {
        private const float Shift = 3.08f, MoveSec = 0.5f;
        private RecoveredFrontend fe; private RecoveredVsHud hud; private bool isRight, isChanging, currentStatue, lockPk; private int pScore, rScore;
        private float bfApplied, bossApplied, bfFrom, bfTo, bossFrom, bossTo, t = -1f; private Transform selfLabel, rivalLabel;

        public static RecoveredVsRace Create(RecoveredFrontend fe, RecoveredVsHud hud, bool selfBoss)
        {
            if (!RecoveredIntenseChasing.IsSeason22(fe)) return null;
            var stage = hud != null && hud.PkRoot != null ? hud.PkRoot.parent : null; // UI/Stage (vive y muere con el HUD del VS)
            var go = new GameObject("VSRacePresenter"); go.transform.SetParent(stage != null ? stage : fe.transform, false);
            var r = go.AddComponent<RecoveredVsRace>(); r.fe = fe; r.hud = hud; r.isRight = !selfBoss;
            if (stage != null) { r.selfLabel = stage.Find("BattlerInfo/PlayerBattlerInfo"); r.rivalLabel = stage.Find("BattlerInfo/RivalBattlerInfo"); }
            if (fe.PlayRoom != null && fe.PlayRoom.Roles != null) { fe.PlayRoom.Roles.SetCameraSize(6.5f); hud.UiCameraSize = 6.5f; fe.PlayRoom.Roles.SetVsRace(new Vector2(0.5f, -0.5f), 0.75f); hud.PlaceInfos(fe.PlayRoom.Roles); }
            Debug.Log("[BBPC.VsRace] S22: camara base 6,5, isRight=" + r.isRight);
            return r;
        }

        public void SetScore(int player, int rival) { if (player == pScore && rival == rScore) return; pScore = player; rScore = rival; CheckLead(); }
        private void CheckLead()
        {
            if (lockPk) return;
            if (rScore < pScore) Switch(!isRight); else if (pScore < rScore) Switch(isRight);
        }
        public void LockedPkRace() { lockPk = true; }
        public void RefreshPkRace(int result) { if (result == 2) Switch(!isRight); else if (result == 0) Switch(isRight); }
        // true si el rol (boss/bf) esta ahora en el lado izquierdo (boss por defecto; con currentStatue intercambiados)
        public bool OnLeft(bool boss) { return boss != currentStatue; }

        private void Switch(bool status)
        {
            if (currentStatue == status || isChanging) return;
            isChanging = true; HideLabels(true);
            bfFrom = bfApplied; bossFrom = bossApplied; bfTo = status ? -Shift : 0f; bossTo = status ? Shift : 0f; t = 0f; mirrored = false; pendingStatus = status;
            if (Debug.isDebugBuild) Debug.Log("[BBPC.VsRace] SwitchPosition status=" + status + " p=" + pScore + " r=" + rScore);
        }
        private bool pendingStatus;

        private void LateUpdate()
        {
            var roles = Roles; if (roles == null || roles.Slot(false) == null || t < 0f) return;
            t += Time.deltaTime; float k = Mathf.Clamp01(t / MoveSec), e = 1f - (1f - k) * (1f - k); // OutQuad
            bfApplied = Mathf.Lerp(bfFrom, bfTo, e); bossApplied = Mathf.Lerp(bossFrom, bossTo, e);
            roles.Slot(false).root.localPosition = new Vector3(bfApplied, 0f, 0f); roles.Slot(true).root.localPosition = new Vector3(bossApplied, 0f, 0f);
            if (!mirrored && t >= 0.25f) { mirrored = true; roles.SetVsMirror(pendingStatus); } // Sequence 0,25 s: SetDecorMirrorWithEffect(status)
            if (k >= 1f) { t = -1f; currentStatue = pendingStatus; isChanging = false; HideLabels(false); hud.PlaceInfos(roles); }
        }
        private bool mirrored = true; private RecoveredRolePresentation Roles { get { return fe != null && fe.PlayRoom != null ? fe.PlayRoom.Roles : null; } }

        // PrepareSwitch: textInfo.gameObject.SetActive(false); ResetPosition (OnComplete): vuelve a mostrar el texto sobre su rol.
        private void HideLabels(bool hide)
        {
            if (selfLabel != null) selfLabel.gameObject.SetActive(!hide); if (rivalLabel != null) rivalLabel.gameObject.SetActive(!hide);
        }
    }
}
