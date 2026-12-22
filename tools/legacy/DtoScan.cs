using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Text; using System.Runtime.Serialization.Json; using System.Reflection;
using Mono.Cecil; using Mono.Cecil.Cil;
static class P
{
    // Tipos T que llegan a un sumidero generico (DataContractJsonSerializer / JsonUtility), propagando por metodos genericos propios.
    static int Main(string[] a)
    {
        string dir = a[0]; AppDomain.CurrentDomain.AssemblyResolve += (s, e) => { var f = Path.Combine(dir, new AssemblyName(e.Name).Name + ".dll"); return File.Exists(f) ? Assembly.LoadFrom(f) : null; };
        return Run(dir, a[1]);
    }
    static IEnumerable<TypeDefinition> All(IEnumerable<TypeDefinition> t) { foreach (var x in t) { yield return x; foreach (var y in All(x.NestedTypes)) yield return y; } }
    static int Run(string dir, string dll)
    {
        var rs = new DefaultAssemblyResolver(); rs.AddSearchDirectory(dir); var m = ModuleDefinition.ReadModule(dll, new ReaderParameters { AssemblyResolver = rs });
        var sinks = new Dictionary<string, HashSet<string>> { { "DCJS", new HashSet<string>() }, { "JU", new HashSet<string>() } }; var roots = new Dictionary<string, Dictionary<string, TypeReference>> { { "DCJS", new Dictionary<string, TypeReference>() }, { "JU", new Dictionary<string, TypeReference>() } };
        var where = new Dictionary<string, HashSet<string>>(); var types = All(m.Types).ToList(); var unk = new HashSet<string>();
        for (bool more = true; more;)
        {
            more = false;
            foreach (var t in types) foreach (var md in t.Methods) if (md.HasBody)
            {
                var ins = md.Body.Instructions;
                for (int i = 0; i < ins.Count; i++)
                {
                    var mr = ins[i].Operand as MethodReference; if (mr == null) continue; var found = new List<KeyValuePair<string, TypeReference>>();
                    if (mr.DeclaringType.Name == "DataContractJsonSerializer" && mr.Name == ".ctor") { for (int j = i - 1; j >= 0 && j > i - 14; j--) if (ins[j].OpCode == OpCodes.Ldtoken && ins[j].Operand is TypeReference) { found.Add(new KeyValuePair<string, TypeReference>("DCJS", (TypeReference)ins[j].Operand)); break; } if (found.Count == 0) unk.Add(md.FullName); }
                    if (mr.DeclaringType.Name == "JsonUtility") { var g0 = mr as GenericInstanceMethod; if (g0 != null) found.Add(new KeyValuePair<string, TypeReference>("JU", g0.GenericArguments[0])); else { for (int j = i - 1; j >= 0 && j > i - 6; j--) { var nn = ins[j].Operand as MethodReference; if (ins[j].OpCode == OpCodes.Newobj && nn != null) { found.Add(new KeyValuePair<string, TypeReference>("JU", nn.DeclaringType)); break; } var fr = ins[j].Operand as FieldReference; if (fr != null) { found.Add(new KeyValuePair<string, TypeReference>("JU", fr.FieldType)); break; } var vl = Loc(ins[j], md); if (vl != null) { found.Add(new KeyValuePair<string, TypeReference>("JU", vl)); break; } } } }
                    var g = mr as GenericInstanceMethod; if (g != null) foreach (var k in sinks.Keys.ToList()) for (int p = 0; p < g.GenericArguments.Count; p++) if (sinks[k].Contains(g.ElementMethod.FullName + "#" + p)) found.Add(new KeyValuePair<string, TypeReference>(k, g.GenericArguments[p]));
                    var dg = mr.DeclaringType as GenericInstanceType; if (dg != null) foreach (var k in sinks.Keys.ToList()) for (int p = 0; p < dg.GenericArguments.Count; p++) if (sinks[k].Contains("T:" + dg.ElementType.FullName + "#" + p)) found.Add(new KeyValuePair<string, TypeReference>(k, dg.GenericArguments[p]));
                    foreach (var f in found)
                    {
                        foreach (var gp in Gps(f.Value)) more |= sinks[f.Key].Add((gp.Type == GenericParameterType.Method ? md.FullName : "T:" + t.FullName) + "#" + gp.Position);
                        if (!f.Value.ContainsGenericParameter) { roots[f.Key][f.Value.FullName] = f.Value; HashSet<string> w; if (!where.TryGetValue(f.Key + f.Value.FullName, out w)) where[f.Key + f.Value.FullName] = w = new HashSet<string>(); w.Add(t.FullName.Replace("BBPC.UnityRuntime.", "").Split('/')[0]); }
                        // Envoltorio generico (RecoveredReadEnvelope<T>): T llega via los argumentos concretos del metodo generico; ademas el propio envoltorio es raiz.
                        var gi = f.Value as GenericInstanceType; if (gi != null) roots[f.Key][gi.ElementType.FullName] = gi.ElementType;
                    }
                }
            }
        }
        var reach = new Dictionary<string, Dictionary<string, string>>();
        foreach (var k in roots.Keys) { var d = reach[k] = new Dictionary<string, string>(); foreach (var r in roots[k]) Walk(r.Value, r.Key, d, m); }
        // Campos serializados por Unity: MonoBehaviour/ScriptableObject con tipos propios publicos o [SerializeField]
        var unity = new Dictionary<string, string>(); foreach (var t in types) if (Behaviour(t)) foreach (var f in t.Fields) if (!f.IsStatic && !f.IsNotSerialized && (f.IsPublic || f.CustomAttributes.Any(c => c.AttributeType.Name == "SerializeField"))) Walk(f.FieldType, t.FullName + "." + f.Name, unity, m);
        foreach (var u in unk) Console.WriteLine("DCJS con tipo variable: " + u); foreach (var sk in sinks["DCJS"].OrderBy(x => x)) Console.WriteLine("generico DCJS: " + sk.Replace("BBPC.UnityRuntime.", ""));
        Console.WriteLine("raices DCJS=" + roots["DCJS"].Count + " JsonUtility=" + roots["JU"].Count + " alcanzados DCJS=" + reach["DCJS"].Count);
        var asm = Assembly.LoadFrom(dll); int bad = 0, n = 0;
        foreach (var kv in reach["DCJS"].OrderBy(x => x.Key))
        {
            var td = types.FirstOrDefault(x => x.FullName == kv.Key); if (td == null || !td.IsSerializable || td.IsEnum) continue; n++;
            string test = "?"; var rt = asm.GetType(kv.Key.Replace('/', '+'));
            if (td.HasGenericParameters) test = "generico";
            else { try { using (var s = new MemoryStream(Encoding.UTF8.GetBytes("{}"))) new DataContractJsonSerializer(rt, new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true }).ReadObject(s); test = "lee {}"; } catch (Exception e) { var b = e.InnerException ?? e; test = "FALLA " + b.GetType().Name + ": " + b.Message.Split('\n')[0]; bad++; } }
            bool ju = reach["JU"].ContainsKey(kv.Key), un = unity.ContainsKey(kv.Key); HashSet<string> w; where.TryGetValue("DCJS" + kv.Value, out w);
            Console.WriteLine(kv.Key.Replace("BBPC.UnityRuntime.", "") + " | raiz " + kv.Value.Replace("BBPC.UnityRuntime.", "") + " en " + (w == null ? "?" : string.Join(",", w)) + " | JsonUtility=" + ju + (un ? " Unity=" + unity[kv.Key] : "") + " | " + (test.Length > 130 ? test.Substring(0, 130) : test));
        }
        Console.WriteLine("[Serializable] leidos con DCJS: " + n + ", fallan con {}: " + bad); return 0;
    }
    static TypeReference Loc(Instruction i, MethodDefinition md) { var v = md.Body.Variables; switch (i.OpCode.Code) { case Code.Ldloc_0: return v[0].VariableType; case Code.Ldloc_1: return v[1].VariableType; case Code.Ldloc_2: return v[2].VariableType; case Code.Ldloc_3: return v[3].VariableType; case Code.Ldloc_S: case Code.Ldloc: return ((VariableDefinition)i.Operand).VariableType; case Code.Ldarg_0: return md.IsStatic ? md.Parameters[0].ParameterType : md.DeclaringType; case Code.Ldarg_1: return md.Parameters[md.IsStatic ? 1 : 0].ParameterType; } return null; }
    static IEnumerable<GenericParameter> Gps(TypeReference t) { var g = t as GenericParameter; if (g != null) { yield return g; yield break; } var gi = t as GenericInstanceType; if (gi != null) foreach (var x in gi.GenericArguments) foreach (var y in Gps(x)) yield return y; var ts = t as TypeSpecification; if (ts != null && gi == null) foreach (var y in Gps(ts.ElementType)) yield return y; }
    static bool Behaviour(TypeDefinition t) { for (int i = 0; i < 6 && t != null && t.BaseType != null; i++) { var n = t.BaseType.Name; if (n == "MonoBehaviour" || n == "ScriptableObject") return true; try { t = t.BaseType.Resolve(); } catch { return false; } } return false; }
    static void Walk(TypeReference t, string root, Dictionary<string, string> d, ModuleDefinition m)
    {
        if (t == null || t is GenericParameter) return; var gi = t as GenericInstanceType; if (gi != null) { foreach (var x in gi.GenericArguments) Walk(x, root, d, m); Walk(gi.ElementType, root, d, m); return; } var ts = t as TypeSpecification; if (ts != null) { Walk(ts.ElementType, root, d, m); return; }
        if (t.Scope != (IMetadataScope)m && t.Scope.Name != m.Name) return; if (d.ContainsKey(t.FullName)) return; var td = t.Resolve(); if (td == null) return; d[t.FullName] = root; if (td.IsEnum) return;
        foreach (var f in td.Fields) if (!f.IsStatic) Walk(f.FieldType, root, d, m); foreach (var p in td.Properties) Walk(p.PropertyType, root, d, m); if (td.BaseType != null) Walk(td.BaseType, root, d, m);
    }
}
