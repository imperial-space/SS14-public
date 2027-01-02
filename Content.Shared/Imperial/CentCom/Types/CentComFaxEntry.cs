using Robust.Shared.Serialization;

namespace Content.Shared.Imperial.CentCom.Types;

[Serializable, NetSerializable]
public sealed class CentComFaxEntry
{
    public NetEntity Fax;

    public string Name = string.Empty;

    /// <summary>Чей это факс; нет — факс стоит не на станции.</summary>
    public NetEntity? Station;
}
