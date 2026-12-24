using System;
using System.Collections.Generic;
using Sandbox.ModAPI.Ingame;
using VRage.Game.ModAPI.Ingame;

namespace OrePriority
{
    // <script>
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
    // </script>
}
