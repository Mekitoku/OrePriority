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
