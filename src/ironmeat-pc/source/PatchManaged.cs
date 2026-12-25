using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
using Mono.Cecil.Cil;

if (args.Length != 3)
    throw new ArgumentException("Usage: PatchManaged <input-IronMeat.dll> <IronMeatLocal.dll> <output-IronMeat.dll>");

using var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(args[0]))!);
resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(args[1]))!);
using var game = ModuleDefinition.ReadModule(args[0], new ReaderParameters { AssemblyResolver = resolver });
using var helper = ModuleDefinition.ReadModule(args[1]);
var localType = helper.Types.Single(t => t.Name == "IronMeatLocal");
TypeDefinition TypeDef(string typeName)
{
    var matches = game.GetTypes().Where(t => t.Name == typeName || t.FullName == typeName).ToList();
    if (matches.Count != 1)
        throw new InvalidOperationException($"Expected 1 type matching '{typeName}', found {matches.Count}");
    return matches[0];
}

MethodReference Local(string name) =>
    game.ImportReference(localType.Methods.SingleOrDefault(m => m.Name == name)
        ?? throw new InvalidOperationException($"Local method not found: {name}"));

MethodDefinition Method(string typeName, string methodName) =>
    TypeDef(typeName).Methods.SingleOrDefault(m => m.Name == methodName)
        ?? throw new InvalidOperationException($"Method not found: {typeName}.{methodName}");

FieldDefinition Field(string typeName, string fieldName) =>
    TypeDef(typeName).Fields.SingleOrDefault(f => f.Name == fieldName)
        ?? throw new InvalidOperationException($"Field not found: {typeName}.{fieldName}");

MethodReference? uniTaskCompletedGetter = null;
FieldReference? uniTaskCompletedField = null;
var uniTaskAsmRef = game.AssemblyReferences.Single(a => a.Name == "UniTask");
var uniAsm = resolver.Resolve(uniTaskAsmRef);
var utDef = uniAsm.MainModule.GetType("Cysharp.Threading.Tasks.UniTask");
var completedFieldDef = utDef.Fields.FirstOrDefault(f => f.Name == "CompletedTask");
if (completedFieldDef != null)
    uniTaskCompletedField = game.ImportReference(completedFieldDef);
else
{
    var completedMethod = utDef.Methods.Single(m => m.Name == "get_CompletedTask");
    uniTaskCompletedGetter = game.ImportReference(completedMethod);
}

void MakeVoidNoop(string typeName, string methodName)
{
    var m = Method(typeName, methodName);
    m.Body = new MethodBody(m);
    m.Body.GetILProcessor().Emit(OpCodes.Ret);
}

void MakeBoolReturn(string typeName, string methodName, bool val)
{
    var m = Method(typeName, methodName);
    m.Body = new MethodBody(m);
    var il = m.Body.GetILProcessor();
    il.Emit(val ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0);
    il.Emit(OpCodes.Ret);
}

void MakeCompletedUniTask(string typeName, string methodName)
{
    var m = Method(typeName, methodName);
    m.Body = new MethodBody(m);
    var il = m.Body.GetILProcessor();
    if (uniTaskCompletedField != null)
        il.Emit(OpCodes.Ldsfld, uniTaskCompletedField);
    else
        il.Emit(OpCodes.Call, uniTaskCompletedGetter!);
    il.Emit(OpCodes.Ret);
}

// 1. Neutralize GOG Galaxy SDK completely so GalaxyCSharpGlue is never called.
foreach (var m in new[] { "OnDestroy", "Update", "CreateListeners", "DisposeListeners" })
    MakeVoidNoop("GOGRoot", m);
MakeBoolReturn("GOGRoot", "IsLoggedOn", false);
MakeBoolReturn("GOGRoot", "IsSignedIn", false);
MakeBoolReturn("GOGRoot", "<Init>b__3_0", true);
MakeCompletedUniTask("GOGRoot", "Init");

