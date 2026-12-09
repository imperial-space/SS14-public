using Robust.Shared.Prototypes;

namespace Content.Server.Imperial.StationTraits;

/// <summary>Положительная, нейтральная или отрицательная особенность: у каждого вида свой бюджет на смену.</summary>
public enum ImperialStationTraitType : byte
{
    Positive,
    Neutral,
    Negative,
}

/// <summary>
/// /datum/station_trait TG. Особенность станции — игровое правило: добавляется в лобби, стартует вместе с раундом
/// и удаляется при перезапуске. Эффект задают другие компоненты на той же сущности правила.
/// </summary>
[RegisterComponent]
public sealed partial class ImperialStationTraitComponent : Component
{
    [DataField(required: true)]
    public LocId Name;

    /// <summary>report_message: строка в отчёте ЦК.</summary>
    [DataField]
    public LocId? Report;

    /// <remarks>Не «type»: так в прототипе называется сам компонент.</remarks>
    [DataField("traitType")]
    public ImperialStationTraitType Type = ImperialStationTraitType.Neutral;

    /// <summary>weight: вес среди особенностей того же вида. 0 — сама не выпадает, только по команде.</summary>
    [DataField]
    public float Weight = 10f;

    /// <summary>cost: сколько бюджета забирает (STATION_TRAIT_COST_FULL 1, LOW 0.5, MINIMAL 0.3).</summary>
    [DataField]
    public float Cost = 1f;

    /// <summary>show_in_report.</summary>
    [DataField]
    public bool ShowInReport;

    /// <summary>blacklist: эти особенности не выпадут вместе с этой.</summary>
    [DataField]
    public List<EntProtoId> Blacklist = new();

    /// <summary>can_revert: админ может снять её посреди раунда.</summary>
    [DataField]
    public bool CanRevert = true;

    /// <summary>Только для станций на планете (STATION_TRAIT_PLANETARY без SPACE_BOUND): на космической не выпадает.</summary>
    [DataField]
    public bool PlanetaryOnly;

    /// <summary>STATION_TRAIT_REQUIRES_AI: нужна должность ИИ на станции.</summary>
    [DataField]
    public bool RequiresAi;

    /// <summary>Что сказать в лобби, пока раунд не начался (кнопка записи TG): как поучаствовать.</summary>
    [DataField]
    public LocId? LobbyHint;
}
