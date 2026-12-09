using Content.Shared.Imperial.Exodrone;

namespace Content.Server.Imperial.Exodrone;

/// <summary>/obj/item/exodrone: дальний полуавтономный дрон-исследователь.</summary>
[RegisterComponent]
public sealed partial class ImperialExodroneComponent : Component
{
    public const int CargoSlots = 6;
    public const int LogSize = 15;
    public const string CargoContainer = "exodrone_cargo";

    [ViewVariables]
    public ImperialExodroneStatus Status = ImperialExodroneStatus.Idle;

    /// <summary>Перехвачен консолью — другие консоли им управлять не могут.</summary>
    [ViewVariables]
    public EntityUid? Controller;

    /// <summary>location: id места, null — станция.</summary>
    [ViewVariables]
    public int? Location;

    /// <summary>travel_target: id места, null — возвращение на станцию.</summary>
    [ViewVariables]
    public int? TravelTarget;

    [ViewVariables]
    public TimeSpan TravelTime;

    [ViewVariables]
    public TimeSpan TravelEnd;

    [ViewVariables]
    public TimeSpan BusyEnd;

    [ViewVariables]
    public string BusyMessage = string.Empty;

    /// <summary>Что сделать по окончании занятости: досдать ресурс или перейти к узлу приключения.</summary>
    [ViewVariables]
    public Action? BusyFinished;

    [ViewVariables]
    public List<string> Log = new();

    [ViewVariables]
    public List<string> Tools = new();

    /// <summary>travel_cost_coeff: секунд полёта на единицу дальности.</summary>
    [ViewVariables]
    public float TravelCoefficient = 25f;

    [ViewVariables]
    public EntityUid? LastPad;

    [DataField]
    public float MaxIntegrity = 100f;

    [ViewVariables]
    public float Integrity = 100f;

    /// <summary>current_event_ui_data: простое событие, ждущее решения.</summary>
    [ViewVariables]
    public ImperialExoEventInstance? CurrentEvent;

    [ViewVariables]
    public ImperialExoAdventure? Adventure;
}

/// <summary>/obj/machinery/exodrone_launcher: площадка запуска с топливной гранулой.</summary>
[RegisterComponent]
public sealed partial class ImperialExodroneLauncherComponent : Component
{
    public const string FuelContainer = "exodrone_fuel";
}

/// <summary>/obj/item/fuel_pellet.</summary>
[RegisterComponent]
public sealed partial class ImperialExodroneFuelComponent : Component
{
    /// <summary>basic, advanced или exotic.</summary>
    [DataField]
    public string FuelType = "basic";

    /// <summary>BASIC_FUEL_TIME_COST и т. п.: секунд полёта на единицу дальности.</summary>
    [DataField]
    public float Coefficient = 25f;

    [DataField]
    public int Uses = 5;
}

/// <summary>/obj/machinery/exoscanner: антенна сканера.</summary>
[RegisterComponent]
public sealed partial class ImperialExoscannerComponent : Component
{
    [DataField]
    public float Power = 1f;
}

/// <summary>/obj/machinery/computer/exodrone_control_console.</summary>
[RegisterComponent]
public sealed partial class ImperialExodroneConsoleComponent : Component
{
    [ViewVariables]
    public EntityUid? Drone;

    [ViewVariables]
    public bool SignalLost;
}

/// <summary>/obj/machinery/computer/exoscanner_control.</summary>
[RegisterComponent]
public sealed partial class ImperialExoscannerConsoleComponent : Component
{
    [ViewVariables]
    public int? SelectedSite;

    [ViewVariables]
    public bool Failed;
}