foreach (var m in new[] { "OnDestroy", "ListenersInit", "ListenersDispose" })
    MakeVoidNoop("GOGAchievements", m);
MakeCompletedUniTask("GOGAchievements", "Init");
MakeCompletedUniTask("GOGAchievements", "UnlockAchievement");

MakeVoidNoop("GOGRichPresence", "OnDestroy");
MakeCompletedUniTask("GOGRichPresence", "Init");
MakeCompletedUniTask("GOGRichPresence", "SetRichPresence");

// 2. ApplicationBoot.Awake: Initialize bridge first & control Debug.unityLogger.logEnabled via UA_KEEP_LOGS.
var bootAwake = Method("ApplicationBoot", "Awake");
var bootIl = bootAwake.Body.GetILProcessor();
bootIl.InsertBefore(bootAwake.Body.Instructions[0], Instruction.Create(OpCodes.Call, Local("Initialize")));
var setLog = bootAwake.Body.Instructions.Single(i =>
    i.OpCode == OpCodes.Callvirt && i.Operand is MethodReference r && r.Name == "set_logEnabled");
if (setLog.Previous.OpCode != OpCodes.Ldc_I4_0)
    throw new InvalidOperationException("Unexpected set_logEnabled argument in ApplicationBoot.Awake");
setLog.Previous.OpCode = OpCodes.Call;
setLog.Previous.Operand = Local("ShouldEnableLogs");

// 3. CameraRectUpdater.UpdateCameraRect: apply handheld 4:3 / console aspect before computing rect.
var updateRect = Method("CameraRectUpdater", "UpdateCameraRect");
var rectIl = updateRect.Body.GetILProcessor();
var firstRect = updateRect.Body.Instructions[0];
rectIl.InsertBefore(firstRect, Instruction.Create(OpCodes.Ldarg_0));
rectIl.InsertBefore(firstRect, Instruction.Create(OpCodes.Ldflda, Field("CameraRectUpdater", "targetAspectRatio")));
rectIl.InsertBefore(firstRect, Instruction.Create(OpCodes.Call, Local("ConfigureRectUpdater")));

// 4. GameplayCamera.ResizeRenderTexture: adjust _aspectRatio / _aspectRatioMultiplier / RT filter cleanly.
var resizeRt = Method("GameplayCamera", "ResizeRenderTexture");
var camIl = resizeRt.Body.GetILProcessor();
var firstCam = resizeRt.Body.Instructions[0];
camIl.InsertBefore(firstCam, Instruction.Create(OpCodes.Ldarg_0));
camIl.InsertBefore(firstCam, Instruction.Create(OpCodes.Ldflda, Field("GameplayCamera", "_aspectRatio")));
camIl.InsertBefore(firstCam, Instruction.Create(OpCodes.Ldarg_0));
camIl.InsertBefore(firstCam, Instruction.Create(OpCodes.Ldflda, Field("GameplayCamera", "_aspectRatioMultiplier")));
camIl.InsertBefore(firstCam, Instruction.Create(OpCodes.Ldarg_0));
camIl.InsertBefore(firstCam, Instruction.Create(OpCodes.Ldfld, Field("GameplayCamera", "_cameraRenderTexture")));
camIl.InsertBefore(firstCam, Instruction.Create(OpCodes.Call, Local("ConfigureGameplayCamera")));

// 5. MainCameraShader.EnableVFX: respect IRONMEAT_CRT env and disable costly/blurry CRT by default on handheld.
var enableVfx = Method("MainCameraShader", "EnableVFX");
var vfxIl = enableVfx.Body.GetILProcessor();
var firstVfx = enableVfx.Body.Instructions[0];
vfxIl.InsertBefore(firstVfx, Instruction.Create(OpCodes.Ldarg_0));
vfxIl.InsertBefore(firstVfx, Instruction.Create(OpCodes.Call, Local("FilterVfxToggle")));
vfxIl.InsertBefore(firstVfx, Instruction.Create(OpCodes.Starg, enableVfx.Parameters[0]));

