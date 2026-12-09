using Content.Shared.CartridgeLoader;
using Content.Shared.Imperial.Newscaster;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.Imperial.Ntos;

/// <summary>
/// /datum/computer_file/program: программа NtOS, которую можно скачать загрузчиком NTNet.
/// В SS14 это картридж КПК; size — сколько места занимает, access — без какого доступа не скачать.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ImperialNtosProgramComponent : Component
{
    [DataField]
    public int Size = 1;

    /// <summary>download_access: нужен хоть один из этих доступов.</summary>
    [DataField]
    public List<string> Access = new();

    [DataField]
    public LocId? Description;

    /// <summary>Категория в загрузчике (program_flags / category TG).</summary>
    [DataField]
    public string Category = "Misc";
}

/// <summary>ntdownloader.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ImperialNtosDownloaderComponent : Component;

/// <summary>newscasterapp: газета в КПК.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ImperialNtosNewsComponent : Component
{
    [ViewVariables]
    public int? Viewing;
}

/// <summary>bounty_board: доска заказов в КПК.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ImperialNtosBountyComponent : Component;

/// <summary>atmosscan: состав воздуха вокруг.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ImperialNtosAtmosScanComponent : Component;

/// <summary>jobmanagement: открыть и закрыть места должностей.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ImperialNtosJobsComponent : Component
{
    [DataField]
    public List<string> Access = new() { "HeadOfPersonnel", "Captain" };

    /// <summary>Эти должности программа не трогает (blacklisted TG: главы и ИИ).</summary>
    [DataField]
    public List<string> Blacklist = new() { "Captain", "HeadOfPersonnel", "HeadOfSecurity", "ChiefEngineer", "ChiefMedicalOfficer", "ResearchDirector", "Quartermaster", "StationAi", "Borg" };
}

[Serializable, NetSerializable]
public sealed class ImperialNtosProgramEntry
{
    public string Id = string.Empty;
    public string Name = string.Empty;
    public string Description = string.Empty;
    public string Category = string.Empty;
    public int Size;
    public bool Installed;
    public bool Allowed;
}

[Serializable, NetSerializable]
public sealed class ImperialNtosDownloaderUiState(List<ImperialNtosProgramEntry> programs, int free, int total) : BoundUserInterfaceState
{
    public readonly List<ImperialNtosProgramEntry> Programs = programs;
    public readonly int Free = free;
    public readonly int Total = total;
}

[Serializable, NetSerializable]
public sealed class ImperialNtosDownloadMessage(string program) : CartridgeMessageEvent
{
    public readonly string Program = program;
}

[Serializable, NetSerializable]
public sealed class ImperialNtosNewsUiState(string user, List<ImperialNewsChannelData> channels, int? viewing, ImperialNewsWantedData? wanted) : BoundUserInterfaceState
{
    public readonly string User = user;
    public readonly List<ImperialNewsChannelData> Channels = channels;
    public readonly int? Viewing = viewing;
    public readonly ImperialNewsWantedData? Wanted = wanted;
}

[Serializable, NetSerializable]
public sealed class ImperialNtosNewsViewMessage(int channel) : CartridgeMessageEvent
{
    public readonly int Channel = channel;
}

[Serializable, NetSerializable]
public sealed class ImperialNtosNewsPostMessage(int channel, string text) : CartridgeMessageEvent
{
    public readonly int Channel = channel;
    public readonly string Text = text;
}

[Serializable, NetSerializable]
public sealed class ImperialNtosBountyUiState(string user, int accountId, bool hasAccount, List<ImperialNewsRequestData> requests) : BoundUserInterfaceState
{
    public readonly string User = user;
    public readonly int AccountId = accountId;
    public readonly bool HasAccount = hasAccount;
    public readonly List<ImperialNewsRequestData> Requests = requests;
}

[Serializable, NetSerializable]
public sealed class ImperialNtosBountyMessage(ImperialNewscasterBountyAction action, int request = 0, int applicant = 0, int value = 0, string text = "") : CartridgeMessageEvent
{
    public readonly ImperialNewscasterBountyAction Action = action;
    public readonly int Request = request;
    public readonly int Applicant = applicant;
    public readonly int Value = value;
    public readonly string Text = text;
}

[Serializable, NetSerializable]
public sealed class ImperialNtosGasEntry
{
    public string Gas = string.Empty;
    public float Moles;
    public float Percent;
}

[Serializable, NetSerializable]
public sealed class ImperialNtosAtmosUiState(float pressure, float temperature, List<ImperialNtosGasEntry> gases) : BoundUserInterfaceState
{
    public readonly float Pressure = pressure;
    public readonly float Temperature = temperature;
    public readonly List<ImperialNtosGasEntry> Gases = gases;
}

[Serializable, NetSerializable]
public sealed class ImperialNtosAtmosRefreshMessage : CartridgeMessageEvent;

[Serializable, NetSerializable]
public sealed class ImperialNtosJobEntry
{
    public string Id = string.Empty;
    public string Name = string.Empty;
    public int? Slots;
}

[Serializable, NetSerializable]
public sealed class ImperialNtosJobsUiState(bool authorized, List<ImperialNtosJobEntry> jobs) : BoundUserInterfaceState
{
    public readonly bool Authorized = authorized;
    public readonly List<ImperialNtosJobEntry> Jobs = jobs;
}

[Serializable, NetSerializable]
public sealed class ImperialNtosJobsAdjustMessage(string job, int delta) : CartridgeMessageEvent
{
    public readonly string Job = job;
    public readonly int Delta = delta;
}
