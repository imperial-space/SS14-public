using Robust.Shared.Serialization;

namespace Content.Shared.Imperial.CentCom.Types;

/// <summary>Станция и значения её полей: ID поля — текст.</summary>
[Serializable, NetSerializable]
public sealed class CentComStationEntry
{
    /// <summary>Нет, если в раунде нет ни одной станции.</summary>
    public NetEntity? Station;

    public string Name = string.Empty;

    public Dictionary<string, string> Values = new();
}
