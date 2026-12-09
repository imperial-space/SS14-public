using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared.Imperial.Newscaster;

/// <summary>/obj/machinery/newscaster: настенный терминал сети новостей.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ImperialNewscasterComponent : Component
{
    /// <summary>paper_remaining: листы бумаги для печати газет.</summary>
    [DataField]
    public int Paper;

    /// <summary>admin_access: доступ к цензуре (D-notice).</summary>
    [DataField]
    public string AdminAccess = "Library";

    /// <summary>security_access: доступ к ордерам на арест.</summary>
    [DataField]
    public string SecurityAccess = "Security";

    [DataField]
    public string Newspaper = "ImperialNewspaper";

    /// <summary>Здоровье, с которого терминал сломан (integrity_failure 0.25 от 200).</summary>
    [DataField]
    public float BreakDamage = 150f;

    [ViewVariables]
    public TimeSpan? AlertUntil;

    [ViewVariables]
    public int? ViewingChannel;

    [ViewVariables]
    public byte[]? Photo;

    [ViewVariables]
    public bool Broken;

    [DataField]
    public float InteractUsingDoAfterDelay = 4f;
}

/// <summary>/obj/item/newspaper: снимок сети новостей на момент печати.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ImperialNewspaperComponent : Component
{
    [ViewVariables]
    public List<ImperialNewsChannelData> Channels = new();

    [ViewVariables]
    public ImperialNewsWantedData? Wanted;

    [ViewVariables]
    public int Page;

    /// <summary>scribble_page / scribble_text: на одной странице можно написать от руки.</summary>
    [ViewVariables]
    public int? ScribblePage;

    [ViewVariables]
    public string? Scribble;
}

[Serializable, NetSerializable]
public enum ImperialNewscasterUiKey : byte
{
    Key,
    Newspaper,
}

[Serializable, NetSerializable]
public enum ImperialNewscasterVisuals : byte
{
    /// <summary>Off, Normal, Wanted.</summary>
    Screen,
    Alert,
    /// <summary>0..3: трещины по урону.</summary>
    Cracks,
}

[Serializable, NetSerializable]
public enum ImperialNewscasterScreen : byte
{
    Off,
    Normal,
    Wanted,
}

[Serializable, NetSerializable]
public sealed class ImperialNewsCommentData
{
    public string Author = string.Empty;
    public string Body = string.Empty;
    public string Time = string.Empty;
}

[Serializable, NetSerializable]
public sealed class ImperialNewsMessageData
{
    public int Id;
    public string Author = string.Empty;
    public string Body = string.Empty;
    public string Time = string.Empty;
    public bool CensoredBody;
    public bool CensoredAuthor;
    public byte[]? Photo;
    public List<ImperialNewsCommentData> Comments = new();
}

[Serializable, NetSerializable]
public sealed class ImperialNewsChannelData
{
    public int Id;
    public string Name = string.Empty;
    public string Author = string.Empty;
    public string Description = string.Empty;
    public bool Locked;
    public bool Censored;
    public bool AuthorCensored;
    public List<ImperialNewsMessageData> Messages = new();
}

[Serializable, NetSerializable]
public sealed class ImperialNewsWantedData
{
    public bool Active;
    public string Criminal = string.Empty;
    public string Crime = string.Empty;
    public string Author = string.Empty;
    public byte[]? Photo;
}

[Serializable, NetSerializable]
public sealed class ImperialNewsRequestData
{
    public string Owner = string.Empty;
    public int Value;
    public string Description = string.Empty;
    public int AccountId;
    public List<ImperialNewsApplicantData> Applicants = new();
}

[Serializable, NetSerializable]
public sealed class ImperialNewsApplicantData
{
    public string Name = string.Empty;
    public int AccountId;
}

[Serializable, NetSerializable]
public sealed class ImperialNewscasterBuiState : BoundUserInterfaceState
{
    public string UserName = string.Empty;
    public string UserJob = string.Empty;
    public bool HasAccount;
    public int AccountId;
    public bool AdminMode;
    public bool SecurityMode;
    public bool HasPhoto;
    public int Paper;
    public int? Viewing;
    public List<ImperialNewsChannelData> Channels = new();
    public ImperialNewsWantedData? Wanted;
    public List<ImperialNewsRequestData> Requests = new();
}

/// <summary>Окно газеты: страницы — титул, каналы, розыск.</summary>
[Serializable, NetSerializable]
public sealed class ImperialNewspaperBuiState : BoundUserInterfaceState
{
    public int Page;
    public List<ImperialNewsChannelData> Channels = new();
    public ImperialNewsWantedData? Wanted;
    public string? Scribble;
}

[Serializable, NetSerializable]
public sealed class ImperialNewscasterSetChannelMessage(int channel) : BoundUserInterfaceMessage
{
    public readonly int Channel = channel;
}

[Serializable, NetSerializable]
public sealed class ImperialNewscasterCreateChannelMessage(string name, string description, bool locked) : BoundUserInterfaceMessage
{
    public readonly string Name = name;
    public readonly string Description = description;
    public readonly bool Locked = locked;
}

[Serializable, NetSerializable]
public sealed class ImperialNewscasterCreateStoryMessage(int channel, string body) : BoundUserInterfaceMessage
{
    public readonly int Channel = channel;
    public readonly string Body = body;
}

[Serializable, NetSerializable]
public sealed class ImperialNewscasterCommentMessage(int message, string body) : BoundUserInterfaceMessage
{
    public readonly int Message = message;
    public readonly string Body = body;
}

[Serializable, NetSerializable]
public enum ImperialNewscasterAction : byte
{
    TogglePhoto,
    PrintNewspaper,
    ClearWanted,
    ClearAccount,
}

[Serializable, NetSerializable]
public sealed class ImperialNewscasterActionMessage(ImperialNewscasterAction action) : BoundUserInterfaceMessage
{
    public readonly ImperialNewscasterAction Action = action;
}

[Serializable, NetSerializable]
public enum ImperialNewscasterCensor : byte
{
    Story,
    Author,
    Channel,
}

[Serializable, NetSerializable]
public sealed class ImperialNewscasterCensorMessage(ImperialNewscasterCensor kind, int id) : BoundUserInterfaceMessage
{
    public readonly ImperialNewscasterCensor Kind = kind;
    public readonly int Id = id;
}

[Serializable, NetSerializable]
public sealed class ImperialNewscasterWantedMessage(string criminal, string crime) : BoundUserInterfaceMessage
{
    public readonly string Criminal = criminal;
    public readonly string Crime = crime;
}

[Serializable, NetSerializable]
public enum ImperialNewscasterBountyAction : byte
{
    Create,
    Apply,
    Pay,
    Delete,
}

[Serializable, NetSerializable]
public sealed class ImperialNewscasterBountyMessage(ImperialNewscasterBountyAction action, int request = 0, int applicant = 0, int value = 0, string text = "") : BoundUserInterfaceMessage
{
    public readonly ImperialNewscasterBountyAction Action = action;
    public readonly int Request = request;
    public readonly int Applicant = applicant;
    public readonly int Value = value;
    public readonly string Text = text;
}

[Serializable, NetSerializable]
public sealed class ImperialNewspaperPageMessage(int delta) : BoundUserInterfaceMessage
{
    public readonly int Delta = delta;
}

/// <summary>welder_act: заварить сломанный терминал.</summary>
[Serializable, NetSerializable]
public sealed partial class ImperialNewscasterRepairDoAfterEvent : Content.Shared.DoAfter.SimpleDoAfterEvent;
