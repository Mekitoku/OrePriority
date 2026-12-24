// ===== Erz-Priorität =====
// Läuft in einem programmierbaren Block auf der Station oder dem Schiff mit den Raffinerien.
// Jede Raffinerie nimmt zuerst ihre eingestellten Erze, danach alle anderen.
//
// Einstellen: mit dem Plugin OrePriority im Terminal der Raffinerie, oder von Hand
// in den "Benutzerdefinierten Daten" der Raffinerie:
//   [OrePriority]
//   Ore1=Platin
//   Ore2=Uran
//
// Container mit [X] im Namen werden nicht benutzt.

const int MAX_INSTRUKTIONEN = 20000;
const int MAX_RAFFINERIEN = 5;      // pro Lauf, die übrigen kommen im nächsten dran

readonly List<IMyRefinery> raffinerien = new List<IMyRefinery>();
readonly List<IMyTerminalBlock> lager = new List<IMyTerminalBlock>();
readonly RefineryControl steuerung = new RefineryControl();
int naechste = 0;

public Program()
{
    Runtime.UpdateFrequency = UpdateFrequency.Update100; // 100 Ticks = ca. 1,6 Sekunden
}

public void Main(string argument, UpdateType updateSource)
{
    raffinerien.Clear();
    lager.Clear();
    GridTerminalSystem.GetBlocksOfType(raffinerien, r => r.IsSameConstructAs(Me));
    GridTerminalSystem.GetBlocksOfType(lager, RefineryControl.IsStorage);

    int bearbeitet = 0;
    for (int i = 0; i < raffinerien.Count; i++)
    {
        if (bearbeitet >= MAX_RAFFINERIEN || Runtime.CurrentInstructionCount > MAX_INSTRUKTIONEN)
            break;
        naechste = (naechste + 1) % raffinerien.Count;
        IMyRefinery raffinerie = raffinerien[naechste];
        if (!steuerung.ReadSettings(raffinerie))
            continue;
        steuerung.Run(raffinerie, lager);
        bearbeitet++;
    }

    Anzeige();
}

void Anzeige()
{
    Echo("Erz-Priorität");
    Echo("Raffinerien: " + raffinerien.Count + ", Lager: " + lager.Count + "\n");
    foreach (var r in raffinerien)
    {
        if (Runtime.CurrentInstructionCount > MAX_INSTRUKTIONEN * 2)
            break;
        steuerung.ReadSettings(r);
        string text = "";
        foreach (var erz in steuerung.Wanted)
            text += (text == "" ? "" : ", dann ") + erz.SubtypeId;
        Echo(r.CustomName + ": " + (text == "" ? "keine Priorität" : text));
        if (steuerung.Unknown != null)
            Echo("  UNBEKANNTES ERZ: " + steuerung.Unknown);
    }
}

/// <summary>Connects the settings of a refinery with the blocks of its conveyor network.</summary>
public class RefineryControl
{
    /// <summary>Containers with this text in their name are not touched.</summary>
    public const string IgnoreTag = "[X]";

    readonly OreSorter _sorter = new OreSorter(type => type.GetItemInfo().Volume);
    readonly List<MyItemType> _accepted = new List<MyItemType>();
    readonly List<IMyInventory> _sources = new List<IMyInventory>();
    readonly List<IMyInventory> _storages = new List<IMyInventory>();

    /// <summary>Wanted ores of the last refinery.</summary>
    public readonly List<MyItemType> Wanted = new List<MyItemType>();

    /// <summary>First name in the settings of the last refinery that it does not accept, or null.</summary>
    public string Unknown;

    public static bool IsStorage(IMyTerminalBlock block)
    {
        return (block is IMyCargoContainer || block is IMyShipConnector || block is IMyCollector || block is IMyShipDrill)
            && !block.CustomName.Contains(IgnoreTag);
    }

    /// <summary>Reads the settings. Returns false if there is nothing to do.</summary>
    public bool ReadSettings(IMyRefinery refinery)
    {
        Wanted.Clear();
        Unknown = null;
        string customData = refinery.CustomData;
        if (string.IsNullOrEmpty(customData))
            return false;

        _accepted.Clear();
        foreach (string name in PrioritySettings.Read(customData))
        {
            if (name == "")
                continue;
            if (_accepted.Count == 0)
                refinery.InputInventory.GetAcceptedItems(_accepted);

            MyItemType ore;
            if (!PrioritySettings.TryResolve(name, _accepted, out ore))
                Unknown = Unknown ?? name;
            else if (!Wanted.Contains(ore))
                Wanted.Add(ore);
        }
        return Wanted.Count > 0;
    }

