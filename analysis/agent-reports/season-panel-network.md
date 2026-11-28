# Red del panel VS / Season (LogReal606.txt) - informe parcial

Metodo: scripts de scratchpad (bodies.py, shape.py) reconstruyen cuerpos desde lineas http-send y response-body-part por id.

## Endpoints
Host API https://api.makeawesomeapps.com. Query comun: appid=com.happy.game.beat.music.fight.android&appname=beatmusic&v=7.7.7&langes=es-MX&phonetype=android&osv=34&channel=Google+Play&resolution=720x1280&ab_flag=cover&timezone=-6 mas identificadores de dispositivo y sesion (omitidos).

1. GET /beatmusic/battle/season (ids 19, 271). El segundo añade season_id=28. 200, JSON, ETag, 41764 chars.
   data: season_id=28; start_ts=1792735200000 (2026-10-23 06:00 UTC); end_ts=1797566400000 (2026-12-18 04:00 UTC); bossfight_collection_id="bossfight_s28"; version="6.0.6"; title="Grand Dash"; collection_id="collect_s28"; rank_rewards[25]; rank_diff; record; vs_pass{is_premium,exp,level_tasks[50],exp_by_diamond,has_purchased}; star_shield=2; private_room=true; star_boost{count}; activity{type,activity_id="halloween_2026",active_point,lottery_cost,close_ts}; keepsake_tasks_id="28"; relics=1; divinity=0; season_theme=2.
   - boss_fight_entry: collection_id="bossfight_s28"; close_ts=1793944800000 (2026-11-06 06:00 UTC); refresh_ts=1794009600000 (2026-11-07 00:00 UTC); weeks=1; assault{cycle_id="20261030"}; extra_collection_id="halloween_2026"; summon_entry{min_rank:100,use_relics:[2]}.
   - world_boss_entry[3]: id="worldboss_s28_halloween_zardy"; period_id="28_202610311200"; start_ts=1793448000000 (2026-10-31 12:00 UTC); close_ts=1793448300000 (12:05 UTC); highest_diamond=2800; role{...}.
   - team_vs_entry: period_id="28_2026103000"; close_ts=1793944800000; refresh_ts=1794009600000; next_start_season_id=28; summon_entry{min_rank:100,use_relics,rewards}.
   - battle_1v1_entry: summon_entry{min_rank:300,...,god_slaying{min_rank:300},trial{trial_id:"28_20261030",status:3,end_ts,target:10,finish:0}}.
2. GET /app_config/dynamic (ids 5, 459; 304 con If-None-Match; cache 29445 chars). data: boss_fight_reward, season_guides, collection_info{collect_sNN.remote_prefab{name,android{url,md5},ios{url,md5}}}, holiday_activity, holiday_background_replacement, localized_string.holiday, world_boss_reward, team_vs_reward, team_vs, world_battle, season_hotfix_bundle{NN:{main,attract,teamvs}}. Ejemplo S27 main: name "S27_config", android md5 b60ebf8dd4ba2b5fbb6efa27cdc5869c. Entradas S28: pendiente.
3. POST /beatmusic/battle/bossfight/info (id 365, 200, 7531 chars). Request body no capturada (pendiente). data.boss_fight.bosses[9] {rid,type,rarity,title,icon,head_icon}.
4. POST /beatmusic/battle/bossfight/create (id 362, 200, 7816 chars). Request body no capturada (pendiente). data: room{id,battle_id,utoken,version}; ws_url="wss://api.makeawesomeapps.com/ws/bossfight?ws_id=<room>_<aid>"; boss_fight{bosses[9]}; udp_servers[{host:"dc1.udp.makeawesomeapps.com",ip,port:5566}]; udp_timeout=500; sync_timeout=3000.
5. POST /beatmusic/battle/item/operation (id 292). Body {"client_id","season_id":28,"action":1,"item_type":8,"match_id":null}. Resp 69 chars.
6. GET /beatmusic/battle/activity/tasks (id 348). Resp 5675 chars; keys daily, weekly, season; season.tasks[][] {tid:"halloween_2026#28_2_17_1",type,target,finish,rewards[{type,quantity}],status,desc,need_progress}.
7. POST /beatmusic/battle/activity/reward (ids 349, 351). Body {"client_id","season_id":28,"activity_id":"halloween_2026","type":1,"id":"halloween_2026#28_2_1_1","cost":0,"active_type":9}. Resp 58 chars.
8. Otros vistos: GET battle/keepsake/tasks (id 291), battle/mailbox/mail, battle/activity/rewards, task/battle, task/period/list, role/collection.
9. GET /common/init/config -> {"status":1,"data":{"gdpr":false}}.

