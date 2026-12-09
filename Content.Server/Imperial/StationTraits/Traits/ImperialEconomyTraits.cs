using System.Linq;
using System.Reflection;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Server.Delivery;
using Content.Server.GameTicking.Rules;
using Content.Server.Imperial.Cargo;
using Content.Server.StationEvents;
using Content.Server.StationEvents.Components;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.Item;
using Content.Shared.Storage.Components;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.Imperial.StationTraits.Traits;

/// <summary>galactic_grant: на счёт отдела при старте смены.</summary>
[RegisterComponent]
public sealed partial class ImperialTraitBankGrantComponent : Component
{
    [DataField]
    public ProtoId<CargoAccountPrototype> Account = "Cargo";

    [DataField]
    public int Min = 2000;

    [DataField]
    public int Max = 5000;
}

/// <summary>
/// strong/distant_supply_lines (pack_price_modifier), bountiful_bounties (bounty_modifier),
/// quick/slow_shuttle (supply.callTime — у нас задержка грузового телепада). Множители всех особенностей перемножаются.
/// </summary>
[RegisterComponent]
public sealed partial class ImperialTraitCargoModifierComponent : Component
{
    [DataField]
    public float PackPrice = 1f;

    [DataField]
    public float BountyReward = 1f;

    [DataField]
    public TimeSpan TelepadDelay = TimeSpan.FromSeconds(1f);
}

/// <summary>lucky_winner: раз в 6–12 минут капсула с пиццей и шестью бутылками пива падает в бар.</summary>
[RegisterComponent]
public sealed partial class ImperialTraitLuckyWinnerComponent : Component
{
    [DataField]
    public TimeSpan MinDelay = TimeSpan.FromMinutes(6);

    [DataField]
    public TimeSpan MaxDelay = TimeSpan.FromMinutes(12);

    [DataField]
    public List<EntProtoId> Pizzas = new();

    [DataField]
    public EntProtoId Beer = "DrinkBeerBottleFull";

    [DataField]
    public int BeerCount = 6;

    /// <summary>Что считать баром: комната с этими сущностями.</summary>
    [DataField]
    public List<EntProtoId> BarMarkers = new() { "VendingMachineBooze", "SpawnPointBartender" };

    [ViewVariables]
    public TimeSpan NextParty;
}

/// <summary>mail_blocked: почта в эту смену не приходит.</summary>
[RegisterComponent]
public sealed partial class ImperialTraitMailStrikeComponent : Component;

/// <summary>missing_wallet: кошелёк техника с наличными и картой в случайном шкафу станции.</summary>
[RegisterComponent]
public sealed partial class ImperialTraitMissingWalletComponent : Component
{
    [DataField]
    public EntProtoId Wallet = "ImperialWallet";

    [DataField]
    public EntProtoId Card = "ImperialTechnicianIDCard";

    [DataField]
    public EntProtoId Cash = "SpaceCash500";

    [DataField]
    public EntProtoId Jackpot = "SpaceCash1000";

    [DataField]
    public float JackpotChance = 0.25f;

    /// <summary>prob(35): техник помнит, где оставил кошелёк.</summary>
    [DataField]
    public float HintChance = 0.35f;

    [ViewVariables]
    public string? Location;
}

/// <summary>random_event_weight_modifier: вес, предел числа и ранний старт случайных событий.</summary>
[RegisterComponent]
public sealed partial class ImperialTraitEventWeightComponent : Component
{
    [DataField(required: true)]
    public List<ImperialTraitEventModifier> Events = new();
}

[DataDefinition]
public sealed partial class ImperialTraitEventModifier
{
    [DataField(required: true)]
    public EntProtoId Event;

    /// <summary>weight_multiplier.</summary>
    [DataField]
    public float Weight = 1f;

    /// <summary>max_occurrences_modifier.</summary>
    [DataField]
    public int MaxOccurrences;

    /// <summary>earliest_start *= (нашествие карпов: ×0.5).</summary>
    [DataField]
    public float EarliestStart = 1f;
}

public sealed class ImperialTraitBankGrantSystem : GameRuleSystem<ImperialTraitBankGrantComponent>
{
    [Dependency] private readonly CargoSystem _cargo = default!;

    protected override void Started(EntityUid uid, ImperialTraitBankGrantComponent comp, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        var stations = EntityQueryEnumerator<StationBankAccountComponent>();
        while (stations.MoveNext(out var station, out var bank))
        {
            // У каждой станции с банком есть счета всех отделов.
            _cargo.UpdateBankAccount((station, bank), RobustRandom.Next(comp.Min, comp.Max + 1), comp.Account);
        }
    }
}

/// <summary>
/// Цены наборов и награды карго берутся из прототипов, поэтому множители ставятся прямо в прототипы на время смены
/// и откатываются при перезапуске. Задержка телепада — на самих телепадах.
/// </summary>
public sealed class ImperialTraitCargoModifierSystem : GameRuleSystem<ImperialTraitCargoModifierComponent>
{
    [Dependency] private readonly IPrototypeManager _proto = default!;