    /// <summary>Call this after ReadSettings returned true.</summary>
    public void Run(IMyRefinery refinery, List<IMyTerminalBlock> storageBlocks)
    {
        _sources.Clear();
        _storages.Clear();
        if (refinery.UseConveyorSystem && refinery.IsWorking)
        {
            foreach (IMyTerminalBlock block in storageBlocks)
            {
                IMyInventory inventory = block.GetInventory(0);
                if (inventory == null)
                    continue;
                _sources.Add(inventory);
                // Docked ships may give ore, but they do not get any.
                if (block is IMyCargoContainer && block.IsSameConstructAs(refinery))
                    _storages.Add(inventory);
            }
        }
        _sorter.Run(refinery.InputInventory, Wanted, _sources, _storages);
    }
}

/// <summary>
/// Keeps the wanted ores in the first slots of a refinery and refills them in time.
/// A refinery always works on its first slot. All other ores stay behind the wanted ones,
/// so it continues with them as soon as no wanted ore is left.
/// </summary>
public class OreSorter
{
    // Share of the inventory that is filled with wanted ore. The game itself fills up to 60 %.
    const double TargetFill = 0.4;
    const double RefillBelow = 0.2;

    readonly Func<MyItemType, double> _getVolume;
    readonly List<MyInventoryItem> _items = new List<MyInventoryItem>();
    readonly List<IMyInventory> _reachable = new List<IMyInventory>();

    /// <param name="getVolume">Volume of one unit in the same measure as the volume of the inventories.</param>
    public OreSorter(Func<MyItemType, double> getVolume)
    {
        _getVolume = getVolume;
    }

    /// <param name="input">Input inventory of the refinery.</param>
    /// <param name="wanted">Wanted ores, the most important one first.</param>
    /// <param name="sources">Inventories to take ore from, empty if the refinery must not use conveyors.</param>
    /// <param name="storages">Inventories that may take other ores if the refinery is full.</param>
    public void Run(IMyInventory input, List<MyItemType> wanted, List<IMyInventory> sources, List<IMyInventory> storages)
    {
        if (sources.Count > 0)
            Refill(input, wanted, sources, storages);
        Arrange(input, wanted);
    }

    void Refill(IMyInventory input, List<MyItemType> wanted, List<IMyInventory> sources, List<IMyInventory> storages)
    {
        double capacity = (double)input.MaxVolume;
        double filled = 0;
        for (int i = 0; i < wanted.Count; i++)
        {
            MyItemType ore = wanted[i];
            double volume = _getVolume(ore);
            if (volume <= 0)
                continue;

            filled += (double)input.GetItemAmount(ore) * volume;
            if (filled >= capacity * RefillBelow)
                return;

            double available = FindSources(input, ore, sources) * volume;
            double needed = Math.Min(capacity * TargetFill - filled, available);
            if (needed <= 0)
                continue;

            double missing = needed - ((double)input.MaxVolume - (double)input.CurrentVolume);
            if (missing > 0)
                MakeRoom(input, wanted, i, missing, storages);
            filled += Pull(input, ore, needed / volume) * volume;
        }
    }

    double FindSources(IMyInventory input, MyItemType ore, List<IMyInventory> sources)
    {
        _reachable.Clear();
        double available = 0;
        foreach (IMyInventory source in sources)
        {
            double amount = (double)source.GetItemAmount(ore);
            if (amount > 0 && source.CanTransferItemTo(input, ore))
            {
                _reachable.Add(source);
                available += amount;
            }
        }
        return available;
    }

    double Pull(IMyInventory input, MyItemType ore, double amount)
    {
        double pulled = 0;
        foreach (IMyInventory source in _reachable)
        {
            _items.Clear();
            source.GetItems(_items);
            foreach (MyInventoryItem item in _items)
            {
                if (item.Type != ore)
                    continue;
                pulled += Move(source, input, item, amount - pulled);
                if (amount - pulled < 0.01 || input.IsFull)
                    return pulled;
            }
        }
        return pulled;
    }

    /// <summary>Moves less important ores back to the storage, the last slot first.</summary>
    void MakeRoom(IMyInventory input, List<MyItemType> wanted, int current, double volume, List<IMyInventory> storages)
    {
        var items = new List<MyInventoryItem>();
        input.GetItems(items);
        for (int i = items.Count - 1; i >= 0 && volume > 0; i--)
        {
            MyInventoryItem item = items[i];
            double unit = _getVolume(item.Type);
            int rank = wanted.IndexOf(item.Type);
            if (unit <= 0 || (rank >= 0 && rank <= current))
                continue;

            // Containers that already have this ore come first, so nothing gets mixed up.
            double left = Math.Min((double)item.Amount, volume / unit);
            double moved = Store(input, item, left, storages, true);
            if (left - moved > 0.01)
                moved += Store(input, item, left - moved, storages, false);
            volume -= moved * unit;
        }
    }

    static double Store(IMyInventory input, MyInventoryItem item, double amount, List<IMyInventory> storages, bool withSameOre)
    {
        double moved = 0;
        foreach (IMyInventory storage in storages)
        {
            if (amount - moved < 0.01)
                break;
            if (storage.IsFull || (storage.GetItemAmount(item.Type) > 0) != withSameOre)
                continue;
            moved += Move(input, storage, item, amount - moved);
        }
        return moved;
    }