## Momento de llamada
- Arranque: GET battle/season (id 19) con guild/intro y bundles S28_config, S28_config_attract, S28_config_teamvs.
- Click NavigationBar/VersusButton: GET battle/season?season_id=28 (id 271), bundle android_Halloween_VSBG, mailbox/mail.
- Dentro del VersusPanel: RewardButton -> SeasonDialogWithKeepSake (KeepsakeButton -> keepsake/tasks); StarBooster -> POST item/operation; VSPassBar -> VSPassDialog (sin POST observado); RecordButton/DetailButton -> SeasonDisplayDialog; SeasonPanel/S28_VS_Remote/RoleCollectionButton -> bundle android_S28RoleDialogRemote.
- Reclamar tarea de temporada: POST activity/reward.
- Bossfight: POST bossfight/info y create tras entrar en Halloween26EventDialog (~15 s despues de la pestaña).

## Bundles CDN (http://cdn.makeawesomeapps.com/mtools/beatmusic/ui/)
- android_S28_config_572752e70c.assetbundle; android_S28_config_attract_2a803361cb.assetbundle; android_S28_config_teamvs_c3c6ba9df4.assetbundle.
- android_Halloween_VSBG_1078ea4349.assetbundle; android_Halloween_0769cd9a31.assetbundle; android_Halloween26EventDialog_73e4e7ff50.assetbundle; android_Halloween26BossClearDialog_8499fb5ce7.assetbundle.
- android_S28BossClearDialogRemote_b6ac5dcaab.assetbundle; android_S28RoleDialogRemote_01c7b820b0.assetbundle.
- android_S28_SeasonIntroductionPage{Title,HeroImage,NameBox}Preset_*.assetbundle; android_S28_SeasonIntroductionDialogBackgroundPreset_456fcb35b9.assetbundle.
- Roles jefe: .../role/android_boss_s28_bossfight_{enraged,masterspark,objecterror,rushing,slaughtermidnight,superstitionjoyhour,thrillergen}_1029.
- El md5 completo solo aparece en app_config; en nombres aparece hash corto.

## Port actual (unity/BB_PC)
- Assets/BBPC/Runtime/RecoveredServiceClient.cs: CommonQuery() linea 100; cada metodo construye UnityWebRequest.Get/POST a mano (FetchBattlePass, ClaimBattlePassReward, SetFavorite, ReportOwnResult, ClaimTaskReward...), ETag via store, Content-Type application/json, ApplyCookie. No hay metodo generico.
- Rutas en Runtime: stage, role, shop, task, leaderboard, favorite, result, room/create, app_config, common/init, common/time/sync. NO existen battle/season, bossfight/*, activity/*, keepsake, worldboss, teamvs.
- Grep season/VsPanel/worldboss en Assets/BBPC/Runtime: solo RecoveredLocalAccountState (RecoveredDynamicConfigData.season="") y RecoveredNavigation (nombre SeasonPanel en lista). Sin logica de VS/season.

## Pendiente
- Request bodies de bossfight/info y create.
- Respuestas completas de keepsake/tasks, mailbox, activity/rewards.
- Entradas season_hotfix_bundle/collection_info/holiday de season 28.
- Detalle de WorldBoss/TeamVS (solo presencia de campos).
- Logs de LogShopown/HTTP_BB/LogUI y 7z de frida no revisados en profundidad.