    private static readonly PropertyInfo CostProperty = typeof(CargoProductPrototype).GetProperty(nameof(CargoProductPrototype.Cost))!;
    private static readonly FieldInfo DelayField = typeof(CargoTelepadComponent).GetField(nameof(CargoTelepadComponent.Delay))!;

    private readonly Dictionary<string, int> _costs = new();
    private readonly Dictionary<string, int> _rewards = new();
    private readonly Dictionary<EntityUid, float> _delays = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Apply(1f, 1f, 1f, true));
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnReloaded);
    }

    private void OnReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<CargoProductPrototype>() && !args.WasModified<CargoBountyPrototype>())
            return;
        // Перезагруженные прототипы пришли с исходными ценами: запоминаем их заново.
        _costs.Clear();
        _rewards.Clear();
        Recompute();
    }

    protected override void Started(EntityUid uid, ImperialTraitCargoModifierComponent comp, GameRuleComponent gameRule, GameRuleStartedEvent args) => Recompute();

    protected override void Ended(EntityUid uid, ImperialTraitCargoModifierComponent comp, GameRuleComponent gameRule, GameRuleEndedEvent args) => Recompute();

    private void Recompute()
    {
        float pack = 1f, bounty = 1f, delay = 1f;
        var rules = QueryActiveRules();
        while (rules.MoveNext(out _, out _, out var comp, out _))
        {
            pack *= comp.PackPrice;
            bounty *= comp.BountyReward;
            delay *= (float) comp.TelepadDelay.TotalSeconds;
        }
        Apply(pack, bounty, delay, false);
    }

    private void Apply(float pack, float bounty, float delay, bool reset)
    {
        foreach (var product in _proto.EnumeratePrototypes<CargoProductPrototype>())
        {
            var original = _costs.TryGetValue(product.ID, out var cost) ? cost : _costs[product.ID] = product.Cost;
            CostProperty.SetValue(product, (int) Math.Round(original * pack));
        }
        foreach (var proto in _proto.EnumeratePrototypes<CargoBountyPrototype>())
        {
            var original = _rewards.TryGetValue(proto.ID, out var reward) ? reward : _rewards[proto.ID] = proto.Reward;
            proto.Reward = (int) Math.Round(original * bounty);
        }
        if (reset)
        {
            _costs.Clear();
            _rewards.Clear();
            _delays.Clear();
            return;
        }

        var pads = EntityQueryEnumerator<CargoTelepadComponent>();
        while (pads.MoveNext(out var pad, out var comp))
        {
            var original = _delays.TryGetValue(pad, out var d) ? d : _delays[pad] = comp.Delay;
            DelayField.SetValue(comp, original * delay);
        }
    }
}

public sealed class ImperialTraitLuckyWinnerSystem : GameRuleSystem<ImperialTraitLuckyWinnerComponent>
{
    [Dependency] private readonly ImperialSupplyPodSystem _pods = default!;
    [Dependency] private readonly ImperialStationPlacesSystem _places = default!;

    protected override void Started(EntityUid uid, ImperialTraitLuckyWinnerComponent comp, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        comp.NextParty = Timing.CurTime + RobustRandom.Next(comp.MinDelay, comp.MaxDelay);
    }

    protected override void ActiveTick(EntityUid uid, ImperialTraitLuckyWinnerComponent comp, GameRuleComponent gameRule, float frameTime)
    {
        if (Timing.CurTime < comp.NextParty)
            return;
        comp.NextParty = Timing.CurTime + RobustRandom.Next(comp.MinDelay, comp.MaxDelay);
        if (comp.Pizzas.Count == 0 || BarTile(comp) is not { } target)
            return;

        var contents = new List<EntityUid> { Spawn(RobustRandom.Pick(comp.Pizzas), MapCoordinates.Nullspace) };
        for (var i = 0; i < comp.BeerCount; i++)
            contents.Add(Spawn(comp.Beer, MapCoordinates.Nullspace));
        _pods.Launch(target, contents, true);
    }

    /// <summary>pick(GLOB.bar_areas): свободная клетка комнаты, где стоит автомат с выпивкой или точка бармена.</summary>
    private EntityCoordinates? BarTile(ImperialTraitLuckyWinnerComponent comp)
    {
        var bars = new List<ImperialStationRoom>();
        var query = EntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out var ent, out var meta))
        {
            if (meta.EntityPrototype is not { } proto || !comp.BarMarkers.Contains(proto.ID) || !_places.OnStation(ent))
                continue;
            if (_places.RoomOf(ent) is { } room && !bars.Contains(room))
                bars.Add(room);
        }
        return bars.Count > 0 ? _places.RandomFreeTile(r => bars.Contains(r)) : _places.RandomFreeTile();
    }
}

