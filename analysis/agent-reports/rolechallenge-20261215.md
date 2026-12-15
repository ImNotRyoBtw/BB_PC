# Role Challenge: verificacion de vigencia (15-dic-2026)

Veredicto: existe en el cliente 6.0.6 pero NO hay evidencia de red ni de UI de entrada. NO portado.

Evidencia a favor (existe):
- Catalogo addressables lista Scenes/RoleChallengePlayRoom, Scenes/RoleChallengeEndRoom y prefabs MainRoom/RoleChallengeMode/{RoleChallengeUnlockedDialog,RoleChallengeDisplayDialog} (uploads/logs_frida_v2/LOG_NET_v3.txt).
- LogReal606: el JSON de roles trae un unico `challenge` por rol: bf_varevil {boss_rid, sid:JwEZ, title:"Lunar Rhapsody", mode:1, win_condition:{type:7}, rpg_mode:{boss_hp:200, charge_count:50}}; user info trae `challenge_prize:0`. CustomBfModel.Challenge (RoleChallengePreviewModel) llega a CustomBfPanel.
- dump.cs 6.0.6: RoleChallengePresenter/PlayRoomManager/EndPresenter/Report (JumpScareHit, BossHp, HitBossCount, HitShieldCount).

Evidencia en contra (no portable fielmente):
- Ningun ui-enter/clic sobre RoleChallengeButton/Display/Dialog en LogReal606/LogF/LogAll/LogUI: el usuario real nunca entro.
- Ningun endpoint de inicio/reporte/liquidacion del modo en los logs (los hits "challenge" son nombres de stages/covers, `leaderboard/challenge` y `challenge/prize` son de otro sistema ya portado: ChallengeRewardDialog).
- RoleChallengeButton no aparece en typetree ni en el export AssetRipper (solo en dump.cs): sin prefab real para reconstruir la UI.
- Sin respuestas grabadas, el POST de report y la liquidacion (4 SettlementDisplay, JumpScare, NoteBoard) serian inventados.

Siguiente paso si se quiere: capturar con Frida una sesion real con el rol bf_varevil (entrada + partida + report) y extraer el prefab RoleChallengeDisplayDialog del bundle (sharedassets/ui) antes de portar.
