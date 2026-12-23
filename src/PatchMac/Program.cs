using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Mono.Cecil;
using Mono.Cecil.Cil;
// Usage: macpatch <Managed dir with the patched game> <RKOffline.dll built with MAC> <Mac UnityEngine.dll> <output dir>
// Makes the game's assemblies independent of Android: Java calls, native libraries, paths
var dir = args[0];
var res = new DefaultAssemblyResolver();
res.AddSearchDirectory(dir);
Directory.CreateDirectory(args[3]);
var rk = AssemblyDefinition.ReadAssembly(args[1], new ReaderParameters { AssemblyResolver = res }).MainModule;
var mac = rk.GetType("RKOffline.Mac");
var boot = rk.GetType("RKOffline.Boot");
var macUnity = ModuleDefinition.ReadModule(args[2]);
int java = 0, native = 0, paths = 0;
foreach (var name in new[] { "Assembly-CSharp", "Assembly-CSharp-firstpass", "UWAWrapper_Android", "Combat", "GameData",
                             "MasterDataLoader" })
{
    var asm = AssemblyDefinition.ReadAssembly(Path.Combine(dir, name + ".dll"),
                                              new ReaderParameters { AssemblyResolver = res, InMemory = true });
    var m = asm.MainModule;
    MethodReference Rk(string n) => m.ImportReference(mac.Methods.Single(x => x.Name == n));
    // Types missing in the Mac engine come from RKOffline
    var own =
        new[] { "UnityEngine.Handheld", "UnityEngine.FullScreenMovieControlMode", "UnityEngine.FullScreenMovieScalingMode" };
    foreach (var t in m.GetTypeReferences().Where(t => own.Contains(t.FullName)))
        t.Scope = m.ImportReference(mac).Scope;
    void Default(MethodDefinition x, int value)
    {
        var r = x.ReturnType;
        x.PInvokeInfo = null;
        x.IsPInvokeImpl = false;
        x.IsInternalCall = false;
        x.IsPreserveSig = false;
        x.IsIL = true;
        var b = x.Body = new MethodBody(x);
        var il = b.GetILProcessor();
        // constructors must still call the base constructor
        if (x.IsConstructor && !x.IsStatic)
        {
            var bt = x.DeclaringType.BaseType;
            var c = bt.Resolve().Methods.First(k => k.IsConstructor && !k.IsStatic && k.Parameters.Count == 0);
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Call, m.ImportReference(c));
        }
        foreach (var p in x.Parameters.Where(p => p.ParameterType.IsByReference))
        {
            var e = ((ByReferenceType)p.ParameterType).ElementType;
            il.Emit(OpCodes.Ldarg, p);
            il.Emit(OpCodes.Initobj, e);
        }
        if (r.FullName != "System.Void")
        {
            if (value != 0 && r.FullName is "System.Int32" or "System.UInt32" or "System.Boolean" && value != 0)
                il.Emit(OpCodes.Ldc_I4, value);
            else
            {
                var v = new VariableDefinition(r);
                b.Variables.Add(v);
                b.InitLocals = true;
                il.Emit(OpCodes.Ldloca, v);
                il.Emit(OpCodes.Initobj, r);
                il.Emit(OpCodes.Ldloc, v);
            }
        }
        il.Emit(OpCodes.Ret);
    }
    foreach (var t in m.GetTypes().ToArray())
        foreach (var x in t.Methods.ToArray())
        {
            if (x.IsPInvokeImpl)
            {
                var lib = x.PInvokeInfo?.Module.Name ?? "";
                if (lib == "xlua")
                    continue;
                native++;
                Default(x, lib == "AkSoundEngine" && x.ReturnType.FullName != "System.Boolean" || x.Name.EndsWith("IsInitialized")
                               ? 1
                               : 0);
                continue;
            }
            if (!x.HasBody)
                continue;
            if (x.Body.Instructions.Any(i => i.Operand is MemberReference r &&
                                             ((r is TypeReference tr ? tr.FullName : r.DeclaringType?.FullName) ?? "")
                                                 .StartsWith("UnityEngine.AndroidJ")))
            {
                Default(x, 0);
                java++;
                continue;
            }
            foreach (var i in x.Body.Instructions)
                if (i.OpCode == OpCodes.Call && i.Operand is MethodReference q && q.Name == "LoadFromCacheOrDownload")
                    i.Operand = m.ImportReference(mac.Methods.Single(
                        z => z.Name == "Bundle" && z.Parameters.Select(p => p.ParameterType.FullName)
                                                       .SequenceEqual(q.Parameters.Select(p => p.ParameterType.FullName))));
            foreach (var i in x.Body.Instructions)
                if (i.OpCode == OpCodes.Call && i.Operand is MethodReference g && g.DeclaringType.FullName == "UnityEngine.Input")
                    i.Operand = g.Name switch { "get_mousePosition" => Rk("MousePos"), "GetMouseButtonDown" => Rk("MouseDown"),
                                                "GetMouseButton" => Rk("Mouse"), "GetMouseButtonUp" => Rk("MouseUp"),
                                                _ => g };
            foreach (var i in x.Body.Instructions)
                if (i.OpCode == OpCodes.Call && i.Operand is MethodReference r &&
                    r.DeclaringType.FullName == "UnityEngine.Application")
                {
                    if (r.Name == "get_persistentDataPath")
                    {
                        i.Operand = Rk("get_Save");
                        paths++;
                    }
                    // WWW needs the file protocol, file functions need a plain path
                    else if (r.Name == "get_streamingAssetsPath")
                    {
                        i.Operand = Rk("get_Streaming");
                        paths++;
                    }
                }
        }
    if (name == "Assembly-CSharp")
    {
        TypeDefinition T(string n) => m.GetType(n) ?? throw new Exception("type not found: " + n);
        MethodDefinition M(string t, string n) => T(t).Methods.Single(x => x.Name == n);
        void Body(MethodDefinition x, Action<ILProcessor> f)
        {
            x.Body = new MethodBody(x);
            var il = x.Body.GetILProcessor();
            f(il);
            il.Emit(OpCodes.Ret);
        }
        // Folders: resources inside the application, everything writable in the save folder
        foreach (var f in new[] { "get__sLocalDirPath", "get__sExternalDirPath" })
            Body(M("LRK/Config", f), il => il.Emit(OpCodes.Call, Rk("get_Save")));
        foreach (var i in M("LRK", "ParseConfigURL").Body.Instructions)
            if (i.Operand is MethodReference r && r.Name == "get_sPersistentDataPath")
                i.Operand = Rk("get_Res");
        Body(M("LRK/Platform", "GetStreamingAssetsPath"), il => il.Emit(OpCodes.Call, Rk("get_Streaming")));
        Body(M("Utils", "GetStreamingAssetsPathForCSharp"),
             il =>
             {
                 il.Emit(OpCodes.Call, Rk("get_Streaming"));
                 il.Emit(OpCodes.Ldstr, "/");
                 il.Emit(OpCodes.Call,
                         m.ImportReference(res.Resolve(m.AssemblyReferences.Single(a => a.Name == "mscorlib"))
                                               .MainModule.GetType("System.String")
                                               .Methods.Single(x => x.Name == "Concat" && x.Parameters.Count == 2 &&
                                                                    x.Parameters[0].ParameterType.FullName == "System.String")));
             });
        Body(M("Extractor", "get_needExtracResource"), il => il.Emit(OpCodes.Call, Rk("get_NeedExtract")));
        // Asset bundles keep their Android folder
        Body(M("AssetBundles.Utility", "GetPlatformName"), il => il.Emit(OpCodes.Ldstr, "Android"));
        foreach (var x in m.GetTypes()
                     .Where(t => t.Name == "AkBasePathGetter")
                     .SelectMany(t => t.Methods)
                     .Where(x => x.Name == "GetPlatformName"))
            Body(x, il => il.Emit(OpCodes.Ldstr, "Android"));
        // Video player without a native plugin
        {
            var mp = T("RenderHeads.Media.AVProVideo.NullMediaPlayer");
            Body(M("RenderHeads.Media.AVProVideo.MediaPlayer", "CreatePlatformMediaPlayer"),
                 il => il.Emit(OpCodes.Newobj, mp.Methods.Single(x => x.IsConstructor && !x.IsStatic)));
        }
        // Own log from the very first script
        foreach (var x in new[] { M("AkInitializer", "OnEnable"), M("Enter", "Awake") })
        {
            var il = x.Body.GetILProcessor();
            il.InsertBefore(x.Body.Instructions[0], il.Create(OpCodes.Call, Rk("Hook")));
        }
        // Text files are read directly
        {
            var x = M("Utils", "ReadSafeText");
            var il = x.Body.GetILProcessor();
            var f = x.Body.Instructions[0];
            var pop = il.Create(OpCodes.Pop);
            foreach (var i in new[] { il.Create(OpCodes.Ldarg_0), il.Create(OpCodes.Call, Rk("Text")), il.Create(OpCodes.Dup),
                                      il.Create(OpCodes.Brfalse, pop), il.Create(OpCodes.Ret), pop })
                il.InsertBefore(f, i);
        }
        Body(M("LRK/Permission", "IsPermitted"), il => il.Emit(OpCodes.Ldc_I4_1));
        // The opening logo is a movie; the next step of the start scene follows when it ends
        {
            var x = M("Enter", "ShowNCSOFT_CI");
            var mp = T("Enter").Fields.Single(f => f.Name == "mediaPlayer");
            Body(x, il =>
                    {
                        il.Emit(OpCodes.Ldarg_0);
                        il.Emit(OpCodes.Ldarg_0);
                        il.Emit(OpCodes.Ldfld, mp);
                        il.Emit(OpCodes.Ldarg_0);
                        il.Emit(OpCodes.Call, M("Enter", "_OnNextStep"));
                        il.Emit(OpCodes.Call, Rk("Begin"));
                    });
        }
        // Movies: the game waits for the end of ours
        {
            var play = m.ImportReference(rk.GetType("RKOffline.Movie").Methods.Single(x => x.Name == "Play"));
            foreach (var t in new[] { "Download", "IntroCombatAgent", "CNIntroCombatAgent" })
                Body(M(t, "MovieProcedure"), il =>
                                             {
                                                 il.Emit(OpCodes.Ldarg_1);
                                                 il.Emit(OpCodes.Call, play);
                                             });
            var seq = T("PopupStoryDialogue/SeqMovie");
            foreach (var n in new[] { "Do", "Skip" })
                Body(seq.Methods.Single(x => x.Name == n), il =>
                                                           {
                                                               il.Emit(OpCodes.Ldarg_0);
                                                               il.Emit(OpCodes.Ldfld, seq.Fields.Single(x => x.Name == "sName"));
                                                               il.Emit(OpCodes.Call, M("Utils", "GetStoryEndingMoviePath"));
                                                               il.Emit(OpCodes.Call, play);
                                                           });
        }
        // Sound: the entry points of the Wwise wrapper lead to our player
        {
            var snd = rk.GetType("RKOffline.Sound");
            MethodReference Sn(string n) => m.ImportReference(snd.Methods.Single(x => x.Name == n));
            int hooked = 0;
            void Route(string name, string byId, string byName, Func<MethodDefinition, bool> ok, params int[] args)
            {
                foreach (var x in T("AkSoundEngine").Methods.Where(x => x.Name == name && ok(x)))
                {
                    bool str = x.Parameters.Count > 0 && x.Parameters[0].ParameterType.FullName == "System.String";
                    var to = str ? byName : byId;
                    if (to == null)
                        continue;
                    hooked++;
                    Body(x, il =>
                            {
                                foreach (var a in args)
                                    if (a >= 0 && a < x.Parameters.Count)
                                        il.Emit(OpCodes.Ldarg, x.Parameters[a]);
                                    else
                                        il.Emit(a == -2 ? OpCodes.Ldnull : OpCodes.Ldc_I4_0);
                                il.Emit(OpCodes.Call, Sn(to));
                            });
                }
            }
            Route("PostEvent", "Post", "PostName", x => true, 0, 1);
            Route("StopPlayingID", "StopPlaying", null, x => true, 0, 1);
            Route("StopAll", "StopObject", null, x => x.Parameters.Count == 1, 0);
            Route("StopAll", "StopAll", null, x => x.Parameters.Count == 0);
            Route("SetState", "SetState", "SetStateName", x => x.Parameters.Count == 2, 0, 1);
            Route("SetSwitch", "SetSwitch", "SetSwitchName", x => x.Parameters.Count == 3, 0, 1, 2);
            Route("SetRTPCValue", null, "Param", x => true, 0, 1);
            Route("ExecuteActionOnEvent", "EventAction", null, x => x.Parameters.Count >= 4, 0, 2, 3);
            Console.WriteLine("sound entry points " + hooked);
        }
        // Sound ids
        foreach (var x in T("AkSoundEngine").Methods.Where(x => x.Name == "GetIDFromString" && x.Parameters.Count == 1))
            Body(x, il =>
                    {
                        il.Emit(OpCodes.Ldarg_0);
                        il.Emit(OpCodes.Call, Rk("Hash"));
                    });
    }
    asm.Write(Path.Combine(args[3], name + ".dll"));
}
Console.WriteLine($"java methods {java}, native functions {native}, paths {paths}");