// 6. SettingsData..ctor: apply handheld defaults (vsync off, retroFilter off).
var settingsCtor = Method("SettingsData", ".ctor");
var settingsIl = settingsCtor.Body.GetILProcessor();
var settingsRet = settingsCtor.Body.Instructions.Last(i => i.OpCode == OpCodes.Ret);
settingsIl.InsertBefore(settingsRet, Instruction.Create(OpCodes.Ldarg_0));
settingsIl.InsertBefore(settingsRet, Instruction.Create(OpCodes.Ldflda, Field("SettingsData", "isVsyncActive")));
settingsIl.InsertBefore(settingsRet, Instruction.Create(OpCodes.Ldarg_0));
settingsIl.InsertBefore(settingsRet, Instruction.Create(OpCodes.Ldflda, Field("SettingsData", "retroFilter")));
settingsIl.InsertBefore(settingsRet, Instruction.Create(OpCodes.Call, Local("ApplyDefaultSettings")));

// 7. CursorManager: keep gamepad mode active on handheld and disable fake-mouse hover wakeups.
var mouseMoved = Method("CursorManager", "MouseMoved");
mouseMoved.Body.Variables.Clear();
mouseMoved.Body.ExceptionHandlers.Clear();
var mmIl = mouseMoved.Body.GetILProcessor();
mmIl.Clear();
mmIl.Emit(OpCodes.Ldc_I4_0);
mmIl.Emit(OpCodes.Ret);

var updateCtx = Method("CursorManager", "UpdateContextFSMData");
updateCtx.Body.Variables.Clear();
updateCtx.Body.ExceptionHandlers.Clear();
var ucIl = updateCtx.Body.GetILProcessor();
ucIl.Clear();
ucIl.Emit(OpCodes.Ldarg_0);
ucIl.Emit(OpCodes.Ldc_I4_1);
ucIl.Emit(OpCodes.Stfld, Field("CursorManager", "_isGamepadMode"));
ucIl.Emit(OpCodes.Ret);

// Disable fixed 1152x648 desktop override so native R36Max (720x720) / R36S (640x480) wins.
foreach (string crMethod in new[] { "Start", "LateUpdate" })
{
    var cr = Method("CheckResolution", crMethod);
    cr.Body.Variables.Clear();
    cr.Body.ExceptionHandlers.Clear();
    var crIl = cr.Body.GetILProcessor();
    crIl.Clear();
    crIl.Emit(OpCodes.Ret);
}

// Guard ClipPlayer.Play when no platform VP8 decoder exists: finish cleanly via OnFinish instead of hanging/NRE.
var clipPlay = Method("ClipPlayer", "Play");
var clipLoop = Method("ClipPlayer", "OnLoopPointReached");
MethodReference? invokeRef = null;
foreach (var ins in clipLoop.Body.Instructions)
{
    if (ins.OpCode == OpCodes.Callvirt && ins.Operand is MethodReference mr)
    {
        invokeRef = mr;
        break;
    }
}
if (invokeRef != null)
{
    clipPlay.Body.Variables.Clear();
    clipPlay.Body.ExceptionHandlers.Clear();
    var cpIl = clipPlay.Body.GetILProcessor();
    cpIl.Clear();
    var callInvoke = cpIl.Create(OpCodes.Callvirt, invokeRef);
    cpIl.Emit(OpCodes.Ldarg_0);
    cpIl.Emit(OpCodes.Ldfld, Field("ClipPlayer", "OnFinish"));
    cpIl.Emit(OpCodes.Dup);
    cpIl.Emit(OpCodes.Brtrue_S, callInvoke);
    cpIl.Emit(OpCodes.Pop);
    cpIl.Emit(OpCodes.Ret);
    cpIl.Append(callInvoke);
    cpIl.Emit(OpCodes.Ret);
}

game.Write(args[2]);
Console.WriteLine("Patched IronMeat.dll successfully -> " + args[2]);
