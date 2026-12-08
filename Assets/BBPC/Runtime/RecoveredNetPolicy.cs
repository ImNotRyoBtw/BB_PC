using System;
using UnityEngine;

namespace BBPC.UnityRuntime
{
    // Politica de red (auditoria 7-dic). Build normal (sin -bbpc-driver): las acciones que PULSA el usuario y cuyo body esta verificado con una respuesta real grabada
    // (Adventure result/report, Holiday activity/reward, Trial report) se envian de verdad; las NO verificadas (guild create/join, VS battle/report, duelo, summon accept) siguen en dry-run con log.
    // Bajo -bbpc-driver (pruebas) TODO es dry-run salvo flag explicita en Development Build (BBPC_ADV_REAL, BBPC_HOLIDAY_REAL, BBPC_TRIAL_REAL, BBPC_VS_REAL, BBPC_GUILD_ROOMS_REAL...).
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
