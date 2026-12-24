using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using Sandbox.ModAPI.Ingame;
using VRage;
using VRage.Game.ModAPI.Ingame;
using VRage.Library.Compiler;
using VRage.Scripting;

/// <summary>Compiles the script like the programmable block does, with the allowed list of the game, and runs it.</summary>
internal static class ScriptTests
{
    public static void Run(string bin64, string code)
    {
        Assembly assembly = Compile(bin64, code);
        if (assembly != null)
            Execute(assembly);
    }

    private static Assembly Compile(string bin64, string code)
    {
        IVRageScripting scripting = MyVRageScripting.Create();
        typeof(MyVRage).GetProperty("Platform").SetValue(null,
            Fake.Create<IVRagePlatform>(m => m["get_Scripting"] = _ => scripting));

        string[] names =
        {
            "Sandbox.Game", "Sandbox.Common", "Sandbox.Graphics", "VRage", "VRage.Library", "VRage.Math", "VRage.Game",
            "VRage.Render", "VRage.Input", "SpaceEngineers.ObjectBuilders", "SpaceEngineers.Game",
            "System.Collections.Immutable", "ProtoBuf.Net.Core"
        };
        var references = names.Select(n => Path.Combine(bin64, n + ".dll")).ToList();
        references.Add(Assembly.Load("netstandard, Version=2.0.0.0, Culture=neutral, PublicKeyToken=cc7b13ffcd2ddd51").Location);

        // Namespaces that the game adds to every script.
        Type[] namespaces =
        {
            typeof(MyTuple), typeof(VRageMath.Vector2), typeof(VRage.Game.Game), typeof(Sandbox.ModAPI.Interfaces.ITerminalAction),
            typeof(IMyGridTerminalSystem), typeof(Sandbox.Game.EntityComponents.MyModelComponent),
            typeof(VRage.Game.Components.IMyComponentAggregate), typeof(VRage.Collections.ListReader<>),
            typeof(VRage.Game.ObjectBuilders.Definitions.MyObjectBuilder_FactionDefinition), typeof(IMyCubeBlock),
            typeof(VRage.Game.ModAPI.Ingame.Utilities.MyIni), typeof(SpaceEngineers.Game.ModAPI.Ingame.IMyAirVent),
            typeof(VRage.Game.GUI.TextPanel.MySprite)
        };
        scripting.Initialize(Thread.CurrentThread, references, namespaces, new[] { "STABLE" }, null, false);
        new SpaceEngineers.Game.MySpaceGameDefaultIlChecker().InitIlChecker();

        Program.Check("script: allowed list is active", TryCompile(scripting,
            "public void Main() { System.IO.File.Delete(\"x\"); }", out _) == null);

        Assembly assembly = TryCompile(scripting, code, out List<Message> messages);
        Program.Check("script: compiles in the game", assembly != null, string.Join("\n", messages.Select(m => m.Text)));
        Program.Check("script: length", code.Length < 100000, code.Length);
        return assembly;
    }

    private static Assembly TryCompile(IVRageScripting scripting, string code, out List<Message> messages)
    {
        Script script = scripting.GetIngameScript(code, "Program", "MyGridProgram");
        return scripting.CompileAsync(MyApiTarget.Ingame, Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")),
            new[] { script }, out messages, "Test").Result;
    }

