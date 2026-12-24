using System;
using System.Collections.Generic;
using VRage;
using VRage.Game.ModAPI.Ingame;

namespace OrePriority
{
    // <script>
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
    // </script>
}
