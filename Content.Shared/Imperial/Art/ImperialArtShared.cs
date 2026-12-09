using Content.Shared.DoAfter;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared.Imperial.Art;

/// <summary>/datum/element/art: осмотр предмета искусства меняет настроение.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ImperialArtComponent : Component
{
    /// <summary>impressiveness: BAD_ART 12, OK_ART 20, GOOD_ART 25, GREAT_ART 50.</summary>
    [DataField]
    public float Impressiveness;

    /// <summary>/datum/element/art/rev и /commoner.</summary>
    [DataField]
    public ImperialArtKind Kind = ImperialArtKind.Normal;

    [DataField]
    public TimeSpan ExaminedDelay = TimeSpan.FromSeconds(2);
}

[Serializable, NetSerializable]
public enum ImperialArtKind : byte
{
    Normal,
    Revolutionary,
    Commoner,
}

[Serializable, NetSerializable]
public sealed partial class ImperialArtAppraiseDoAfterEvent : SimpleDoAfterEvent;
