using Robust.Shared.Serialization;

namespace Content.Shared.Imperial.CentCom.Types;

[Serializable, NetSerializable]
public enum CentComTemplateKind : byte
{
    Announcement,
    Paper,
}
