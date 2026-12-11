using System.Globalization;
using UnityEngine;

namespace BBPC.UnityRuntime
{
    // HintTagHelper (NMNH.Utility): PlayerPrefs.SetString("BM.HTH.HTM", JSON(HintTagModel)). Campos JsonProperty (dump.cs 6.0.6): csiv=ShowedIntroduceVideo,
    // csid=ShowedIntroduceDialog, lspt=latestShowPanelTs (Get/SetLatestShowPanelTs). Solo se lee/edita un campo numerico de primer nivel y se conserva el resto del JSON.
    public static class RecoveredHintTag
    {
        public const string Key = "BM.HTH.HTM";

        public static long GetLong(string field, long def = 0)
        {
            string j = PlayerPrefs.GetString(Key, ""); int vs, ve, cb; long v;
            return Find(j, field, out vs, out ve, out cb) && long.TryParse(j.Substring(vs, ve - vs), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : def;
        }

        public static void SetLong(string field, long value) { SetRaw(field, value.ToString(CultureInfo.InvariantCulture)); }

        // Listas de strings de primer nivel (p.ej. "gp_b_tids" = HintTagModel.newGamePadBundleTids, 0x38).
        public static System.Collections.Generic.List<string> GetStrings(string field)
        {
            var res = new System.Collections.Generic.List<string>(); string j = PlayerPrefs.GetString(Key, ""); int vs, ve, cb;
            if (!Find(j, field, out vs, out ve, out cb)) return res;
            string a = j.Substring(vs, ve - vs); if (a.Length < 2 || a[0] != '[') return res;
            for (int i = 1; i < a.Length; i++) if (a[i] == '"') { int e = StrEnd(a, i); if (e < 0) break; res.Add(a.Substring(i + 1, e - i - 1).Replace("\\\"", "\"").Replace("\\\\", "\\")); i = e; }
            return res;
        }

        public static void SetStrings(string field, System.Collections.Generic.IList<string> values)
        {
            var sb = new System.Text.StringBuilder("["); for (int i = 0; i < values.Count; i++) { if (i > 0) sb.Append(','); sb.Append('"').Append(values[i].Replace("\\", "\\\\").Replace("\"", "\\\"")).Append('"'); }
            SetRaw(field, sb.Append(']').ToString());
        }

        private static void SetRaw(string field, string num)
        {
            string j = PlayerPrefs.GetString(Key, ""); int vs, ve, cb;
            if (!Find(j, field, out vs, out ve, out cb) && cb < 0) { j = "{}"; Find(j, field, out vs, out ve, out cb); } // JSON ausente/invalido: modelo nuevo
            if (vs >= 0) j = j.Substring(0, vs) + num + j.Substring(ve);
            else { bool empty = j.Substring(j.IndexOf('{') + 1, cb - j.IndexOf('{') - 1).Trim().Length == 0; j = j.Substring(0, cb) + (empty ? "" : ",") + "\"" + field + "\":" + num + j.Substring(cb); }
            PlayerPrefs.SetString(Key, j); PlayerPrefs.Save();
        }

        // Busca la clave en el objeto raiz. Devuelve true si existe (vs..ve = valor). cb = indice de la '}' raiz (-1 si el JSON no es un objeto completo).
        private static bool Find(string j, string key, out int vs, out int ve, out int cb)
        {
            vs = ve = cb = -1; if (string.IsNullOrEmpty(j)) return false;
            int depth = 0; char prev = '\0'; int i = 0; for (; i < j.Length && j[i] != '{'; i++) { if (!char.IsWhiteSpace(j[i])) return false; }
            for (; i < j.Length; i++)
            {
                char c = j[i];
                if (c == '"')
                {
                    int e = StrEnd(j, i); if (e < 0) return false;
                    if (depth == 1 && (prev == '{' || prev == ','))
                    {
                        int k = e + 1; while (k < j.Length && char.IsWhiteSpace(j[k])) k++;
                        if (k < j.Length && j[k] == ':' && j.Substring(i + 1, e - i - 1) == key)
                        {
                            int s = k + 1; while (s < j.Length && char.IsWhiteSpace(j[s])) s++;
                            int d = 0, p = s; for (; p < j.Length; p++) { char q = j[p]; if (q == '"') { p = StrEnd(j, p); if (p < 0) return false; } else if (q == '{' || q == '[') d++; else if (q == '}' || q == ']') { if (d == 0) break; d--; } else if (q == ',' && d == 0) break; }
                            int t = p; while (t > s && char.IsWhiteSpace(j[t - 1])) t--;
                            vs = s; ve = t; // cb se completa al final solo si hace falta; aqui basta con el valor
                            cb = 0; return true;
                        }
                    }
                    i = e; prev = '"'; continue;
                }
                if (c == '{' || c == '[') depth++;
                else if (c == '}' || c == ']') { depth--; if (depth == 0) { cb = i; return false; } }
                if (!char.IsWhiteSpace(c)) prev = c;
            }
            return false;
        }

        private static int StrEnd(string j, int start) { for (int i = start + 1; i < j.Length; i++) { if (j[i] == '\\') i++; else if (j[i] == '"') return i; } return -1; }
    }
}
