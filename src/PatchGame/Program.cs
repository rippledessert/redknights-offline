using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;
// Usage: patcher <Managed dir> <RKOffline.dll> <output Assembly-CSharp.dll>
var res = new DefaultAssemblyResolver();
res.AddSearchDirectory(args[0]);
var asm = AssemblyDefinition.ReadAssembly(Path.Combine(args[0], "Assembly-CSharp.dll"),
                                          new ReaderParameters { AssemblyResolver = res });
var m = asm.MainModule;
var srv = AssemblyDefinition.ReadAssembly(args[1], new ReaderParameters { AssemblyResolver = res })
              .MainModule.GetType("RKOffline.Boot");
TypeDefinition T(string n) => m.GetType(n) ?? throw new Exception("type not found: " + n);
MethodDefinition M(TypeDefinition t, string n, int argc) => t.Methods.Single(x => x.Name == n && x.Parameters.Count == argc);
var unity = m.AssemblyReferences.Single(a => a.Name == "UnityEngine");
var app = res.Resolve(unity).MainModule.GetType("UnityEngine.Application");

// 1. Start the in-process server before anything else in LRK.Awake
{
    var b = M(T("LRK"), "Awake", 0).Body;
    var il = b.GetILProcessor();
    var f = b.Instructions[0];
    il.InsertBefore(f, il.Create(OpCodes.Call, m.ImportReference(app.Methods.Single(x => x.Name == "get_persistentDataPath"))));
    il.InsertBefore(f, il.Create(OpCodes.Call, m.ImportReference(srv.Methods.Single(x => x.Name == "Start"))));
}
// 2. Server list always comes from the local endpoint
{
    var b = M(T("ServerListMgr"), "Init", 2).Body;
    var il = b.GetILProcessor();
    var f = b.Instructions[0];
    il.InsertBefore(f, il.Create(OpCodes.Ldsfld, m.ImportReference(srv.Fields.Single(x => x.Name == "ListUrl"))));
    il.InsertBefore(f, il.Create(OpCodes.Starg_S, b.Method.Parameters[0]));
}
// 3. Airplane mode must not be treated as an error: report "local network" everywhere
int reach = 0;
foreach (var t in m.GetTypes())
    foreach (var x in t.Methods.Where(x => x.HasBody))
        foreach (var i in x.Body.Instructions)
            if (i.OpCode == OpCodes.Call && i.Operand is MethodReference r && r.Name == "get_internetReachability")
            {
                i.OpCode = OpCodes.Ldc_I4_2;
                i.Operand = null;
                reach++;
            }
