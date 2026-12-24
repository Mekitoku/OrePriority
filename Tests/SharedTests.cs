using System;
using System.Collections.Generic;
using System.Linq;
using OrePriority;
using VRage.Game;
using VRage.Game.ModAPI.Ingame;
using VRage.ObjectBuilders;

internal static class SharedTests
{
    public static MyItemType Iron, Gold, Uranium, Stone;
    private static readonly List<IMyInventory> Nothing = new List<IMyInventory>();

    public static void Run()
    {
        MyObjectBuilderType.RegisterFromAssembly(typeof(MyObjectBuilder_Ore).Assembly, true);
        Iron = Ore("Iron");
        Gold = Ore("Gold");
        Uranium = Ore("Uranium");
        Stone = Ore("Stone");
        TestSettings();
        TestSorter();
    }

    private static MyItemType Ore(string name) => new MyItemType("MyObjectBuilder_Ore", name);

    private static void TestSettings()
    {
        Program.Check("settings: empty", PrioritySettings.Read("").All(n => n == "") && PrioritySettings.Read(null).Length == 2);

        string text = PrioritySettings.Write("", new[] { "Gold", "Iron" });
        Program.Check("settings: new", text == "[OrePriority]\nOre1=Gold\nOre2=Iron", text);
        Program.Check("settings: read", PrioritySettings.Read(text).SequenceEqual(new[] { "Gold", "Iron" }));
        Program.Check("settings: cleared", PrioritySettings.Write(text, new[] { "", "" }) == "");

        string other = "[A]\nx=1\n[orepriority]\r\n ore1 = Gold \nnote\n[B]\nOre1=no\n---\nfree text";
        Program.Check("settings: other sections ignored", PrioritySettings.Read(other).SequenceEqual(new[] { "Gold", "" }));
        string changed = PrioritySettings.Write(other, new[] { "", "Stone" });
        Program.Check("settings: other text kept",
            changed == "[A]\nx=1\n[OrePriority]\nOre2=Stone\nnote\n[B]\nOre1=no\n---\nfree text", changed);
        string appended = PrioritySettings.Write("hello\nOre1=mine", new[] { "Gold", "" });
        Program.Check("settings: appended", appended == "hello\nOre1=mine\n[OrePriority]\nOre1=Gold", appended);

        var accepted = new List<MyItemType> { new MyItemType("MyObjectBuilder_Ingot", "Iron"), Iron, Gold };
        Program.Check("resolve: German name", PrioritySettings.TryResolve("eisen", accepted, out var ore) && ore == Iron);
        Program.Check("resolve: not accepted", !PrioritySettings.TryResolve("Uranium", accepted, out ore));
    }

    private static void Sort(FakeInventory input, MyItemType[] wanted, FakeInventory[] sources, FakeInventory[] storages = null)
    {
        new OreSorter(_ => FakeInventory.OreVolume).Run(input, wanted.ToList(), sources.ToList<IMyInventory>(),
            (storages ?? sources).ToList<IMyInventory>());
    }

    private static void TestSorter()
    {
        // A refinery holds 7.5 m3, about 20000 kg. 40 % are about 8108 kg.
        var both = new[] { Gold, Uranium };

        var input = new FakeInventory(7.5).Add(Iron, 5000).Add(Uranium, 5000).Add(Gold, 5000);
        Sort(input, both, new FakeInventory[0]);
        Program.Check("order without conveyors", input.Order == "Gold Uranium Iron", input.Order);
        int transfers = input.Transfers;
        Sort(input, both, new FakeInventory[0]);
        Program.Check("nothing to do", input.Transfers == transfers);

        input = new FakeInventory(7.5).Add(Iron, 10000);
        var box = new FakeInventory(400).Add(Iron, 100000).Add(Gold, 50000).Add(Uranium, 50000);
        Sort(input, both, new[] { box });
        Program.Check("first ore fetched", input.Order == "Gold Iron" && Math.Abs(input.Amount(Gold) - 8108) < 2,
            input.Order + " " + input.Amount(Gold));

        input = new FakeInventory(7.5).Add(Iron, 10000);
        box = new FakeInventory(400).Add(Gold, 1000).Add(Uranium, 50000);
        Sort(input, both, new[] { box });
        Program.Check("second ore follows a rest of the first", input.Order == "Gold Uranium Iron" && input.Amount(Gold) == 1000 &&
            Math.Abs(input.Amount(Uranium) - 7108) < 2, input.Order + " " + input.Amount(Uranium));

        input = new FakeInventory(7.5).Add(Iron, 10000);
        box = new FakeInventory(400).Add(Stone, 5000);
        Sort(input, both, new[] { box });
        Program.Check("no wanted ore: others stay", input.Order == "Iron" && input.Amount(Iron) == 10000);

        input = new FakeInventory(7.5).Add(Iron, 20270);
        var empty = new FakeInventory(400);
        var ironBox = new FakeInventory(400).Add(Iron, 5).Add(Gold, 3000);
        Sort(input, both, new[] { empty, ironBox });
        Program.Check("full refinery: room made", input.Order == "Gold Iron" && Math.Abs(input.Amount(Gold) - 3000) < 1 &&
            empty.Items.Count == 0 && ironBox.Amount(Iron) > 2900, input.Order + " " + input.Amount(Gold));

        input = new FakeInventory(7.5).Add(Uranium, 20270);
        box = new FakeInventory(400).Add(Gold, 20000);
        Sort(input, both, new[] { box });
        Program.Check("first ore replaces the second", input.Order == "Gold Uranium", input.Order);

        input = new FakeInventory(7.5).Add(Iron, 20270);
        box = new FakeInventory(400).Add(Gold, 3000);
        Sort(input, both, new[] { box }, new FakeInventory[0]);
        Program.Check("full refinery without storage", input.Amount(Iron) == 20270 && box.Amount(Gold) > 2999);

        input = new FakeInventory(7.5).Add(Iron, 20270);
        box = new FakeInventory(400).Add(Gold, 3000);
        box.Connected = false;
        Sort(input, both, new[] { box });
        Program.Check("not connected: nothing moved", input.Amount(Iron) == 20270);

        // Works through the whole stock like the game does, always from the first slot.
        input = new FakeInventory(7.5).Add(Iron, 12000);
        box = new FakeInventory(400).Add(Uranium, 9000).Add(Gold, 20000).Add(Iron, 5000);
        var used = new List<string>();
        for (int i = 0; i < 200 && input.Items.Count > 0; i++)
        {
            Sort(input, both, new[] { box });
            MyItemType first = input.Items[0].Type;
            if (used.LastOrDefault() != first.SubtypeId)
                used.Add(first.SubtypeId);
            input.Take(first, 500);
        }
        Program.Check("whole stock in order", string.Join(" ", used) == "Gold Uranium Iron", string.Join(" ", used));
    }
}