public sealed class ImperialTraitMailStrikeSystem : GameRuleSystem<ImperialTraitMailStrikeComponent>
{
    /// <summary>Почта «никогда» не придёт: срок отодвигается далеко за конец любой смены.</summary>
    private static readonly TimeSpan Never = TimeSpan.FromDays(30);

    protected override void Started(EntityUid uid, ImperialTraitMailStrikeComponent comp, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        var query = EntityQueryEnumerator<CargoDeliveryDataComponent>();
        while (query.MoveNext(out var data))
            data.NextDelivery = Timing.CurTime + Never;
    }

    protected override void Ended(EntityUid uid, ImperialTraitMailStrikeComponent comp, GameRuleComponent gameRule, GameRuleEndedEvent args)
    {
        var query = EntityQueryEnumerator<CargoDeliveryDataComponent>();
        while (query.MoveNext(out var data))
            data.NextDelivery = Timing.CurTime + data.MinDeliveryCooldown;
    }
}

public sealed class ImperialTraitMissingWalletSystem : GameRuleSystem<ImperialTraitMissingWalletComponent>
{
    [Dependency] private readonly ImperialStationPlacesSystem _places = default!;
    [Dependency] private readonly Content.Server.Storage.EntitySystems.EntityStorageSystem _entityStorage = default!;
    [Dependency] private readonly Content.Shared.Storage.EntitySystems.SharedStorageSystem _storage = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ImperialTraitMissingWalletComponent, ImperialStationTraitReportEvent>(OnReport);
    }

    protected override void Started(EntityUid uid, ImperialTraitMissingWalletComponent comp, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        // GLOB.roundstart_station_closets: шкафы станции (не ящики и не предметы).
        var closets = new List<EntityUid>();
        var query = EntityQueryEnumerator<EntityStorageComponent, MetaDataComponent>();
        while (query.MoveNext(out var ent, out _, out var meta))
        {
            if (HasComp<ItemComponent>(ent) || meta.EntityPrototype is not { } proto ||
                !(proto.ID.Contains("Locker") || proto.ID.Contains("Closet")) || !_places.OnStation(ent))
                continue;
            closets.Add(ent);
        }
        if (closets.Count == 0)
            return;

        var closet = RobustRandom.Pick(closets);
        var coords = Transform(closet).Coordinates;
        var wallet = Spawn(comp.Wallet, coords);
        foreach (var item in new[] { comp.Cash }.Concat(RobustRandom.Prob(comp.JackpotChance) ? new[] { comp.Jackpot } : Array.Empty<EntProtoId>()).Append(comp.Card))
            _storage.Insert(wallet, Spawn(item, coords), out _, playSound: false);
        _entityStorage.Insert(wallet, closet);

        if (RobustRandom.Prob(comp.HintChance))
            comp.Location = _places.NearestBeacon(closet);
        Log.Info($"A missing wallet has been placed in {ToPrettyString(closet)} near {_places.NearestBeacon(closet)}.");
    }

    private void OnReport(Entity<ImperialTraitMissingWalletComponent> ent, ref ImperialStationTraitReportEvent args)
    {
        if (ent.Comp.Location is { } location)
            args.Message += " " + Loc.GetString("imperial-trait-missing-wallet-hint", ("location", location));
    }
}

/// <summary>Множители событий ставятся в закэшированные компоненты событий и откатываются при перезапуске.</summary>
public sealed class ImperialTraitEventWeightSystem : GameRuleSystem<ImperialTraitEventWeightComponent>
{
    [Dependency] private readonly EventManagerSystem _events = default!;

    private readonly Dictionary<string, (float Weight, int? Max, int Earliest)> _original = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Restore());
    }

    protected override void Started(EntityUid uid, ImperialTraitEventWeightComponent comp, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        foreach (var mod in comp.Events)
        {
            if (Find(mod.Event) is not { } stationEvent)
            {
                Log.Warning($"Station trait {ToPrettyString(uid)}: no event {mod.Event}");
                continue;
            }
            _original.TryAdd(mod.Event, (stationEvent.Weight, stationEvent.MaxOccurrences, stationEvent.EarliestStart));
            stationEvent.Weight *= mod.Weight;
            if (stationEvent.MaxOccurrences is { } max)
                stationEvent.MaxOccurrences = max + mod.MaxOccurrences;
            stationEvent.EarliestStart = (int) Math.Round(stationEvent.EarliestStart * mod.EarliestStart);
        }
    }

    protected override void Ended(EntityUid uid, ImperialTraitEventWeightComponent comp, GameRuleComponent gameRule, GameRuleEndedEvent args) => Restore();

    private StationEventComponent? Find(string id)
    {
        return _events.AllEvents().FirstOrDefault(e => e.Key.ID == id).Value;
    }

    private void Restore()
    {
        foreach (var (id, (weight, max, earliest)) in _original)
        {
            if (Find(id) is not { } stationEvent)
                continue;
            stationEvent.Weight = weight;
            stationEvent.MaxOccurrences = max;
            stationEvent.EarliestStart = earliest;
        }
        _original.Clear();
    }
}
