using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEngine;

namespace BBPC.UnityRuntime
{
    // Diagnostic aid (no gameplay effect): one log file per song preparation/load.
    //   <persistent>/BBPC.Logs/songload/<key>-<yyyyMMdd_HHmmss>.log
    // Everything Unity logs between Begin() and End() goes in (messages, warnings, errors, exceptions with the first stack lines),
    // tagged with the current phase, plus a final "[BBPC.Song] ... ok=.. warnings=.. errors=.." line that also reaches Player.log.
    // Usage (RecoveredStageContent.Prepare): RecoveredSongLog.Begin(item.stage.Key); call Phase("...") from the existing phase callback;
    // call End(true, null) / End(false, errorText) where Prepare finishes or fails (also when cancelled: End(false, "cancelado")).
    public static class RecoveredSongLog
    {
        private static readonly object Gate = new object();
        private static StreamWriter writer; private static string current, phase = "-"; private static Stopwatch clock;
        private static int logs, warnings, errors;
        // Result of the last finished load (read by the test driver's `audit` command).
        public static readonly System.Collections.Generic.List<string> Samples = new System.Collections.Generic.List<string>(); // first warnings/errors of the current/last load
        public static bool LastOk; public static int LastWarnings, LastErrors; public static string LastError = "", LastKey = ""; public static long LastMs;

        public static void Begin(string key)
        {
            lock (Gate)
            {
                if (writer != null) EndLocked(false, "reemplazado por otra carga");
                try
                {
                    string dir = Path.Combine(Application.persistentDataPath, "BBPC.Logs", "songload"); Directory.CreateDirectory(dir);
                    string safe = System.Text.RegularExpressions.Regex.Replace(key ?? "song", "[^A-Za-z0-9_.-]", "_");
                    writer = new StreamWriter(Path.Combine(dir, safe + "-" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".log"), false, new UTF8Encoding(false)) { AutoFlush = true };
                }
                catch { writer = null; return; }
                Samples.Clear(); current = key; phase = "inicio"; clock = Stopwatch.StartNew(); logs = warnings = errors = 0;
                Line("== carga de " + key + " ==");
                Application.logMessageReceivedThreaded += OnLog;
            }
        }

        public static void Phase(string name)
        {
            lock (Gate) { if (writer == null) return; phase = name; Line("-- fase: " + name + " (" + clock.ElapsedMilliseconds + " ms)"); }
        }

        public static void End(bool ok, string error)
        {
            lock (Gate) EndLocked(ok, error);
        }

        private static void EndLocked(bool ok, string error)
        {
            if (writer == null) return;
            Application.logMessageReceivedThreaded -= OnLog;
            string summary = "[BBPC.Song] " + current + " ok=" + ok + " ms=" + clock.ElapsedMilliseconds + " logs=" + logs + " warnings=" + warnings + " errors=" + errors
                             + (string.IsNullOrEmpty(error) ? "" : " error=\"" + error + "\"");
            Line(summary);
            LastOk = ok; LastWarnings = warnings; LastErrors = errors; LastError = error ?? ""; LastKey = current; LastMs = clock.ElapsedMilliseconds;
            try { writer.Dispose(); } catch { }
            writer = null;
            UnityEngine.Debug.Log(summary);
        }

        private static void OnLog(string message, string stack, LogType type)
        {
            lock (Gate)
            {
                if (writer == null || message.StartsWith("[BBPC.Song]")) return;
                logs++; if (type == LogType.Warning) warnings++; else if (type != LogType.Log) errors++;
                if (type != LogType.Log && Samples.Count < 6) Samples.Add("[" + type + "] " + (message.Length > 220 ? message.Substring(0, 220) : message));
                Line("[" + type + "] " + message);
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                {
                    int shown = 0; foreach (var l in (stack ?? "").Split('\n')) { if (l.Length == 0) continue; Line("    " + l.Trim()); if (++shown >= 6) break; }
                }
            }
        }

        private static void Line(string text)
        {
            try { writer.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff") + " [" + phase + "] " + text); } catch { }
        }
    }
}