    private static void Execute(Assembly assembly)
    {
        var station = new object();
        var ship = new object();
        var goldFirst = Refinery("Gold first", "[OrePriority]\nOre1=Gold\nOre2=Uran", station);
        var ironFirst = Refinery("Iron first", "[OrePriority]\nOre1=Eisen", station);
        var noPriority = Refinery("No priority", "", station);
        var docked = Refinery("Docked", "[OrePriority]\nOre1=Gold", ship);
        var wrong = Refinery("Wrong", "[OrePriority]\nOre1=Quark", station);
        var box = new FakeInventory(400).Add(SharedTests.Gold, 50000).Add(SharedTests.Iron, 50000);
        var ignored = new FakeInventory(400).Add(SharedTests.Uranium, 50000);

        var blocks = new List<IMyTerminalBlock>
        {
            goldFirst.Block, ironFirst.Block, noPriority.Block, docked.Block, wrong.Block,
            Container("Box", box, station), Container("Box [X]", ignored, station)
        };

        var output = new List<string>();
        Type type = assembly.GetTypes().First(t => t.Name == "Program");
        var program = (MyGridProgram)FormatterServices.GetUninitializedObject(type);
        var access = (Sandbox.ModAPI.IMyGridProgram)program;
        access.GridTerminalSystem = Fake.Create<IMyGridTerminalSystem>(m => m["GetBlocksOfType"] = args =>
        {
            // GetBlocksOfType<T>(List<T> blocks, Func<T, bool> filter)
            Type wanted = args[0].GetType().GetGenericArguments()[0];
            foreach (IMyTerminalBlock block in blocks)
            {
                if (wanted.IsInstanceOfType(block) && (args[1] == null || (bool)((Delegate)args[1]).DynamicInvoke(block)))
                    ((IList)args[0]).Add(block);
            }
            return null;
        });
        access.Me = Fake.Create<IMyProgrammableBlock>(m => m["get_EntityId"] = _ => 1L);
        access.Runtime = Fake.Create<IMyGridProgramRuntimeInfo>(m =>
        {
            m["set_UpdateFrequency"] = _ => null;
            m["get_CurrentInstructionCount"] = _ => _counter.InstructionCount;
        });
        access.Echo = output.Add;
        RunLimited(() => type.GetConstructor(Type.EmptyTypes).Invoke(program, null));
        UseTestVolume(program, type);

        for (int i = 0; i < 3; i++)
            RunLimited(() => access.Main("", UpdateType.Update100));

        Program.Check("script: gold first", goldFirst.Input.Order == "Gold Stone", goldFirst.Input.Order);
        Program.Check("script: iron first", ironFirst.Input.Order == "Iron Stone", ironFirst.Input.Order);
        Program.Check("script: others untouched", noPriority.Input.Order == "Stone" && docked.Input.Order == "Stone" && wrong.Input.Order == "Stone");
        Program.Check("script: [X] untouched", ignored.Amount(SharedTests.Uranium) == 50000);
        string text = string.Join("\n", output);
        Program.Check("script: display", text.Contains("Gold first: Gold, dann Uranium") && text.Contains("UNBEKANNTES ERZ: Quark"), text);

        // A big base: 40 refineries, 300 containers.
        blocks.Clear();
        var inputs = new List<FakeInventory>();
        for (int i = 0; i < 40; i++)
        {
            var refinery = Refinery("Refinery " + i, "[OrePriority]\nOre1=Gold\nOre2=Uran", station);
            blocks.Add(refinery.Block);
            inputs.Add(refinery.Input);
        }
        for (int i = 0; i < 300; i++)
            blocks.Add(Container("Box " + i, new FakeInventory(400).Add(SharedTests.Stone, 100).Add(SharedTests.Gold, 2000), station));
        int most = 0;
        for (int i = 0; i < 20; i++)
            most = Math.Max(most, RunLimited(() => access.Main("", UpdateType.Update100)));
        Program.Check("script: big base served (at most " + most + " of 50000 instructions)", inputs.All(i => i.Order == "Gold Stone"),
            inputs.Count(i => i.Order == "Gold Stone"));
    }

    private static IlInjector.ICounterHandle _counter;

    /// <summary>Runs with the instruction limit of the programmable block.</summary>
    private static int RunLimited(Action action)
    {
        using (_counter = IlInjector.BeginRunBlock(50000, 10000, false))
        {
            action();
            return _counter.InstructionCount;
        }
    }

    /// <summary>The real volume needs the loaded definitions of the game.</summary>
    private static void UseTestVolume(object program, Type type)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        object control = type.GetField("steuerung", flags).GetValue(program);
        object sorter = control.GetType().GetField("_sorter", flags).GetValue(control);
        Func<MyItemType, double> volume = _ => FakeInventory.OreVolume;
        sorter.GetType().GetField("_getVolume", flags).SetValue(sorter, volume);
    }

    private static (IMyRefinery Block, FakeInventory Input) Refinery(string name, string customData, object construct)
    {
        var input = new FakeInventory(7.5).Add(SharedTests.Stone, 10000);
        input.Accepted.AddRange(new[] { SharedTests.Iron, SharedTests.Gold, SharedTests.Uranium, SharedTests.Stone });
        return (Fake.Create<IMyRefinery>(m =>
        {
            AddCommon(m, name, construct);
            m["get_CustomData"] = _ => customData;
            m["get_InputInventory"] = _ => input;
            m["get_UseConveyorSystem"] = _ => true;
            m["get_IsWorking"] = _ => true;
        }), input);
    }

    private static IMyTerminalBlock Container(string name, FakeInventory inventory, object construct)
    {
        return Fake.Create<IMyCargoContainer>(m =>
        {
            AddCommon(m, name, construct);
            m["GetInventory"] = _ => inventory;
        });
    }

    private static void AddCommon(Dictionary<string, Func<object[], object>> members, string name, object construct)
    {
        members["get_CustomName"] = _ => name;
        // The programmable block belongs to the station, which has every block except "Docked".
        members["IsSameConstructAs"] = _ => name != "Docked";
    }
}
