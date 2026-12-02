# Batalla sala privada (2J): WS + UDP (explorador 2-dic)
Fuente: uploads\logs_frida_v2\LOG_NET_v2.txt (sala JKNTDC). Scripts: udp_dec.py, ws_keys.py (esta carpeta).

## WS
- 1036 IN RoomUpdate room{id,battle_id,utoken:"JKNTDC_1",stage_type,rank,players[],decors[]}; RoomUserStatus (dump.cs:35161) Preparing=1 Ready=2 Editing=3. 1036 OUT {battle_id,status} (L567..736).
- 1040 OUT RoomHostStart {battle_id,status:0,udp_info:{ip:[5 pings]}} (L744). 1040 IN: players(latency_type), stage_info, play_type:2, event_detail.udp_server{host,ip,port:5566}, ping_config{interval:1000,high_latency_threshold:100,other_high_latency_threshold:3000}, switches[], pk_phases_v2[] (L745).
- Tras 1040 abre UDP (L783). 1150 OUT (749). 1041 OUT loading_progress 5..100 / IN (761..945).
- 1042 IN GameWillStart {start_ts, is_centralized:true} (L964). 1160 OUT PlayerEnterPlayRoom {battle_id,extra{sync_time},status:0} / IN (1010/1015).
- Partida solo UDP. 1130 OUT GameResultReport result{client_id,sid,aid,progress,score,full_score,interrupt_score,perfect,great,good,miss,pass_note_count,total_note_count,total_combo_count,bf,play_type:2,battle{}} (L18339).
- 1131 IN GameResult (rival_score, rival_perfect, rival_auid, rival_rank_info, result, result_status, battle_bfs, pk_results[], season_id) (L18429). Luego 1132 OUT, 939 IN, 1170, 958/959, 1180.
- v4: 1210 TransferToSimulation IN (L27053) sin analizar.

## UDP (protobuf, NMNH.UDP.ProtobufConvert; Ghidra OnlineVSUDPClient.c:726)
- UDPPacket (dump.cs:170797): 1 abs_id, 2 token(utoken), 3 auid, 4 type, 5 ts(ms servidor), 6 parameter, 7 stats, 8 battle_messages, 9 send_delay, 10 player_id, 11 record_message, 12 coin_sync_message, 13 global_messages, 14 net_message.
- UDPPacketType (dump.cs:35750): 0 KEEP_ALIVE,1 HIT_ACTIONS,2 PING,3 SCORE_SYNC,4 COIN_SYNC,5 GLOBAL_MESSAGE_SYNC,6 NET_INFO.
- Ritmo: HIT_ACTIONS ~27/s OUT; NET_INFO ~4/s; KEEP_ALIVE ~2/s; paquetes crudos 64 B ~3/s sin identificar.
- BattleMessage (dump.cs:171245) 1 id,2 actions,3 events,4 syncs. HitAction (dump.cs:171431) 1 type,2 key,3 ts,4 ts_hit_offset,5 hit_check_point,6 hit_result,7 score,8 role_index,9 combo,10 note_type,11 phase_score.
- Ghidra: _global\OnlineVSUDPClient.c (Connect:436, SendKeepAlivePacket:653, Send:726, ReceiveMessage:1036, StartKeepAlivePacketSendTimer:1093), OnlineVSPlayRoomUDPManager.c, NMNH\UDP\UDPPacket.c, BaseUDPEventCenter.c, OnlineVSGameManager.c, VersusBattle\OnlineVSPlayerResultManager.c. AbsPlayRoomUDPManager<T> dump.cs:40924 (sin .c: intervalo timer no verificado).

## Sin verificar
Intervalo de HIT_ACTIONS, paquetes 64 B, status 3 de 1036, origen exacto de udp_info.
