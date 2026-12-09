using Robust.Shared.Serialization;

namespace Content.Shared.Imperial.Exodrone;

[Serializable, NetSerializable]
public enum ImperialExodroneConsoleUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum ImperialExoscannerConsoleUiKey : byte
{
    Key,
}

/// <summary>code/__DEFINES/adventure.dm: состояния дрона.</summary>
[Serializable, NetSerializable]
public enum ImperialExodroneStatus : byte
{
    /// <summary>На станции: можно менять инструменты.</summary>
    Idle,

    /// <summary>Летит к месту или обратно.</summary>
    Travel,

    /// <summary>Занят действием события или приключения.</summary>
    Busy,

    /// <summary>На месте: исследует или в простом событии.</summary>
    Exploration,

    /// <summary>Проходит приключение.</summary>
    Adventure,
}

[Serializable, NetSerializable]
public enum ImperialExodroneVisuals : byte
{
    Fuel,
}

/// <summary>site_data(): место для исследования.</summary>
[Serializable, NetSerializable]
public sealed class ImperialExoSiteData
{
    public int Id;
    public string Name = string.Empty;
    public string Coordinates = string.Empty;
    public string Description = string.Empty;
    public int Distance;
    public bool Revealed;
    public bool PointScanComplete;
    public bool DeepScanComplete;
    /// <summary>Полосы сканера: известны после точечного сканирования.</summary>
    public Dictionary<string, int> Bands = new();
    /// <summary>Повторно доступные события на месте: id → имя.</summary>
    public List<ImperialExoNamed> Events = new();
}

[Serializable, NetSerializable]
public sealed class ImperialExoNamed
{
    public string Id = string.Empty;
    public string Name = string.Empty;
}

[Serializable, NetSerializable]
public sealed class ImperialExoDroneEntry
{
    public NetEntity Drone;
    public string Name = string.Empty;
    public bool Controlled;
    public string Description = string.Empty;
}

[Serializable, NetSerializable]
public sealed class ImperialExoCargoEntry
{
    /// <summary>tool, cargo или empty.</summary>
    public string Type = string.Empty;
    public string Name = string.Empty;
    public NetEntity? Entity;
}

[Serializable, NetSerializable]
public sealed class ImperialExoEventData
{
    public string Image = string.Empty;
    public string Description = string.Empty;
    public bool ActionEnabled;
    public string ActionText = string.Empty;
    public bool Skippable;
    public string IgnoreText = string.Empty;
}

[Serializable, NetSerializable]
public sealed class ImperialExoAdventureData
{
    public string Description = string.Empty;
    public string? Image;
    public List<ImperialExoNamed> Choices = new();
}

/// <summary>ui_data() консоли управления дронами (ExodroneConsole.tsx).</summary>
[Serializable, NetSerializable]
public sealed class ImperialExodroneConsoleState : BoundUserInterfaceState
{
    public bool SignalLost;
    public bool HasDrone;
    public List<ImperialExoDroneEntry> AllDrones = new();
    public List<ImperialExoNamed> AllTools = new();
    public List<string> AllBands = new();

    public ImperialExodroneStatus Status;
    public string DroneName = string.Empty;
    public float Integrity;
    public float MaxIntegrity;
    public List<string> Log = new();
    public bool Configurable;
    public List<ImperialExoCargoEntry> Cargo = new();
    public float TravelCoefficient;
    public bool CanTravel;
    public string TravelError = string.Empty;
    public List<ImperialExoSiteData> Sites = new();
    public ImperialExoSiteData? Site;
    public ImperialExoEventData? Event;
    public TimeSpan TravelTime;
    public TimeSpan TravelEnd;
    public TimeSpan WaitEnd;
    public string WaitMessage = string.Empty;
    public ImperialExoAdventureData? Adventure;
}

/// <summary>ui_data() консоли сканеров (ExoscannerConsole.tsx).</summary>
[Serializable, NetSerializable]
public sealed class ImperialExoscannerConsoleState : BoundUserInterfaceState
{
    public bool Failed;
    public int? SelectedSite;
    public ImperialExoSiteData? SiteData;
    public float ScanPower;
    public TimeSpan PointScanEta;
    public TimeSpan DeepScanEta;
    public TimeSpan WideScanEta;
    public List<ImperialExoSiteData> PossibleSites = new();
    public List<string> ScanConditions = new();
    public bool ScanInProgress;
    public TimeSpan ScanEnd;
    public float CurrentScanPower;
    public string ScanDescription = string.Empty;
    public List<string> AllBands = new();
    public int Dishes;
}

[Serializable, NetSerializable]
public sealed class ImperialExodroneActionMessage(string action, string argument = "", NetEntity? target = null) : BoundUserInterfaceMessage
{
    public readonly string Action = action;
    public readonly string Argument = argument;
    public readonly NetEntity? Target = target;
}

[Serializable, NetSerializable]
public sealed class ImperialExoscannerActionMessage(string action, int site = -1) : BoundUserInterfaceMessage
{
    public readonly string Action = action;
    public readonly int Site = site;
}
