# Archivo BossFight + 3v3 semana 20261213 (season 28)

GET reales (sin POST), via puerto: dump Dev en `RecoveredServiceClient.Get` (env `BBPC_DUMP_GET_DIR`, solo Development Build) + driver `teamvs; godlb`. Sanitizados (auid/player_id/screen_name/client_id/token... = `<redacted>`).
Sim\ (Assets/StreamingAssets/Recovered606/Sim):
- bossfight_week_20261213_battle_season.json (boss_fight_entry, team_vs_entry, bossfight_collection_id=bossfight_s28, close_ts 1797224400000)
- bossfight_week_20261213_summon_leaderboard_s28.json, bossfight_week_20261213_app_config_dynamic.json
- teamvs_week_20261213_teamvs_info_s28.json (GET teamvs/info?season_id=28, period 28_2026121100)
Ya existentes (grabados antes, mismos bosses): bossfight_create_real.json (lista de 6 bosses; es la respuesta del POST create, no hay GET bossfight/info en el port), role_collection_bossfight_s28_LOG_NET_v3.json, process_resource_v2_*.json.
No capturado: summon/tasks y role/collection en vivo (el panel BossFight llama POST create; no se hizo POST).

Bundles (fuera del repo, CDN GET, md5 verificado): `C:\Users\elpri\Downloads\BB_PC\archive\bossfight_week_20261213\` (bundles\ = 6 bosses + iconos; transport\ = copia BBPC.Content606; packs-v2\ = 12 packs convertidos) y `archive\teamvs_week_20261213\` (3v3 sonic/metalsonic ex1-3, bird, circleprisoner, jason, nikku, bushwhack, covers, iconos; packs-v2\ = 2). Nombre = <archivo>.<md5>.
Bosses (rid -> md5): polygonized d6c60eceb16f13eb9e44784c0b9aa153, slammed dd321fdd466280708796497bf5bb4be5, greetings 4b7ba4a21c21ae7d348bb0c9fc10748b, blackimpostor 31a5566b508cdc51f960b63ba9f901b4, look ffdabdb9848d8796c80966bdd2c98e1d, hakurei 70ca1dcf8244674346b669fa8175ac57.
3v3: metalsonic ex1 3d5f7dce69fa439487d14172df34beb2, ex2 a96eafd073366c0d3ddf53dca4194a63, ex3 e7c03302d2afdcdb6223d4de5a6fe1b6; sonic ex1 6859db76c95252e63be9de4d8d816740, ex2 30a9b081ee306e73e9494b67b1eca516, ex3 075d7069015d01fbabc765af365013aa; bird 1007e5cf6e7235e5c199137312405d53; circleprisoner 12f0d590bf20f997b46a0738fb7d7cfb; jason 8525baade8111ad91e630ce3920ab0df; nikku 752195f7083a013e6ee68f085f98a5c3.
Falta: bundles de stage (cancion) de los bosses/3v3 y raw crudo con ids en archive\_raw_get_20261213 (contiene datos de cuenta; no subir).

Sim: BBPC_BOSS_SIM=1 ya lee solo de Sim\ (bossfight_create_real, role_collection); `teamvs sim` lee Sim\teamvs_info.json; no necesitan red. Sin fallback nuevo (los archivos con fecha son copias para referencia).

## Stages (canciones)
NO archivados: los ids de cancion (sid/aid) de los 6 bosses y del 3v3 no estan en ningun dato GET de esta semana. Revisado: `bossfight_create_real.json` (solo rid/title/icon/animation por boss), `teamvs_week_20261213_teamvs_info_s28.json` (solo period_id, tareas, summon_entry), battle_season, summon_leaderboard, role_collection y los 17 raw de `archive\_raw_get_20261213` (0 claves sid/aid/stage/song). El stage se asigna en el POST de matchmaking (bossfight create / teamvs match -> `stage:{sid,aid,bpm}`, como en `bossfight_1040_in.json`, `teamvs_room_1040.json`), que no se hizo (solo GET). Los `sid` hallados en Sim\ (m3Q4/bbA5, 8qE/pBK, v55) son de semanas anteriores. El catalogo `nnwc_stages.json` (1220 items) no enlaza stage con boss; adivinar por keywords seria inventar. Para archivarlos hace falta capturar un POST create/match (autorizacion del usuario) o un log real con `stage`.
