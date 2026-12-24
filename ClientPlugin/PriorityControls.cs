using System.Collections.Generic;
using System.Linq;
using Sandbox;
using Sandbox.Game.Entities.Cube;
using Sandbox.Game.Gui;
using Sandbox.ModAPI.Interfaces.Terminal;
using VRage;
using VRage.Game;
using VRage.Game.ModAPI.Ingame;
using VRage.ModAPI;
using VRage.Utils;
using IMyInventory = VRage.Game.ModAPI.Ingame.IMyInventory;
using IMyTerminalBlock = Sandbox.ModAPI.IMyTerminalBlock;

namespace OrePriority
{
    /// <summary>Two drop-down lists in the terminal of every refinery.</summary>
    public class PriorityControls
    {
        private const long None = 0;

        private readonly IMyTerminalControl[] _controls;

        public PriorityControls()
        {
            bool german = MySandboxGame.Config?.Language == MyLanguagesEnum.German;
            string tooltip = german
                ? "Dieses Erz wird zuerst verarbeitet, solange es da ist.\nAuf Servern muss dafür das Skript OrePriority in einem programmierbaren Block laufen."
                : "This ore is refined first as long as it is available.\nOn servers this needs the script OrePriority in a programmable block.";
            MyStringId none = MyStringId.GetOrCompute(german ? "Keine" : "None");

            _controls = new IMyTerminalControl[PrioritySettings.Slots];
            for (int i = 0; i < _controls.Length; i++)
            {
                string title = (german ? "Erz-Priorität " : "Ore priority ") + (i + 1);
                _controls[i] = Create(i, title, tooltip, none);
            }
        }

        /// <summary>Handler for the event that the game raises when it builds the terminal of a block.</summary>
        public void AddTo(IMyTerminalBlock block, List<IMyTerminalControl> controls)
        {
            if (block is MyRefinery)
                controls.AddRange(_controls);
        }

        private static IMyTerminalControl Create(int slot, string title, string tooltip, MyStringId none)
        {
            return new MyTerminalControlCombobox<MyRefinery>("OrePriority" + (slot + 1),
                MyStringId.GetOrCompute(title), MyStringId.GetOrCompute(tooltip))
            {
                ComboBoxContentWithBlock = (block, items) => FillList(block, items, none),
                Getter = block => GetOre(block, slot),
                Setter = (block, key) => SetOre(block, slot, key)
            };
        }

        private static void FillList(MyRefinery block, ICollection<MyTerminalControlComboBoxItem> items, MyStringId none)
        {
            items.Add(new MyTerminalControlComboBoxItem { Key = None, Value = none });
            foreach (var ore in GetOres(block)
                .Select(type => new { Key = GetKey(type), Name = GetDisplayName(type) })
                .OrderBy(ore => ore.Name))
            {
                items.Add(new MyTerminalControlComboBoxItem { Key = ore.Key, Value = MyStringId.GetOrCompute(ore.Name) });
            }
        }

        private static long GetOre(MyRefinery block, int slot)
        {
            string name = PrioritySettings.Read(block.CustomData)[slot];
            return PrioritySettings.TryResolve(name, GetOres(block), out MyItemType ore) ? GetKey(ore) : None;
        }

        private static void SetOre(MyRefinery block, int slot, long key)
        {
            string name = "";
            if (key != None)
            {
                // With several selected blocks some of them may not accept this ore.
                List<MyItemType> matches = GetOres(block).Where(type => GetKey(type) == key).ToList();
                if (matches.Count == 0)
                    return;
                name = matches[0].SubtypeId;
            }

            // The game sends the Custom Data to the server and to all players.
            string[] names = PrioritySettings.Read(block.CustomData);
            names[slot] = name;
            block.CustomData = PrioritySettings.Write(block.CustomData, names);
        }

        private static List<MyItemType> GetOres(MyRefinery block)
        {
            var types = new List<MyItemType>();
            ((IMyInventory)block.InputInventory)?.GetAcceptedItems(types, PrioritySettings.IsOre);
            return types;
        }

        /// <summary>The same ore has the same key in all refineries, also if they accept different ores.</summary>
        private static long GetKey(MyItemType type)
        {
            return (int)MyStringHash.GetOrCompute(type.SubtypeId);
        }

        private static string GetDisplayName(MyItemType type)
        {
            return Sandbox.Definitions.MyDefinitionManager.Static.TryGetPhysicalItemDefinition((MyDefinitionId)type, out var definition)
                ? definition.DisplayNameText
                : type.SubtypeId;
        }
    }
}
