using System.Globalization;
using System.Linq;
using System.Text;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;

using Content.Server.Fax;
using Content.Server.GameTicking;
using Content.Server.Maps;
using Content.Server.Station.Components;
using Content.Shared.Fax.Components;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.Imperial.ICCVar;
using Content.Shared.Paper;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.Imperial.StationTraits;

/// <summary>
/// SSstation TG: при входе в лобби выбирает особенности станции на смену по бюджетам видов (положительные, нейтральные,
/// отрицательные) и добавляет их игровыми правилами — они стартуют вместе с раундом. Через минуту после начала смены
/// ЦК присылает отчёт с особенностями, отмеченными show_in_report.
/// </summary>
public sealed class ImperialStationTraitSystem : EntitySystem
{
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IChatManager _chatManager = default!;
    [Dependency] private readonly ISharedPlayerManager _players = default!;
    [Dependency] private readonly IGameMapManager _maps = default!;
    [Dependency] private readonly GameTicker _ticker = default!;
    [Dependency] private readonly ChatSystem _chat = default!;
    [Dependency] private readonly FaxSystem _fax = default!;

    /// <summary>Задержка отчёта ЦК после начала смены.</summary>
    private static readonly TimeSpan ReportDelay = TimeSpan.FromSeconds(60);

    /// <summary>Должность, без которой особенности «нужен ИИ» не выпадают.</summary>
    private const string AiJob = "StationAi";

    /// <summary>future_station_traits TG: что админ заказал на следующую смену.</summary>
    private readonly List<EntProtoId> _future = new();

