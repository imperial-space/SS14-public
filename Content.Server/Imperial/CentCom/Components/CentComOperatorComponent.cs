namespace Content.Server.Imperial.CentCom.Components;

/// <summary>
/// Оператор Центрального Командования, который подписывает документы для этой станции.
/// Висит на сущности станции и пропадает вместе с ней в конце раунда.
/// </summary>
[RegisterComponent]
public sealed partial class CentComOperatorComponent : Component
{
    [ViewVariables]
    public string? Name;
}