// 4. Store login is replaced with a local account
{
    var lr = T("JoyLoginResult");
    var iface = T("JoySDKInterface");
    var h = iface.Fields.Single(x => x.Name == "OnLoginSuc");
    var md = M(T("SDKInterfaceAndroid"), "Login", 0);
    var b = md.Body = new MethodBody(md);
    var il = b.GetILProcessor();
    var v = new VariableDefinition(lr);
    b.Variables.Add(v);
    b.InitLocals = true;
    var end = il.Create(OpCodes.Ret);
    il.Emit(OpCodes.Ldarg_0);
    il.Emit(OpCodes.Ldfld, h);
    il.Emit(OpCodes.Brfalse, end);
    il.Emit(OpCodes.Newobj, lr.Methods.Single(x => x.IsConstructor && !x.IsStatic));
    il.Emit(OpCodes.Stloc, v);
    il.Emit(OpCodes.Ldloc, v);
    il.Emit(OpCodes.Ldc_I4_1);
    il.Emit(OpCodes.Callvirt, M(lr, "set_isSuc", 1));
    foreach (var p in new[] { "userID", "sdkUserID", "username", "sdkUsername", "token" })
    {
        il.Emit(OpCodes.Ldloc, v);
        il.Emit(OpCodes.Ldstr, "offline_1");
        il.Emit(OpCodes.Callvirt, M(lr, "set_" + p, 1));
    }
    il.Emit(OpCodes.Ldarg_0);
    il.Emit(OpCodes.Ldfld, h);
    il.Emit(OpCodes.Ldloc, v);
    il.Emit(OpCodes.Callvirt, h.FieldType.Resolve().Methods.Single(x => x.Name == "Invoke"));
    il.Append(end);
}
// 5. All resources ship inside the APK, so the online update check is a no-op that reports "ready"
{
    var u = T("LRK").NestedTypes.Single(x => x.Name == "Updater");
    var b = M(u, "Check", 1).Body;
    var il = b.GetILProcessor();
    var f = b.Instructions[0];
    il.InsertBefore(f, il.Create(OpCodes.Ldc_I4_1));
    il.InsertBefore(f, il.Create(OpCodes.Stsfld, u.Fields.Single(x => x.Name == "bReady")));
    il.InsertBefore(f, il.Create(OpCodes.Ret));
}
// 6. Persist the "resources unpacked" flag immediately: on slow devices the process can die before Unity saves it on quit
{
    var b = M(T("ExtractResourceTask"), "onExtractSucceed", 1).Body;
    var il = b.GetILProcessor();
    var i = b.Instructions.Single(x => x.OpCode == OpCodes.Call && x.Operand is MethodReference r && r.Name == "SetInt");
    il.InsertAfter(
        i, il.Create(OpCodes.Call, m.ImportReference(app.Module.GetType("UnityEngine.PlayerPrefs")
                                                         .Methods.Single(x => x.Name == "Save" && x.Parameters.Count == 0))));
}
// 7. Party/chat socket server does not exist offline: never connect, never send, never show the "connection failed" window
{
    var n = T("AofeiZhuoyou.NetManagerDate");
    int c7 = 0;
    foreach (var x in n.Methods.Where(x => x.Name is "StartConnect" or "ReConnectServer" or "SendMessage"))
    {
        x.Body = new MethodBody(x);
        x.Body.GetILProcessor().Emit(OpCodes.Ret);
        c7++;
    }
    if (c7 != 5)
        throw new Exception("socket methods: " + c7);
}
// 8. The store SDK only shows a debug dialog when it receives player statistics
{
    var x = M(T("SDKInterfaceAndroid"), "SubmitGameData", 1);
    x.Body = new MethodBody(x);
    x.Body.GetILProcessor().Emit(OpCodes.Ret);
}
// 9. Tutorial gifts: the client parses the reward but never puts it into the inventory
{
    var res9 = T("CompleteTutorialRes");
    var b = M(T("TutorialController"), "CompleteTutorialHandler", 2).Body;
    var il = b.GetILProcessor();
    var err = b.Instructions.Single(x => x.Operand is MethodReference r && r.Name == "get_IsError");
    var br = err.Next;
    if (br.OpCode != OpCodes.Brfalse && br.OpCode != OpCodes.Brfalse_S)
        throw new Exception("tutorial handler: " + br);
    var to = (Instruction)br.Operand;
    var load = err.Previous;
    Instruction L() => il.Create(load.OpCode);
    var first = L();
    br.Operand = first;
    var ap = M(T("_CommonReward"), "Apply", 1);
    var tick = T("ResponseCommand").Fields.Single(x => x.Name == "ticks");
    foreach (var x in new[] { il.Create(OpCodes.Ret), first,
                              il.Create(OpCodes.Ldfld, res9.Fields.Single(x => x.Name == "reward")), L(),
                              il.Create(OpCodes.Ldfld, tick), il.Create(OpCodes.Callvirt, ap) })
        il.InsertBefore(to, x);
}
// 10. English interface: language id 1 instead of 4, gaps in the texts are filled at load time, voices stay on the only shipped
// bank (movies, voice packs and loading pictures keep id 4: only those files are in the APK)
{
    var lb = M(T("LRK"), "SetLocalizeLanguage", 1).Body;
    var li = lb.GetILProcessor();
    var l0 = lb.Instructions[0];
    li.InsertBefore(l0, li.Create(OpCodes.Ldc_I4_1));
    li.InsertBefore(l0, li.Create(OpCodes.Starg_S, lb.Method.Parameters[0]));
    foreach (var hm in T("HelpContentScrollView").Methods.Where(x => x.HasBody))
        foreach (var i in hm.Body.Instructions)
            if (i.Operand is MethodReference hr && hr.Name == "get_eLanguage")
            {
                i.OpCode = OpCodes.Ldc_I4_1;
                i.Operand = null;
            }
    int v = 0;
    foreach (var i in M(T("LRK"), "SetAKLanguage", 0).Body.Instructions)
        if (i.Operand is string st && st == "English(US)")
        {
            i.Operand = "Chinese(Taiwan)";
            v++;
        }
    if (v != 1)
        throw new Exception("voice language");
    var lc = M(T("Localization"), "LoadCSV", 3).Body;
    var il = lc.GetILProcessor();
    var f = lc.Instructions[0];
    il.InsertBefore(f, il.Create(OpCodes.Ldarg_0));
    il.InsertBefore(f, il.Create(OpCodes.Call, m.ImportReference(srv.Methods.Single(x => x.Name == "Csv"))));
    il.InsertBefore(f, il.Create(OpCodes.Starg_S, lc.Method.Parameters[0]));
}
// 11. Buttons of removed modes are hidden, and their client-side locks always stay closed
{
    var tidy = srv.Module.GetType("RKOffline.Tidy");
    var ub = M(T("LRK"), "Update", 0).Body;
    var ui = ub.GetILProcessor();
    ui.InsertBefore(ub.Instructions[0], ui.Create(OpCodes.Call, m.ImportReference(tidy.Methods.Single(x => x.Name == "Tick"))));
    var b = M(T("LRK/Storage"), "IsDisableContents", 1).Body;
    var il = b.GetILProcessor();
    var f = b.Instructions[0];
    foreach (var x in new[] { il.Create(OpCodes.Ldarg_0),
                              il.Create(OpCodes.Call, m.ImportReference(tidy.Methods.Single(x => x.Name == "Off"))),
                              il.Create(OpCodes.Brfalse, f), il.Create(OpCodes.Ldc_I4_1), il.Create(OpCodes.Ret) })
        il.InsertBefore(f, x);
}
// 12. A costume opened by the equipment collection shows up at once: the hero list is requested together with the activation
{
    var b = M(T("LRK/NetCore"), "Initialize", T("LRK/NetCore").Methods.Single(x => x.Name == "Initialize").Parameters.Count).Body;
    var il = b.GetILProcessor();
    var i = b.Instructions
                .Single(x => x.OpCode == OpCodes.Newobj && x.Operand is MethodReference r &&
                             r.DeclaringType.Name == "ActivateHeroEquipBoxStatReq")
                .Next;
    if (i.OpCode != OpCodes.Ldc_I4_0 || i.Next.OpCode != OpCodes.Newarr)
        throw new Exception("collection request");
    i.OpCode = OpCodes.Ldc_I4_1;
    var a = i.Next.Next;
    foreach (var x in new[] { il.Create(OpCodes.Dup), il.Create(OpCodes.Ldc_I4_0), il.Create(OpCodes.Ldstr, "get_heroes"),
                              il.Create(OpCodes.Stelem_Ref) })
        il.InsertBefore(a, x);
}
// 13. Boss raid for one player. The scene of the original raid is gone, but the later party raid reuses the same stage and
// interface. The original combat script takes the name of the party script, so the scene loads it; the extra public fields keep
// the serialized layout.
{
    var solo = T("BossRaidCombatAgent");
    var party = T("AofeiZhuoyou.BossRaidCombatAgent_Aofei");
    foreach (var f in party.Fields.Where(f => f.IsPublic && !f.IsStatic))
        solo.Fields.Add(new FieldDefinition(f.Name, f.Attributes, f.FieldType));
    int n = 0;
    foreach (var t in m.GetTypes())
        foreach (var x in t.Methods.Where(x => x.HasBody))
            foreach (var i in x.Body.Instructions)
                if (i.Operand is string s)
                {
                    if (s == "scBossRaidCombat_Aofei")
                        i.Operand = "scBossRaidCombat_Party";
                    else if (s == "scBossRaidCombat")
                    {
                        i.Operand = "scBossRaidCombat_Aofei";
                        n++;
                    }
                    else if (s == "scBossRaidLobby" && (t == solo || t.Name == "PopupResultBossRaid" && x.Name == "OnClickExit"))
                    {
                        i.Operand = "scLobby";
                        n++;
                    }
                }
    if (n != 7)
        throw new Exception("raid scenes " + n);
    party.Name = "BossRaidCombatAgent_Party";
    solo.Name = "BossRaidCombatAgent_Aofei";
    solo.Namespace = "AofeiZhuoyou";
    // The result window has no clan mark any more
    {
        var wb = M(T("ResultWinCommon"), "Show", 6).Body;
        var ci = wb.Instructions.Single(x => x.Operand is MethodReference r && r.Name == "InitUserId");
        var s = ci;
        while (!(s.OpCode == OpCodes.Ldfld && ((FieldReference)s.Operand).Name == "slot"))
            s = s.Previous;
        s = s.Previous;
        for (;; s = s.Next)
        {
            bool last = s == ci;
            s.OpCode = OpCodes.Nop;
            s.Operand = null;
            if (last)
                break;
        }
    }
    var b = M(T("ModeSelectSlot"), "_DoClick", 0).Body;
    var il = b.GetILProcessor();
    var f0 = b.Instructions[0];
    var open = srv.Module.GetType("RKOffline.Raid").Methods.Single(x => x.Name == "Open");
    foreach (var x in new[] { il.Create(OpCodes.Ldarg_0), il.Create(OpCodes.Call, m.ImportReference(open)),
                              il.Create(OpCodes.Brfalse, f0), il.Create(OpCodes.Ret) })
        il.InsertBefore(f0, x);
}
// Test builds: the lessons read the mouse position, which must be where the autopilot has just touched
if (args.Length > 3)
{
    var bot = srv.Module.GetType("RKOffline.Bot").Methods.Single(x => x.Name == "Mouse");
    int n = 0;
    foreach (var t in new[] { "TutorialHole", "TutorialClickEvent" })
        foreach (var x in T(t).Methods.Where(x => x.HasBody))
            foreach (var i in x.Body.Instructions)
                if (i.Operand is MethodReference r && r.Name == "get_mousePosition")
                {
                    i.Operand = m.ImportReference(bot);
                    n++;
                }
    if (n < 2)
        throw new Exception("mouse " + n);
}
// Zero experience was printed as an empty string
foreach (var zt in m.GetTypes())
    foreach (var zm in zt.Methods.Where(x => x.HasBody))
        foreach (var zi in zm.Body.Instructions)
            if (zi.Operand is string zs && zs == "{0:#,#} / {1:#,#} ({2:#%})")
                zi.Operand = "{0:#,0} / {1:#,0} ({2:0%})";
asm.Write(args[2]);
// Verify the written file by reading it back
var c = AssemblyDefinition.ReadAssembly(args[2], new ReaderParameters { AssemblyResolver = res }).MainModule;
Console.WriteLine("reachability calls patched: " + reach +
                  "; references RKOffline: " + c.AssemblyReferences.Any(a => a.Name == "RKOffline"));
foreach (var (t, n) in new[] { ("LRK", "Awake"), ("ServerListMgr", "Init"), ("SDKInterfaceAndroid", "Login"),
                               ("LRK/Updater", "Check"), ("ExtractResourceTask", "onExtractSucceed") })
    Console.WriteLine(t + "." + n + ": " +
                      string.Join(" | ", c.GetType(t)
                                             .Methods.Single(x => x.Name == n)
                                             .Body.Instructions.Take(t == "ExtractResourceTask" ? 12 : 3)
                                             .Select(i => i.OpCode + " " + (i.Operand as MemberReference)?.Name)));
