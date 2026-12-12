using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;

namespace BBPC.UnityRuntime
{
    // Parser JSON propio para los POCO de source.json (campos publicos; string/int/float/bool/ushort, arrays y clases).
    // DataContractJsonSerializer en Mono cuesta ~1,6 s/MB; este recorre la cadena una vez. Valido en hilos secundarios (solo reflexion, sin API de Unity).
    // Mismo resultado que DataContractJsonSerializer para estos tipos: campos ausentes = default, desconocidos ignorados, null = null.
    internal static class RecoveredFastJson
    {
        private sealed class TypeInfo { public Dictionary<string, FieldInfo> fields; }
        private static readonly Dictionary<Type, TypeInfo> infos = new Dictionary<Type, TypeInfo>();
        private static TypeInfo Info(Type t)
        {
            lock (infos)
            {
                TypeInfo ti; if (infos.TryGetValue(t, out ti)) return ti;
                ti = new TypeInfo { fields = new Dictionary<string, FieldInfo>() };
                foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.Instance)) ti.fields[f.Name] = f;
                infos[t] = ti; return ti;
            }
        }
        public static T Read<T>(string json) { int p = 0; return (T)Value(json, ref p, typeof(T)); }
        private static void Ws(string s, ref int p) { while (p < s.Length) { char c = s[p]; if (c == ' ' || c == '\n' || c == '\r' || c == '\t') p++; else break; } }
        private static Exception Err(string s, int p, string m) { return new FormatException("Invalid JSON at " + p + ": " + m); }
        private static object Value(string s, ref int p, Type t)
        {
            Ws(s, ref p); if (p >= s.Length) throw Err(s, p, "eof");
            char c = s[p];
            // DataContractJsonSerializer (Mono): null a un tipo valor (campo o elemento de array numerico) es error, no 0.
            if (c == 'n') { if (t.IsValueType) throw Err(s, p, "ValueType " + t.Name + " cannot be null"); Lit(s, ref p, "null"); return null; }
            if (t == typeof(string)) { if (c != '"') throw Err(s, p, "string expected"); return Str(s, ref p); }
            if (t == typeof(bool)) { if (c == 't') { Lit(s, ref p, "true"); return true; } Lit(s, ref p, "false"); return false; }
            if (t.IsArray)
            {
                if (c != '[') throw Err(s, p, "array expected"); p++;
                Type e = t.GetElementType();
                if (e == typeof(float)) { var l = new List<float>(); Ws(s, ref p); if (s[p] == ']') { p++; return l.ToArray(); } while (true) { l.Add(Single(s, ref p)); Ws(s, ref p); if (s[p] == ',') { p++; continue; } if (s[p] == ']') { p++; return l.ToArray(); } throw Err(s, p, "array"); } }
                if (e == typeof(int)) { var l = new List<int>(); Ws(s, ref p); if (s[p] == ']') { p++; return l.ToArray(); } while (true) { l.Add((int)Num(s, ref p, typeof(int))); Ws(s, ref p); if (s[p] == ',') { p++; continue; } if (s[p] == ']') { p++; return l.ToArray(); } throw Err(s, p, "array"); } }
                if (e == typeof(ushort)) { var l = new List<ushort>(); Ws(s, ref p); if (s[p] == ']') { p++; return l.ToArray(); } while (true) { l.Add((ushort)Num(s, ref p, typeof(ushort))); Ws(s, ref p); if (s[p] == ',') { p++; continue; } if (s[p] == ']') { p++; return l.ToArray(); } throw Err(s, p, "array"); } }
                var items = new ArrayList(); Ws(s, ref p);
                if (s[p] == ']') p++;
                else while (true) { items.Add(Value(s, ref p, e)); Ws(s, ref p); if (s[p] == ',') { p++; continue; } if (s[p] == ']') { p++; break; } throw Err(s, p, "array"); }
                var arr = Array.CreateInstance(e, items.Count); for (int i = 0; i < items.Count; i++) arr.SetValue(items[i], i); return arr;
            }
            if (t == typeof(float)) return Single(s, ref p);
            if (t.IsPrimitive) return Num(s, ref p, t);
            if (c != '{') throw Err(s, p, "object expected");
            // DCJS no ejecuta constructores ni inicializadores de campo.
            p++; var obj = FormatterServices.GetUninitializedObject(t); var fields = Info(t).fields; Ws(s, ref p);
            if (s[p] == '}') { p++; return obj; }
            while (true)
            {
                Ws(s, ref p); if (s[p] != '"') throw Err(s, p, "key"); string key = Str(s, ref p); Ws(s, ref p); if (s[p] != ':') throw Err(s, p, ":"); p++;
                FieldInfo f; if (fields.TryGetValue(key, out f)) f.SetValue(obj, Value(s, ref p, f.FieldType)); else Skip(s, ref p);
                Ws(s, ref p); if (s[p] == ',') { p++; continue; } if (s[p] == '}') { p++; return obj; } throw Err(s, p, "object");
            }
        }
        private static void Lit(string s, ref int p, string lit) { if (string.CompareOrdinal(s, p, lit, 0, lit.Length) != 0) throw Err(s, p, lit); p += lit.Length; }
        private static int NumEnd(string s, int p) { int q = p; while (q < s.Length) { char c = s[q]; if ((c >= '0' && c <= '9') || c == '-' || c == '+' || c == '.' || c == 'e' || c == 'E') q++; else break; } return q; }
        private static float Single(string s, ref int p)
        {
            Ws(s, ref p); int q = NumEnd(s, p); if (q == p) throw Err(s, p, "number");
            // entero corto sin signo/decimal: ruta rapida sin Parse
            if (q - p <= 7) { int i = p; bool neg = false; if (s[i] == '-') { neg = true; i++; } int v = 0; bool simple = i < q; for (; i < q; i++) { char c = s[i]; if (c < '0' || c > '9') { simple = false; break; } v = v * 10 + (c - '0'); } if (simple) { p = q; return neg ? -(float)v : (float)v; } }
            float r = float.Parse(s.Substring(p, q - p), NumberStyles.Float, CultureInfo.InvariantCulture); p = q; return r;
        }
        private static object Num(string s, ref int p, Type t)
        {
            Ws(s, ref p); int q = NumEnd(s, p); if (q == p) throw Err(s, p, "number"); string tok = s.Substring(p, q - p); p = q;
            if (t == typeof(int)) return (int)IntTok(tok, int.MinValue, int.MaxValue);
            if (t == typeof(ushort)) return (ushort)IntTok(tok, 0, ushort.MaxValue);
            if (t == typeof(long)) return long.Parse(tok, NumberStyles.Integer, CultureInfo.InvariantCulture);
            if (t == typeof(double)) return double.Parse(tok, NumberStyles.Float, CultureInfo.InvariantCulture);
            if (t == typeof(byte)) return byte.Parse(tok, NumberStyles.Integer, CultureInfo.InvariantCulture);
            throw new FormatException("Unsupported JSON number type " + t.Name);
        }
        // Como DCJS: "2.0" o "1e2" valen si son enteros exactos; "1.5" o fuera de rango es error.
        private static long IntTok(string tok, long min, long max)
        {
            long v;
            if (!long.TryParse(tok, NumberStyles.Integer, CultureInfo.InvariantCulture, out v))
            {
                decimal d; if (!decimal.TryParse(tok, NumberStyles.Float, CultureInfo.InvariantCulture, out d) || d != decimal.Truncate(d) || d < min || d > max) throw new FormatException("The value '" + tok + "' cannot be parsed as an integer");
                v = (long)d;
            }
            if (v < min || v > max) throw new FormatException("The value '" + tok + "' is out of range");
            return v;
        }
        private static string Str(string s, ref int p)
        {
            int start = ++p; int q = start;
            while (q < s.Length && s[q] != '"' && s[q] != '\\') q++;
            if (q >= s.Length) throw Err(s, p, "unterminated string");
            if (s[q] == '"') { p = q + 1; return s.Substring(start, q - start); }
            var sb = new StringBuilder(); sb.Append(s, start, q - start);
            while (true)
            {
                if (q >= s.Length) throw Err(s, q, "unterminated string");
                char c = s[q++];
                if (c == '"') break;
                if (c != '\\') { sb.Append(c); continue; }
                if (q >= s.Length) throw Err(s, q, "unterminated escape");
                char e = s[q++];
                switch (e) { case 'n': sb.Append('\n'); break; case 't': sb.Append('\t'); break; case 'r': sb.Append('\r'); break; case 'b': sb.Append('\b'); break; case 'f': sb.Append('\f'); break;
                    case 'u': if (q + 4 > s.Length) throw Err(s, q, "truncated unicode escape"); sb.Append((char)int.Parse(s.Substring(q, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture)); q += 4; break;
                    default: sb.Append(e); break; }
            }
            p = q; return sb.ToString();
        }
        private static void Skip(string s, ref int p)
        {
            Ws(s, ref p); char c = s[p];
            if (c == '"') { Str(s, ref p); return; }
            if (c == '{' || c == '[')
            {
                int depth = 0;
                while (p < s.Length) { c = s[p]; if (c == '"') { Str(s, ref p); continue; } if (c == '{' || c == '[') depth++; else if (c == '}' || c == ']') { depth--; if (depth == 0) { p++; return; } } p++; }
                throw Err(s, p, "skip");
            }
            while (p < s.Length && s[p] != ',' && s[p] != '}' && s[p] != ']') p++;
        }
        // Comparacion profunda por reflexion (diagnostico BBPC_JSONCHECK=1): devuelve la ruta de la primera diferencia o null si son identicos; cuenta nodos comparados.
        public static string Diff(object a, object b, string path, ref int count)
        {
            count++;
            if (a == null || b == null) return a == b ? null : path + " (null)";
            Type t = a.GetType(); if (t != b.GetType()) return path + " (tipo)";
            if (t.IsArray)
            {
                var x = (Array)a; var y = (Array)b; if (x.Length != y.Length) return path + " (len " + x.Length + " vs " + y.Length + ")";
                if (t.GetElementType().IsPrimitive) { for (int i = 0; i < x.Length; i++) if (!x.GetValue(i).Equals(y.GetValue(i))) return path + "[" + i + "] " + x.GetValue(i) + " vs " + y.GetValue(i); count += x.Length; return null; }
                for (int i = 0; i < x.Length; i++) { var d = Diff(x.GetValue(i), y.GetValue(i), path + "[" + i + "]", ref count); if (d != null) return d; }
                return null;
            }
            if (t == typeof(string) || t.IsPrimitive) return a.Equals(b) ? null : path + " " + a + " vs " + b;
            foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.Instance)) { var d = Diff(f.GetValue(a), f.GetValue(b), path + "." + f.Name, ref count); if (d != null) return d; }
            return null;
        }
    }
}
