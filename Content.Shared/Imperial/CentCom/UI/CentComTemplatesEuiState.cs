using Content.Shared.Eui;
using Content.Shared.Imperial.CentCom.Types;
using Robust.Shared.Serialization;

namespace Content.Shared.Imperial.CentCom.UI;

[Serializable, NetSerializable]
public sealed class CentComTemplatesEuiState : EuiStateBase
{
    /// <summary>Какой список показать при открытии.</summary>
    public CentComTemplateKind StartKind;

    public List<CentComTemplate> Templates = new();
}
