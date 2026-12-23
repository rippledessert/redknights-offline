using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Mono.Cecil;
// Lists every UnityEngine reference of the game that the Mac player's UnityEngine.dll does not have
var mac = ModuleDefinition.ReadModule(args[1]);
var seen = new SortedDictionary<string, int>();
foreach (var f in Directory.GetFiles(args[0], "*.dll").Concat(args.Skip(2)))
{
    if (Path.GetFileName(f) == "UnityEngine.dll")
        continue;
    ModuleDefinition m;
    try
    {
        m = ModuleDefinition.ReadModule(f);
    }
    catch
    {
        Console.WriteLine("skip " + f);
        continue;
    }
    void Add(string s)
    {
        s = m.Name + "  " + s;
        seen[s] = seen.TryGetValue(s, out var n) ? n + 1 : 1;
    }
    foreach (var t in m.GetTypeReferences())
        if (t.Scope.Name.StartsWith("UnityEngine") && !t.Scope.Name.Contains(".UI") && !t.Scope.Name.Contains("Networking"))
            if (mac.GetType(t.FullName) == null)
                Add("TYPE " + t.FullName);
    foreach (var r in m.GetMemberReferences())
    {
        var d = r.DeclaringType.GetElementType();
        if (d.Scope.Name != "UnityEngine" && d.Scope.Name != "UnityEngine.dll")
            continue;
        var t = mac.GetType(d.FullName);
        if (t == null)
            continue;
        if (r is FieldReference fr)
        {
            if (!t.Fields.Any(x => x.Name == fr.Name))
                Add("FIELD " + r.FullName);
        }
        else if (r is MethodReference mr)
        {
            bool ok = false;
            for (var c = t; c != null && !ok; c = c.BaseType == null ? null : mac.GetType(c.BaseType.GetElementType().FullName))
                ok = c.Methods.Any(
                    x => x.Name == mr.Name && x.Parameters.Count == mr.Parameters.Count &&
                         x.Parameters.Zip(mr.Parameters).All(p => p.First.ParameterType.Name == p.Second.ParameterType.Name));
            if (!ok)
                Add("METHOD " + r.FullName);
        }
    }
}
foreach (var k in seen)
    Console.WriteLine(k.Key);
