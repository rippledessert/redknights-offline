using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using RKOffline;
// Feed offline-server replies through the game's own response classes (patched assembly)
string managed = args[0];
AssemblyLoadContext.Default.Resolving += (c, n) =>
{
    var p = Path.Combine(managed, n.Name + ".dll");
    return File.Exists(p) && n.Name != "mscorlib" && !n.Name.StartsWith("System") ? c.LoadFromAssemblyPath(p) : null;
};
var asm = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[1]));
Type[] types;
try
{
    types = asm.GetTypes();
}
catch (ReflectionTypeLoadException e)
{
    types = e.Types.Where(t => t != null).ToArray();
    Console.WriteLine("types not loadable here: " + e.LoaderExceptions.Select(x => x.Message).Distinct().Count());
}
// The client assigns this delegate in LRK.Awake; server grouping is enabled by default, so it returns the second key
{
    var al = types.FirstOrDefault(t => t.Name == "AnotherLRK") ??
             AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(managed, "Combat.dll")).GetType("AnotherLRK");
    var mem = al.GetField("ServerGroupKey", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
    mem.SetValue(null, Delegate.CreateDelegate(mem.FieldType, typeof(Stub).GetMethod("Pick")));
}
var gd = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(managed, "GameData.dll"));
var JO = gd.GetType("JSONObject");
var create = JO.GetMethods().Single(m => m.Name == "Create" && m.GetParameters().Length == 4 &&
                                         m.GetParameters()[0].ParameterType == typeof(string));
var baseT = types.Single(t => t.Name == "ResponseCommand");
var resTypes = types.Where(t => baseT.IsAssignableFrom(t) && !t.IsAbstract && t.GetConstructor(Type.EmptyTypes) != null).ToList();
Console.WriteLine("response classes: " + resTypes.Count);
var by = new Dictionary<string, Type>();
int ctor = 0;
foreach (var t in resTypes)
    try
    {
        var o = Activator.CreateInstance(t);
        var f = t.GetField("cmd") ??
                baseT.BaseType.GetField("cmd", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        by[(string)f.GetValue(o)] = t;
    }
    catch (Exception e)
    {
        ctor++;
        if (ctor <= 6)
            Console.WriteLine("ctor " + t.Name + ": " + (e.InnerException ?? e).GetType().Name + " " +
                              (e.InnerException ?? e).Message.Split('\n')[0]);
    }
Console.WriteLine("constructed " + by.Count + ", failed " + ctor);
string save = Path.GetTempFileName();
File.Delete(save);
Game g;
using (var r = new StreamReader(args[2])) g = new Game(new Data(r), save, 5);
string[] script = {
    "{\"cmd\":\"check_mac\"}",
    "{\"cmd\":\"aofei_login\"}",
    "{\"cmd\":\"get_patch_addr\"}",
    "{\"cmd\":\"get_server_list\"}",
    "{\"cmd\":\"select_server\"}",
    "{\"cmd\":\"get_user\"}",
    "{\"cmd\":\"update_user_nickname\",\"user_name\":\"VGVzdA==\",\"hero_class_key\":\"CH_H_Vashu\"}",
    "{\"cmd\":\"get_heroes\"}",
    "{\"cmd\":\"get_hero\"}",
    "{\"cmd\":\"get_pets\"}",
    "{\"cmd\":\"get_stage\"}",
    "{\"cmd\":\"get_inventory\"}",
    "{\"cmd\":\"get_my_profile\"}",
    "{\"cmd\":\"get_event_list\"}",
    "{\"cmd\":\"check_periodic\"}",
    "{\"cmd\":\"complete_tutorial\",\"key\":\"x\"}",
    "{\"cmd\":\"begin_stage\",\"stage_key\":\"Stage_01_01_E\",\"deck\":{\"hero\":\"CH_H_Vashu\",\"pets\":[\"CH_S_Golem\"]}}",
    "{\"cmd\":\"end_stage\",\"success\":true}"
};
void Feed(string req, bool quiet)
{
    var env = (Obj)Json.Read(g.Handle("{\"commands\":[" + req + "]}"));
    var one = (Obj)env.Arr("commands")[0];
    one["time"] = env.Num("time");
    string cmd = one.Str("cmd");
    if (!by.TryGetValue(cmd, out var t))
    {
        if (!quiet)
            Console.WriteLine("n/a  " + cmd + " (class not constructible outside Unity)");
        skipped++;
        return;
    }
    try
    {
        var o = Activator.CreateInstance(t);
        t.GetMethod("Deserialize", new[] { JO })
            .Invoke(o, new[] { create.Invoke(null, new object[] { Json.Write(one), -2, false, false }) });
        ok++;
        if (!quiet)
            Console.WriteLine("PASS " + cmd);
    }
    catch (Exception e)
    {
        var x = e.InnerException ?? e;
        string m =
            x.GetType().Name + ": " + x.Message.Split('\n')[0] + " @" + (x.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim();
        bool unity = x is System.Security.SecurityException || x is MissingMethodException || x is TypeInitializationException ||
                     x is InvalidProgramException || m.Contains("ECall");
        if (unity)
        {
            envf++;
        }
        else
        {
            bad++;
        }
        if (!quiet || !unity)
            Console.WriteLine((unity ? "env  " : "FAIL ") + cmd + " " + m);
    }
}
foreach (var s in script)
    Feed(s, false);
Console.WriteLine($"core: ok={ok} fail={bad} needs-unity={envf} skipped={skipped}");
ok = bad = envf = skipped = 0;
foreach (var c in by.Keys.ToList())
    Feed("{\"cmd\":\"" + c + "\"}", true);
Console.WriteLine($"every command, default request: ok={ok} fail={bad} needs-unity={envf} skipped={skipped}");
public static class Stub
{
    public static string Pick(string a, string b) { return b; }
}
partial class Program
{
    static int ok, bad, envf, skipped;
}
