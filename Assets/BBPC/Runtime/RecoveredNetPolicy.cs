using System;
using UnityEngine;

namespace BBPC.UnityRuntime
{
    // Politica de red (auditoria 7-dic). Build normal (sin -bbpc-driver): las acciones que PULSA el usuario y cuyo body esta verificado con una respuesta real grabada
    // (Adventure result/report, Holiday activity/reward, Trial report) se envian de verdad; las NO verificadas (guild create/join, VS battle/report, duelo, summon accept) siguen en dry-run con log.
    // Bajo -bbpc-driver (pruebas) TODO es dry-run salvo flag explicita en Development Build (BBPC_ADV_REAL, BBPC_HOLIDAY_REAL, BBPC_TRIAL_REAL, BBPC_VS_REAL, BBPC_GUILD_ROOMS_REAL...).
    // Envios REALES verificados (build normal; con -bbpc-driver dry-run salvo BBPC_<X>_REAL en Dev): Adventure report (BBPC_ADV_REAL), Holiday reward (BBPC_HOLIDAY_REAL), Trial report (BBPC_TRIAL_REAL),
    // y acciones sociales de usuario con amigos reales (BBPC_SOCIAL_REAL): WS 952 FriendInviteReply y friend/process reply=1 al aceptar una solicitud 943 (FriendRelationApplyDialog) (aceptar/rechazar invitacion; sin ello las salas con amigos no funcionan), WS 954 PrivateEmoticon (emoji a un amigo)
    // y WS 3020 SendEmoticon (emoji dentro de la sala privada). Bodies identicos a los logs reales (LOG_NET_v2); solo se envian por clic del usuario.
    // 12-dic: TeamVS match/quit (RecoveredTeamVsMatch) = SIEMPRE dry-run con la respuesta grabada (Sim/teamvs_match.json): matchmaking real une a 5 personas; sin flag real ni entrada verificada. El cancelar usa WS 1034, no teamvs/quit (Ghidra + V4_2 #2649).
    // 12-dic (BossFight, V4_2): WS 1032 RoomHostMatch / 1034 RoomMatchCancel / 1000 PlayerGameLocationChange (bodies identicos a #1160/#2523/#1167) y POST battle/reward type 4 (#2478, resp. #2486) = SendVerified: REALES en build normal
    // por clic (la recompensa, al volver a la sala), dry-run bajo -bbpc-driver salvo BBPC_BOSS_MATCH_REAL / BBPC_BOSS_REWARD_REAL en Dev. Riesgo conocido: un 1032 real puede emparejar con 2 jugadores reales y la partida (IN 1040) no esta portada. 12-dic coordinador: 1032/1034/1000 de BossFight pasan a SendUnverified (dry-run por defecto) hasta portar la partida.
    // 12-dic (Clan): POST battle/godslaying/quit (V4:1526, body {client_id,season_id,room_id,is_invite:false}) = SendUnverified: dry-run con log; real solo con BBPC_GODSLAYING_REAL=1 en Dev. godslaying/create y join siguen en dry-run (RecoveredGuildRooms).
    public static class RecoveredNetPolicy
    {
        private static int driver = -1;
        public static bool Driver { get { if (driver < 0) driver = RecoveredTestDriver.FolderFromArgs() != null ? 1 : 0; return driver == 1; } }
        private static bool Flag(string name) { return Debug.isDebugBuild && Environment.GetEnvironmentVariable(name) == "1"; }
        // Accion de usuario con body verificado: real en build normal; con driver solo con flag Dev.
        public static bool SendVerified(string devFlag) { return Driver ? Flag(devFlag) : true; }
        // Accion sin verificar: nunca real salvo flag explicita en Dev (y fuera del driver o con el).
        public static bool SendUnverified(string devFlag) { return Flag(devFlag); }
    }
}
