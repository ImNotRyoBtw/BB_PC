# Trial: rol del maker en escena + replay (15-dic-2026)

## Ghidra (TrialScene)
- TrialAnimationPresenter.InstantiateBossByIndex: prefab del rol del maker -> `bossContainer.UpdateRoleFromPrefab`, `SetRoleMirror(1)`, cabeza `VSLifeBar.SetLeftHeadIcon`. `UpdateAnimation` solo hace idle del boss (BossAnimator.PlayIdleIfNeed). VSRefresh/Refresh animan SOLO `boyAnimator` (BF propio): el boss no se anima por las notas.
- TrialChallengePresenter.Update (por frame): CheckEmoticonSimSend, RestoreEmptyHit, RestoreGodSkill, RestoreRoleSwitch.
  - RestoreEmptyHit: 1o de `free_moves` sin hacer con `ts < playingTs(ms)` -> BossAnimator key 0/1/2/3 = Left/Down/Up/Right Success.
  - god_effects type 2 (RestoreRoleSwitch): `ts < playingTs` -> bossCurrent+1, SetLeftHeadIcon + InstantiateBossByIndex.
  - god_effects type 1 (RestoreGodSkill): `RestoreSkills.GodKillEffect` (HugeKillConfigs.GetKillConfig, RoleGodMode.DivineAttackState, texturas WinAssets por eff_id).
## Datos (Sim/trial_process.json, LOG_NET_v3)
role=1; free_moves 559 {ts,key}; god_effects 14 (type 2 x6 sin eff_id; type 1 x8 eff_*_s28); emoticon_send_actions 8 {ts,eid} + emoticon_info (anim bundles). Roles del maker = `record_info.battle_bfs` (animation url/md5, prefab bf_play).
## Port
- RecoveredTrialBattle: PrepareRole de cada battle_bfs (carga), `ApplyBoss` (InstantiateRole bf_play + ReplaceActor(1) + SetHeadIcons rival), `Replay` por frame (free_moves y god_effects type 2). WbProc gana free_moves/god_effects.
- RecoveredRolePresentation: `BossManual` (el boss no responde a Judged) y `PlayBossKey`.
- Prueba (trialopen; trialenter 0; trialaccept; trialstart, botplay, BBPC_SHOT_ASPECT=1): log `boss = rol del maker 0 bf_sbf_spacebpy`, luego `1 bf_neobf` por god_effect type 2; captura 20261215_164041_1 muestra el rol del maker en el lado boss. Animacion de free_moves no verificada visualmente (sin log).
## No portado (documentado)
- god_effects type 1 (kill divino): requiere HugeKillConfigs/WinAssets + RoleGodMode; no existe runtime ni pack en el port.
- emoticon_send_actions: stickers animados (bundles android_sticker_*) sin runtime en partida.
- Rol propio (BF) por BoyAnimator con modelo de celdas: el port conserva el BF del stage.
