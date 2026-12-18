using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using DseCecil;
using HarmonyPatch = HarmonyLib.HarmonyPatch;
using Code = DseCecil.Cil.Code;
using CecilInstruction = DseCecil.Cil.Instruction;
using EmitOp = System.Reflection.Emit.OpCodes;
using static GameCalendarFramework.Tests.TestRunner;

namespace GameCalendarFramework.Tests;

internal static class NativeCalendarFixture
{
    private const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;
    private static readonly FieldInfo StoreInstance = typeof(PlayerStore).GetField("instance", PrivateStatic);
    public static readonly FieldInfo StationInstance = typeof(StoreStation).GetField("instance", PrivateStatic);
    public static readonly Action<string> NewGame = Hook<Action<string>>("FireOnNewGameStarted");
    public static readonly Action BeginLoad = Hook<Action>("FireOnGameLoadedInit");
    public static readonly Action EndLoad = Hook<Action>("FireOnGameLoadedEarly");
    public static readonly Action Wake = Hook<Action>("FireOnWakingUpEarly");
    private static Action<PlayerStore> setStartingDay;
    private static Action<PlayerStore> startNewGame;
    private static Action<PlayerStore> beginDay;
    private static Action beginDayPostfix;
    private static Action startNewGamePostfix;

    public static void Initialize()
    {
        // The shipped Mono Harmony cannot install detours in this .NET 8 host.
        // Execute the original date IL slices and dispatch the verified production
        // postfixes at their method return boundaries, without scene or save side effects.
        var game = typeof(PlayerStore).Assembly;
        using var il = AssemblyDefinition.ReadAssembly(game.Location);
        var store = il.MainModule.GetType(nameof(PlayerStore));
        var station = il.MainModule.GetType(nameof(StoreStation));
        var increment = Body(station, nameof(StoreStation.StartDay));
        int dayWrite = FieldWrite(increment, "System.Int32 StoreStation::dayCounter");
        True(dayWrite > 0 && increment[dayWrite - 1].OpCode.Code == Code.Add);
        DynamicMethod startDay = EmitSlice("NativeStartDayDate", typeof(StoreStation), increment.Take(dayWrite + 1));

        var morning = Body(store, nameof(PlayerStore.BeginDay));
        int rentWrite = FieldWrite(morning, "System.Int32 PlayerStore::dayUntilRent");
        int start = Array.FindIndex(morning, i => i.Operand is MethodReference m &&
            m.FullName == "System.Void StoreStation::StartDay()");
        True(start > 0 && rentWrite > start);
        beginDay = EmitSlice("NativeBeginDayDate", typeof(PlayerStore), morning[(start - 1)..(rentWrite + 1)], startDay)
            .CreateDelegate<Action<PlayerStore>>();

        var constructor = Body(store, ".ctor");
        int initialWrite = FieldWrite(constructor, "System.Int32 PlayerStore::startingDay");
        setStartingDay = EmitSlice("NativeStartingDayDefault", typeof(PlayerStore), constructor[(initialWrite - 2)..(initialWrite + 1)])
            .CreateDelegate<Action<PlayerStore>>();

        var initial = Body(store, nameof(PlayerStore.StartNewGame));
        int newDayWrite = FieldWrite(initial, "System.Int32 StoreStation::dayCounter");
        startNewGame = EmitSlice("NativeStartNewGameDate", typeof(PlayerStore), initial[(newDayWrite - 3)..(newDayWrite + 1)])
            .CreateDelegate<Action<PlayerStore>>();

        beginDayPostfix = Postfix("BeginDayPatch", nameof(PlayerStore.BeginDay));
        startNewGamePostfix = Postfix("StartNewGamePatch", nameof(PlayerStore.StartNewGame));
        Console.WriteLine($"Lifecycle host: Assembly-CSharp MVID {game.ManifestModule.ModuleVersionId}, native date IL slices + production postfix dispatch");
    }