    /// <summary>Returns the amount that really arrived. The game moves less if there is no room.</summary>
    static double Move(IMyInventory from, IMyInventory to, MyInventoryItem item, double amount)
    {
        MyFixedPoint before = to.GetItemAmount(item.Type);
        from.TransferItemTo(to, item, MyFixedPoint.Min(item.Amount, (MyFixedPoint)amount));
        return (double)(to.GetItemAmount(item.Type) - before);
    }

    void Arrange(IMyInventory input, List<MyItemType> wanted)
    {
        int position = 0;
        foreach (MyItemType ore in wanted)
        {
            while (true)
            {
                int index = Find(input, ore, position);
                if (index < 0)
                    break;
                // The slots swap their content, because the first one has a different ore.
                if (index != position && !input.TransferItemTo(input, index, position))
                    return;
                position++;
            }
        }
    }

    int Find(IMyInventory input, MyItemType ore, int start)
    {
        _items.Clear();
        input.GetItems(_items);
        for (int i = start; i < _items.Count; i++)
        {
            if (_items[i].Type == ore)
                return i;
        }
        return -1;
    }
}

/// <summary>Reads and writes the wanted ores of a refinery in its Custom Data. Other text is kept.</summary>
public static class PrioritySettings
{
    public const int Slots = 2;
    const string Header = "[OrePriority]";
    const string OreType = "MyObjectBuilder_Ore";

    // German names, so that they can be typed by hand.
    static readonly Dictionary<string, string> Aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        { "Eisen", "Iron" }, { "Kobalt", "Cobalt" }, { "Silizium", "Silicon" }, { "Silber", "Silver" },
        { "Platin", "Platinum" }, { "Uran", "Uranium" }, { "Stein", "Stone" }, { "Schrott", "Scrap" }
    };

    /// <summary>Returns one name per slot, an empty text for a slot without an ore.</summary>
    public static string[] Read(string customData)
    {
        var names = new string[Slots];
        for (int i = 0; i < Slots; i++)
            names[i] = "";

        bool inside = false;
        foreach (string raw in SplitLines(customData))
        {
            string line = raw.Trim();
            if (IsSectionStart(line))
                inside = IsHeader(line);
            else if (inside)
            {
                int slot = GetSlot(line);
                if (slot >= 0)
                    names[slot] = line.Substring(line.IndexOf('=') + 1).Trim();
            }
        }
        return names;
    }

    /// <summary>Returns the text with the new names. Without any name the section is removed.</summary>
    public static string Write(string customData, string[] names)
    {
        var lines = new List<string>();
        int position = -1;
        bool inside = false;
        foreach (string raw in SplitLines(customData))
        {
            string line = raw.Trim();
            if (IsSectionStart(line))
            {
                inside = IsHeader(line);
                if (inside && position < 0)
                    position = lines.Count;
            }
            if (!inside || (!IsHeader(line) && GetSlot(line) < 0))
                lines.Add(raw);
        }

        var section = new List<string>();
        for (int i = 0; i < Slots; i++)
        {
            if (!string.IsNullOrEmpty(names[i]))
                section.Add("Ore" + (i + 1) + "=" + names[i]);
        }
        if (section.Count > 0)
        {
            section.Insert(0, Header);
            if (position < 0)
            {
                if (lines.Count == 1 && lines[0] == "")
                    lines.Clear();
                position = lines.Count;
            }
            lines.InsertRange(position, section);
        }
        return string.Join("\n", lines);
    }

    /// <summary>Finds the ore for a name. Returns false if the refinery does not accept it.</summary>
    public static bool TryResolve(string name, List<MyItemType> accepted, out MyItemType ore)
    {
        ore = default(MyItemType);
        if (string.IsNullOrEmpty(name))
            return false;

        string subtype;
        if (!Aliases.TryGetValue(name, out subtype))
            subtype = name;
        foreach (MyItemType type in accepted)
        {
            if (IsOre(type) && type.SubtypeId.Equals(subtype, StringComparison.OrdinalIgnoreCase))
            {
                ore = type;
                return true;
            }
        }
        return false;
    }

    public static bool IsOre(MyItemType type)
    {
        return type.TypeId == OreType;
    }

    static string[] SplitLines(string text)
    {
        return (text ?? "").Replace("\r\n", "\n").Split('\n');
    }

    static bool IsHeader(string line)
    {
        return line.Equals(Header, StringComparison.OrdinalIgnoreCase);
    }

    static bool IsSectionStart(string line)
    {
        return line.StartsWith("[") || line.StartsWith("---");
    }

    static int GetSlot(string line)
    {
        for (int i = 0; i < Slots; i++)
        {
            string key = "Ore" + (i + 1);
            int equals = line.IndexOf('=');
            if (equals > 0 && line.Substring(0, equals).Trim().Equals(key, StringComparison.OrdinalIgnoreCase))
                return i;
        }
        return -1;
    }
}
