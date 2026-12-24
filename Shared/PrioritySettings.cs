using System;
using System.Collections.Generic;
using VRage.Game.ModAPI.Ingame;

namespace OrePriority
{
    // Everything between the two markers is also part of the script for the programmable block (C# 6 only).
    // <script>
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
    // </script>
}