    public static void InitializeNewGameDay()
    {
        PlayerStore store = PlayerStore.Instance;
        setStartingDay(store);
        startNewGame(store);
        startNewGamePostfix();
    }

    public static void AdvanceDay()
    {
        beginDay(PlayerStore.Instance);
        beginDayPostfix();
    }

    private static Action Postfix(string patchName, string methodName)
    {
        Type patch = typeof(ModEntry).Assembly.GetType("GameCalendarFramework." + patchName, true);
        var target = patch.GetCustomAttributes<HarmonyPatch>().Single().info;
        Equal(typeof(PlayerStore), target.declaringType);
        Equal(methodName, target.methodName);
        return patch.GetMethod("Postfix", PrivateStatic).CreateDelegate<Action>();
    }

    public static void CreateStore(int day, int slot)
    {
        // The full game constructor expects Unity's NewGameData singleton.
        var store = (PlayerStore)RuntimeHelpers.GetUninitializedObject(typeof(PlayerStore));
        store.saveSlotId = slot;
        store.startingPerks = new List<StartingPerk>();
        store.networkUpgrade = new Dictionary<string, NetworkUpgrade>();
        StoreInstance.SetValue(null, store);
        var station = (StoreStation)RuntimeHelpers.GetUninitializedObject(typeof(StoreStation));
        station.dayCounter = day;
        StationInstance.SetValue(null, station);
    }

    private static T Hook<T>(string name) where T : Delegate => typeof(ModHook).GetMethod(name, PrivateStatic).CreateDelegate<T>();
    private static CecilInstruction[] Body(TypeDefinition type, string method) =>
        type.Methods.Single(m => m.Name == method && m.Parameters.Count == 0).Body.Instructions.ToArray();

    private static int FieldWrite(CecilInstruction[] instructions, string name)
    {
        int write = Array.FindIndex(instructions, i => i.OpCode.Code == Code.Stfld &&
            i.Operand is FieldReference field && field.FullName == name);
        True(write >= 0);
        return write;
    }

    private static DynamicMethod EmitSlice(string name, Type receiver, IEnumerable<CecilInstruction> instructions,
        DynamicMethod isolatedStartDay = null)
    {
        var module = typeof(PlayerStore).Module;
        var method = new DynamicMethod(name, typeof(void), new[] { receiver }, module, skipVisibility: true);
        ILGenerator il = method.GetILGenerator();
        foreach (var instruction in instructions)
        {
            switch (instruction.OpCode.Code)
            {
                case Code.Ldarg_0: il.Emit(EmitOp.Ldarg_0); break;
                case Code.Dup: il.Emit(EmitOp.Dup); break;
                case Code.Ldc_I4_1: il.Emit(EmitOp.Ldc_I4_1); break;
                case Code.Add: il.Emit(EmitOp.Add); break;
                case Code.Sub: il.Emit(EmitOp.Sub); break;
                case Code.Ldfld: il.Emit(EmitOp.Ldfld, module.ResolveField(((FieldReference)instruction.Operand).MetadataToken.ToInt32())); break;
                case Code.Stfld: il.Emit(EmitOp.Stfld, module.ResolveField(((FieldReference)instruction.Operand).MetadataToken.ToInt32())); break;
                case Code.Call:
                case Code.Callvirt:
                    var target = (MethodReference)instruction.Operand;
                    if (target.FullName == "System.Void StoreStation::StartDay()" && isolatedStartDay != null)
                        il.Emit(EmitOp.Call, isolatedStartDay);
                    else
                        il.Emit(instruction.OpCode.Code == Code.Call ? EmitOp.Call : EmitOp.Callvirt,
                            (MethodInfo)module.ResolveMethod(target.MetadataToken.ToInt32()));
                    break;
                default: throw new InvalidOperationException($"Unexpected instruction in {name}: {instruction}");
            }
        }

        il.Emit(EmitOp.Ret);
        return method;
    }
}
