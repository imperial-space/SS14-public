using Content.Shared.CartridgeLoader;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared.Imperial.Ntos;

/// <summary>Ноутбук или планшет NtOS: свой список программ, без привязки к ID как у КПК.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ImperialNtosDeviceComponent : Component
{
    /// <summary>Спрайт: состояние экрана поверх корпуса.</summary>
    [DataField]
    public string ScreenState = "menu";
}

[Serializable, NetSerializable]
public enum ImperialNtosDeviceUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum ImperialNtosDeviceVisuals : byte
{
    Open,
}

// ───────────── Программы ─────────────

/// <summary>alarm.dm: тревоги станции.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ImperialNtosAlarmsComponent : Component;

/// <summary>sm_monitor.dm: мониторинг суперматерии.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ImperialNtosSupermatterComponent : Component
{
    [ViewVariables]
    public NetEntity? Selected;
}

/// <summary>robocontrol.dm: боты станции.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ImperialNtosBotsComponent : Component;

/// <summary>borg_monitor.dm: киборги станции.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ImperialNtosBorgsComponent : Component;

/// <summary>restock_tracker.dm: запасы торгоматов.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ImperialNtosRestockComponent : Component;

/// <summary>arcade.dm: Outbomb Cuban Pete.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ImperialNtosArcadeComponent : Component
{
    [DataField]
    public int StartBossHp = 45;

    [DataField]
    public int StartBossMp = 15;

    [DataField]
    public int StartPlayerHp = 30;

    [DataField]
    public int StartPlayerMp = 10;

    public int BossHp = 45;
    public int BossMp = 15;
    public int PlayerHp = 30;
    public int PlayerMp = 10;
    public int Tickets;
    public bool Active = true;
    public string Status = "«Нанотрейзен» говорит: победители приносят нам деньги.";
    public string BossName = "Прислужник Кубинца Пита";
}

/// <summary>chatroom: NTNet Relay Chat.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ImperialNtosChatComponent : Component
{
    [ViewVariables]
    public int? Channel;

    [ViewVariables]
    public string Username = string.Empty;
}

[Serializable, NetSerializable]
public sealed class ImperialNtosAlarmEntry
{
    public string Category = string.Empty;
    public string Name = string.Empty;
    public bool Danger;
}

[Serializable, NetSerializable]
public sealed class ImperialNtosAlarmsUiState(List<ImperialNtosAlarmEntry> alarms) : BoundUserInterfaceState
{
    public readonly List<ImperialNtosAlarmEntry> Alarms = alarms;
}

[Serializable, NetSerializable]
public sealed class ImperialNtosSupermatterEntry
{
    public NetEntity Entity;
    public string Name = string.Empty;
    public string Location = string.Empty;
    public float Integrity;
    public bool Active;
    public float Pressure;
    public float Temperature;
    public List<ImperialNtosGasEntry> Gases = new();
}

[Serializable, NetSerializable]
public sealed class ImperialNtosSupermatterUiState(List<ImperialNtosSupermatterEntry> crystals, NetEntity? selected) : BoundUserInterfaceState
{
    public readonly List<ImperialNtosSupermatterEntry> Crystals = crystals;
    public readonly NetEntity? Selected = selected;
}

[Serializable, NetSerializable]
public sealed class ImperialNtosSupermatterSelectMessage(NetEntity? crystal) : CartridgeMessageEvent
{
    public readonly NetEntity? Crystal = crystal;
}

[Serializable, NetSerializable]
public sealed class ImperialNtosUnitEntry
{
    public NetEntity Entity;
    public string Name = string.Empty;
    public string Location = string.Empty;
    public string Status = string.Empty;
    public float? Charge;
    public bool Ok = true;
}

[Serializable, NetSerializable]
public sealed class ImperialNtosUnitsUiState(List<ImperialNtosUnitEntry> units) : BoundUserInterfaceState
{
    public readonly List<ImperialNtosUnitEntry> Units = units;
}

/// <summary>borg_monitor: отправить сообщение киборгу.</summary>
[Serializable, NetSerializable]
public sealed class ImperialNtosBorgMessage(NetEntity borg, string text) : CartridgeMessageEvent
{
    public readonly NetEntity Borg = borg;
    public readonly string Text = text;
}

[Serializable, NetSerializable]
public sealed class ImperialNtosRefreshMessage : CartridgeMessageEvent;

[Serializable, NetSerializable]
public sealed class ImperialNtosArcadeUiState(int bossHp, int bossMp, int playerHp, int playerMp, int tickets, bool active, string status, string bossName) : BoundUserInterfaceState
{
    public readonly int BossHp = bossHp;
    public readonly int BossMp = bossMp;
    public readonly int PlayerHp = playerHp;
    public readonly int PlayerMp = playerMp;
    public readonly int Tickets = tickets;
    public readonly bool Active = active;
    public readonly string Status = status;
    public readonly string BossName = bossName;
}

[Serializable, NetSerializable]
public sealed class ImperialNtosArcadeMessage(string action) : CartridgeMessageEvent
{
    public readonly string Action = action;
}

[Serializable, NetSerializable]
public sealed class ImperialNtosChatChannelEntry
{
    public int Id;
    public string Title = string.Empty;
    public int Members;
    public bool Joined;
    public bool Password;
}

[Serializable, NetSerializable]
public sealed class ImperialNtosChatUiState(string username, List<ImperialNtosChatChannelEntry> channels, int? active, List<string> messages, List<string> members, bool isOperator) : BoundUserInterfaceState
{
    public readonly string Username = username;
    public readonly List<ImperialNtosChatChannelEntry> Channels = channels;
    public readonly int? Active = active;
    public readonly List<string> Messages = messages;
    public readonly List<string> Members = members;
    public readonly bool IsOperator = isOperator;
}

[Serializable, NetSerializable]
public sealed class ImperialNtosChatMessage(string action, int channel = 0, string text = "") : CartridgeMessageEvent
{
    public readonly string Action = action;
    public readonly int Channel = channel;
    public readonly string Text = text;
}
