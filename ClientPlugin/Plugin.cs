using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Cube;
using Sandbox.Game.Gui;
using Sandbox.Game.Multiplayer;
using Sandbox.Game.World;
using VRage.Plugins;
using VRage.Utils;
using IMyRefinery = Sandbox.ModAPI.Ingame.IMyRefinery;
using IMyTerminalBlock = Sandbox.ModAPI.Ingame.IMyTerminalBlock;

namespace OrePriority
{
    /// <summary>
    /// Adds the ore priority to the terminal of refineries. In single player and as host the plugin
    /// also sorts the ores. On a server only the server can do this, so there the script does it.
    /// </summary>
    public class Plugin : IPlugin
    {
        private const int Interval = 100;

        private readonly RefineryControl _control = new RefineryControl();
        private readonly List<MyRefinery> _refineries = new List<MyRefinery>();
        private readonly List<IMyTerminalBlock> _storages = new List<IMyTerminalBlock>();
        private PriorityControls _controls;
        private MyTerminalControls _terminal;
        private int _countdown = Interval;
        private bool _disabled;

        public void Init(object gameInstance)
        {
            Log("Loaded");
        }

        public void Update()
        {
            if (_disabled)
                return;

            try
            {
                Attach(MyTerminalControls.Static);

                if (--_countdown > 0)
                    return;
                _countdown = Interval;
                if (MySession.Static != null && MySession.Static.Ready && Sync.IsServer && !MySandboxGame.IsPaused)
                    SortAll();
            }
            catch (Exception e)
            {
                // Turns the plugin off instead of crashing the game, for example after a game update.
                _disabled = true;
                Log("Disabled because of an error: " + e);
            }
        }

        public void Dispose()
        {
            Attach(null);
        }

        /// <summary>The game creates a new object with every world.</summary>
        private void Attach(MyTerminalControls terminal)
        {
            if (ReferenceEquals(terminal, _terminal))
                return;

            if (_terminal != null)
                _terminal.CustomControlGetter -= _controls.AddTo;
            _terminal = terminal;
            if (terminal == null)
                return;

            _controls = new PriorityControls();
            terminal.CustomControlGetter += _controls.AddTo;
        }

        private void SortAll()
        {
            _refineries.Clear();
            foreach (MyCubeGrid grid in MyEntities.GetEntities().OfType<MyCubeGrid>())
            {
                if (!grid.MarkedForClose && !grid.IsPreview)
                    _refineries.AddRange(grid.GetFatBlocks().OfType<MyRefinery>());
            }

            foreach (MyRefinery refinery in _refineries)
            {
                IMyRefinery block = refinery;
                if (refinery.MarkedForClose || !_control.ReadSettings(block))
                    continue;

                _storages.Clear();
                var system = refinery.CubeGrid.GridSystems?.TerminalSystem;
                if (system != null)
                    _storages.AddRange(system.Blocks.Where(RefineryControl.IsStorage));
                _control.Run(block, _storages);
            }
        }

        private static void Log(string text)
        {
            MyLog.Default?.WriteLineAndConsole("[OrePriority] " + text);
        }
    }
}