    private TimeSpan? _reportAt;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevelChanged);
        SubscribeLocalEvent<PlayerJoinedLobbyEvent>(OnJoinedLobby);
        SubscribeLocalEvent<RoundStartedEvent>(OnRoundStarted);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnCleanup);
    }

    // ───────────── Выбор ─────────────

    private void OnRunLevelChanged(GameRunLevelChangedEvent ev)
    {
        if (ev.New == GameRunLevel.PreRoundLobby)
            Roll();
    }

    private void OnCleanup(RoundRestartCleanupEvent ev)
    {
        _reportAt = null;
    }

    /// <summary>Все особенности: прототипы правил с <see cref="ImperialStationTraitComponent"/>.</summary>
    public IEnumerable<(EntityPrototype Proto, ImperialStationTraitComponent Trait)> AllTraits()
    {
        foreach (var proto in _proto.EnumeratePrototypes<EntityPrototype>())
        {
            if (proto.Abstract || !proto.TryGetComponent<ImperialStationTraitComponent>(out var trait, EntityManager.ComponentFactory))
                continue;
            yield return (proto, trait);
        }
    }

    /// <summary>Особенности этой смены: добавленные или идущие правила.</summary>
    public IEnumerable<Entity<ImperialStationTraitComponent>> ActiveTraits()
    {
        return _ticker.GetAddedGameRules<ImperialStationTraitComponent>();
    }

    /// <summary>HAS_TRAIT(SSstation, ...): выбрана ли особенность на эту смену.</summary>
    public bool HasTrait(EntProtoId trait)
    {
        return _ticker.IsGameRuleAdded(trait);
    }

    /// <summary>
    /// setup_station_traits: сначала заказанные админом, затем случайные по бюджету каждого вида.
    /// Повторный вызов в лобби сбрасывает прежний выбор.
    /// </summary>
    public void Roll()
    {
        // В лобби правила ещё не стартовали: прежний выбор просто удаляется.
        foreach (var old in ActiveTraits().ToList())
            Del(old);

        var selectable = new Dictionary<ImperialStationTraitType, Dictionary<string, (float Weight, float Cost)>>
        {
            [ImperialStationTraitType.Positive] = new(),
            [ImperialStationTraitType.Neutral] = new(),
            [ImperialStationTraitType.Negative] = new(),
        };

        var all = AllTraits().ToDictionary(t => t.Proto.ID, t => t.Trait);
        foreach (var forced in _future)
        {
            if (all.TryGetValue(forced, out var forcedTrait))
                Setup(forced, forcedTrait, selectable, all);
        }
        var hadFuture = _future.Count > 0;
        _future.Clear();
        if (hadFuture || !_cfg.GetCVar(ICCVars.StationTraitsEnabled))
        {
            AnnounceLobby();
            return;
        }

        var hasAi = MapHasAi();
        foreach (var (id, trait) in all)
        {
            if (trait.Weight <= 0 || trait.PlanetaryOnly || trait.RequiresAi && !hasAi || HasTrait(id))
                continue;
            selectable[trait.Type][id] = (trait.Weight, trait.Cost);
        }

        Pick(ImperialStationTraitType.Positive, Budget(ICCVars.StationTraitsPositiveBudget), selectable, all);
        Pick(ImperialStationTraitType.Neutral, Budget(ICCVars.StationTraitsNeutralBudget), selectable, all);
        Pick(ImperialStationTraitType.Negative, Budget(ICCVars.StationTraitsNegativeBudget), selectable, all);
        AnnounceLobby();
    }

    /// <summary>pick_weight по строке «бюджет:вес,бюджет:вес».</summary>
    private float Budget(CVarDef<string> cvar)
    {
        var options = new List<(float Budget, float Weight)>();
        foreach (var part in _cfg.GetCVar(cvar).Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = part.Split(':');
            if (pair.Length == 2 &&
                float.TryParse(pair[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var budget) &&
                float.TryParse(pair[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var weight) && weight > 0)
                options.Add((budget, weight));
        }
        if (options.Count == 0)
            return 0f;
        var roll = _random.NextFloat(options.Sum(o => o.Weight));
        foreach (var (budget, weight) in options)
        {
            roll -= weight;
            if (roll <= 0)
                return budget;
        }
        return options[^1].Budget;
    }

    /// <summary>pick_traits: тянет особенности вида по весу, пока бюджета хватает хоть на одну.</summary>
    private void Pick(ImperialStationTraitType type, float budget,
        Dictionary<ImperialStationTraitType, Dictionary<string, (float Weight, float Cost)>> selectable,
        Dictionary<string, ImperialStationTraitComponent> all)
    {
        var pool = selectable[type];
        while (budget > 0)
        {
            foreach (var id in pool.Where(p => p.Value.Cost > budget).Select(p => p.Key).ToList())
                pool.Remove(id);
            if (pool.Count == 0)
                return;

            var roll = _random.NextFloat(pool.Values.Sum(p => p.Weight));
            var picked = pool.Keys.Last();
            foreach (var (id, (weight, _)) in pool)
            {
                roll -= weight;
                if (roll > 0)
                    continue;
                picked = id;
                break;
            }
            budget -= pool[picked].Cost;
            pool.Remove(picked);
            Setup(picked, all[picked], selectable, all);
        }
    }

    /// <summary>setup_trait: добавить правило и вычеркнуть из выбора несовместимые с ним.</summary>
    private void Setup(string id, ImperialStationTraitComponent trait,
        Dictionary<ImperialStationTraitType, Dictionary<string, (float Weight, float Cost)>> selectable,
        Dictionary<string, ImperialStationTraitComponent> all)
    {
        if (HasTrait(id))
            return;
        _ticker.AddGameRule(id);
        Log.Info($"Station Trait: {id} chosen for this round.");
        foreach (var banned in trait.Blacklist)
        {
            if (all.TryGetValue(banned, out var bannedTrait))
                selectable[bannedTrait.Type].Remove(banned);
        }
        // Чёрный список работает в обе стороны: особенность, запретившая эту, тоже уходит.
        foreach (var (otherId, other) in all)
        {
            if (other.Blacklist.Contains(id))
                selectable[other.Type].Remove(otherId);
        }
    }

    /// <summary>Есть ли на выбранной карте должность ИИ (STATION_TRAIT_REQUIRES_AI).</summary>
    private bool MapHasAi()
    {
        if (_maps.GetSelectedMap() is not { } map)
            return true;
        foreach (var station in map.Stations.Values)
        {
            if (!station.StationComponentOverrides.TryGetValue("StationJobs", out var entry) ||
                entry.Component is not StationJobsComponent jobs)
                continue;
            if (jobs.SetupAvailableJobs.Keys.Any(j => j == AiJob))
                return true;
        }
        return false;
    }

    // ───────────── Админ ─────────────

    /// <summary>Заказать особенности на следующую смену: случайные тогда не выпадают.</summary>
    public void SetFuture(IEnumerable<EntProtoId> traits)
    {
        _future.Clear();
        _future.AddRange(traits);
    }

    public IReadOnlyList<EntProtoId> Future => _future;

    /// <summary>Добавить особенность сейчас: в лобби — к выбору, в раунде — сразу запустить.</summary>
    public bool Add(EntProtoId id)
    {
        if (HasTrait(id) || !_proto.TryIndex(id, out var proto) || !proto.TryGetComponent<ImperialStationTraitComponent>(out _, EntityManager.ComponentFactory))
            return false;
        if (_ticker.RunLevel == GameRunLevel.PreRoundLobby)
        {
            _ticker.AddGameRule(id);
            AnnounceLobby();
            return true;
        }
        return _ticker.StartGameRule(id);
    }

    /// <summary>revert(): снять особенность, если она это позволяет.</summary>
    public bool Remove(EntProtoId id, out bool forbidden)
    {
        forbidden = false;
        foreach (var trait in ActiveTraits())
        {
            if (MetaData(trait).EntityPrototype?.ID != id.Id)
                continue;
            if (!trait.Comp.CanRevert && _ticker.RunLevel != GameRunLevel.PreRoundLobby)
            {
                forbidden = true;
                return false;
            }
            return _ticker.EndGameRule(trait);
        }
        return false;
    }

    // ───────────── Лобби и отчёт ─────────────

    /// <summary>Кнопки записи TG: в лобби пишем, какие особенности ждут добровольцев и как поучаствовать.</summary>
    private void AnnounceLobby(ICommonSession? only = null)
    {
        var text = LobbyText();
        if (text == null)
            return;
        if (only != null)
        {
            _chatManager.DispatchServerMessage(only, text);
            return;
        }
        foreach (var session in _players.Sessions)
        {
            if (session.AttachedEntity == null)
                _chatManager.DispatchServerMessage(session, text);
        }
    }

    private string? LobbyText()
    {
        var lines = new StringBuilder();
        foreach (var trait in ActiveTraits())
        {
            if (trait.Comp.LobbyHint is not { } hint)
                continue;
            lines.Append('\n').Append(Loc.GetString(trait.Comp.Name)).Append(" — ").Append(Loc.GetString(hint));
        }
        return lines.Length == 0 ? null : Loc.GetString("imperial-station-traits-lobby") + lines;
    }

    private void OnJoinedLobby(PlayerJoinedLobbyEvent ev)
    {
        if (_ticker.RunLevel == GameRunLevel.PreRoundLobby)
            AnnounceLobby(ev.PlayerSession);
    }

    private void OnRoundStarted(RoundStartedEvent ev)
    {
        _reportAt = _timing.CurTime + ReportDelay;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_reportAt is not { } at || _timing.CurTime < at)
            return;
        _reportAt = null;
        SendReport();
    }

    /// <summary>
    /// Отчёт ЦК: «<i>название</i> — сообщение» для каждой особенности с show_in_report, на факсы командования
    /// и объявлением.
    /// </summary>
    public void SendReport()
    {
        var lines = new List<string>();
        foreach (var trait in ActiveTraits())
        {
            if (!trait.Comp.ShowInReport)
                continue;
            var ev = new ImperialStationTraitReportEvent(trait.Comp.Report is { } report ? Loc.GetString(report) : string.Empty);
            RaiseLocalEvent(trait, ref ev);
            lines.Add(Loc.GetString("imperial-station-traits-report-line",
                ("name", Loc.GetString(trait.Comp.Name)), ("message", ev.Message)));
        }
        if (lines.Count == 0)
            return;

        var content = Loc.GetString("imperial-station-traits-report-paper", ("traits", string.Join("\n\n", lines)));
        var stamp = new List<StampDisplayInfo>
        {
            new() { StampedName = Loc.GetString("stamp-component-stamped-name-centcom"), StampedColor = Color.FromHex("#006600") },
        };
        var faxes = EntityQueryEnumerator<FaxMachineComponent>();
        while (faxes.MoveNext(out var fax, out var faxComp))
        {
            if (!faxComp.ReceiveStationGoal)
                continue;
            var printout = new FaxPrintout(content, Loc.GetString("imperial-station-traits-report-name"), null, null, "paper_stamp-centcom", stamp);
            _fax.Receive(fax, printout, null, faxComp);
        }

        _chat.DispatchGlobalAnnouncement(Loc.GetString("imperial-station-traits-report-announcement", ("traits", string.Join("\n", lines))),
            Loc.GetString("imperial-station-traits-report-sender"), colorOverride: Color.FromHex("#4c8fd0"));
    }
}

/// <summary>get_report(): особенность может переписать свою строку отчёта (имя именинника, место кошелька).</summary>
[ByRefEvent]
public record struct ImperialStationTraitReportEvent(string Message);
