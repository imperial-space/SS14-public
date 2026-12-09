using System.Linq;
using Content.Server.GameTicking;
using Content.Server.StationEvents.Components;
using Content.Shared.GameTicking;
using Content.Shared.Imperial.ICCVar;
using Robust.Shared.Configuration;

namespace Content.Server.Imperial.TgEvents;

/// <summary>
/// Запускает планировщик событий TG (ImperialTgEventScheduler) в раундах, где работает обычный планировщик событий.
/// Ванильную таблицу событий не трогаем: у событий TG своя таблица и свой, более редкий темп.
/// </summary>
public sealed class ImperialTgEventsSchedulerSystem : EntitySystem
{
    private const string SchedulerRule = "ImperialTgEventScheduler";

    [Dependency] private readonly GameTicker _ticker = default!;
    [Dependency] private readonly IConfigurationManager _cfg = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundStartedEvent>(OnRoundStarted);
    }

    private void OnRoundStarted(RoundStartedEvent ev)
    {
        if (!_cfg.GetCVar(ICCVars.TgEventsEnabled))
            return;

        var rules = _ticker.GetAddedGameRules().ToList();
        var hasScheduler = rules.Any(r => HasComp<BasicStationEventSchedulerComponent>(r) || HasComp<RampingStationEventSchedulerComponent>(r));
        if (!hasScheduler || rules.Any(r => MetaData(r).EntityPrototype?.ID == SchedulerRule))
            return;

        _ticker.StartGameRule(SchedulerRule);
    }
}
