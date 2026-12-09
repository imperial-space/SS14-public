using Content.Shared.Actions;
using Content.Shared.DoAfter;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.Imperial.Spy;

[Serializable, NetSerializable]
public enum ImperialSpyUiKey : byte
{
    Key,
}

/// <summary>SPY_DIFFICULTY_EASY / MEDIUM / HARD.</summary>
[Serializable, NetSerializable]
public enum ImperialSpyDifficulty : byte
{
    Easy,
    Medium,
    Hard,
}

/// <summary>spy_bounty/to_ui_data().</summary>
[Serializable, NetSerializable]
public sealed class ImperialSpyBountyData
{
    public string Name = string.Empty;
    public string Help = string.Empty;
    public ImperialSpyDifficulty Difficulty;
    public string Reward = string.Empty;
    public bool Claimed;
    public bool CanClaim;
}

/// <summary>Данные SpyUplink.tsx: заказы и время до обновления.</summary>
[Serializable, NetSerializable]
public sealed class ImperialSpyUplinkState(List<ImperialSpyBountyData> bounties, TimeSpan refreshAt) : BoundUserInterfaceState
{
    public readonly List<ImperialSpyBountyData> Bounties = bounties;
    public readonly TimeSpan RefreshAt = refreshAt;
}

/// <summary>do_after сканирования цели заказа (theft_time).</summary>
[Serializable, NetSerializable]
public sealed partial class ImperialSpyStealDoAfterEvent : SimpleDoAfterEvent
{
    [DataField]
    public int Bounty;

    public ImperialSpyStealDoAfterEvent(int bounty)
    {
        Bounty = bounty;
    }

    public ImperialSpyStealDoAfterEvent()
    {
    }
}

/// <summary>/datum/action/backup_uplink: превратить КПК, ручку или гарнитуру в руке в аплинк шпиона.</summary>
public sealed partial class ImperialSpyCreateUplinkEvent : InstantActionEvent;

/// <summary>/datum/uplink_item/spy_unique: награды, которые бывают только у шпионов.</summary>
[Prototype]
public sealed partial class ImperialSpyRewardPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public EntProtoId Item;

    /// <summary>Цена в телекристаллах: по ней награда попадает в пул сложности.</summary>
    [DataField]
    public int Cost = 5;
}

/// <summary>strings/antagonist_flavor/spy_objective.json: тексты случайных целей шпиона.</summary>
[Prototype]
public sealed partial class ImperialSpyObjectiveFlavorPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>objective_body: «@pick(список)» подставляет случайную строку списка.</summary>
    [DataField]
    public List<string> Bodies = new();

    [DataField]
    public Dictionary<string, List<string>> Lists = new();
}
