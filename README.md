# Ore Priority

Lets you choose up to two ores per refinery that are refined first in Space Engineers 1. As long as one of them is available the refinery works on it, then it continues with all other ores.

It has two parts that share the same logic:

| Part | What it does |
|---|---|
| Client plugin for [Pulsar](https://github.com/SpaceGT/Pulsar) | Two drop-down lists in the terminal of every refinery. In single player and as host it also sorts the ores. |
| Script for a programmable block | Sorts the ores on servers. There a client does not know the inventories while the terminal is closed. |

## Settings

They are stored in the Custom Data of the refinery, so all players share them and they work without the plugin too:

```
[OrePriority]
Ore1=Platinum
Ore2=Uranium
```

Names: Iron, Nickel, Cobalt, Silicon, Silver, Gold, Platinum, Uranium, Magnesium, Stone, Scrap or the subtype of a modded ore. German names work as well.

## Behaviour

- A refinery works on its first slot. The wanted ores are moved there.
- If wanted ore fills less than 20 % of the refinery it is refilled up to 40 % from containers, connectors, collectors and drills in the conveyor network, also from docked ships.
- If the refinery is full, other ores go back to a container of the same ship or station.
- With "use conveyor system" turned off only the order inside the refinery changes.
- Containers with `[X]` in their name are not touched by this logic. The game itself still takes ore from them.
- Ore that is already inside another refinery is not taken away from it.
- The script controls the refineries of its own ship or station, not those of docked ships.

## Build

```
dotnet build ClientPlugin -c Release
powershell -ExecutionPolicy Bypass -File build-script.ps1
dotnet run --project Tests
```

- Copy `ClientPlugin\bin\Release\net472\OrePriority.dll` to `<Pulsar>\Legacy\Local\`.
- Copy `Script\Script.cs` to `%AppData%\SpaceEngineers\IngameScripts\local\ErzPrioritaet\`.

The script is made from `Script\Program.cs` and the parts of `Shared` between the `<script>` markers. The tests compile it with the script compiler and the allowed list of the game and run it with simulated blocks. After an error the plugin turns itself off, the reason is in the game log, marked with `[OrePriority]`.

## License

[MIT](LICENSE)
