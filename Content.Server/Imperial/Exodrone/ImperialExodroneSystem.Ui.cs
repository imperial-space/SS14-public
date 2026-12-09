using System.Linq;
using Content.Shared.Imperial.Exodrone;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;

namespace Content.Server.Imperial.Exodrone;

public sealed partial class ImperialExodroneSystem
{
    [Dependency] private readonly UserInterfaceSystem _ui = default!;

    private static readonly Dictionary<string, string> ToolDescriptions = new()
    {
        ["welder"] = "Мощный сварочный аппарат.",
        ["translator"] = "Мощная программа перевода и записи данных.",
        ["laser"] = "Многоцелевой инструмент для боя и точной резки.",
        ["multitool"] = "Многоцелевой инструмент для работы с электроникой. С набором датчиков радиации и радиоволн.",
        ["drill"] = "Мощный бур для добычи.",
    };

    private static readonly SoundSpecifier ProcessingSound = new SoundPathSpecifier("/Audio/Imperial/Exodrone/terminal_processing.ogg");

    private static readonly TimeSpan UiRefreshDelay = TimeSpan.FromSeconds(1);

    private void InitializeUi()
    {
        SubscribeLocalEvent<ImperialExodroneConsoleComponent, BoundUIOpenedEvent>((uid, comp, _) => UpdateConsoleUi((uid, comp)));
        SubscribeLocalEvent<ImperialExodroneConsoleComponent, ImperialExodroneActionMessage>(OnConsoleAction);
        SubscribeLocalEvent<ImperialExoscannerConsoleComponent, BoundUIOpenedEvent>((uid, comp, _) => UpdateScannerUi((uid, comp)));
        SubscribeLocalEvent<ImperialExoscannerConsoleComponent, ImperialExoscannerActionMessage>(OnScannerAction);
        SubscribeLocalEvent<ImperialExodroneConsoleComponent, EntityTerminatingEvent>((uid, comp, _) => EndControl(comp));
    }

    private TimeSpan _nextUiRefresh;

    /// <summary>Обновить все открытые окна (раз в секунду и при событиях).</summary>
    private void UpdateAllUis()
    {
        var consoles = EntityQueryEnumerator<ImperialExodroneConsoleComponent>();
        while (consoles.MoveNext(out var uid, out var comp))
        {
            if (_ui.IsUiOpen(uid, ImperialExodroneConsoleUiKey.Key))
                UpdateConsoleUi((uid, comp));
        }

        var scanners = EntityQueryEnumerator<ImperialExoscannerConsoleComponent>();
        while (scanners.MoveNext(out var uid, out var comp))
        {
            if (_ui.IsUiOpen(uid, ImperialExoscannerConsoleUiKey.Key))
                UpdateScannerUi((uid, comp));
        }
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_timing.CurTime < _nextUiRefresh)
            return;
        _nextUiRefresh = _timing.CurTime + UiRefreshDelay;
        UpdateAllUis();
    }

    #region Консоль дронов

    private void EndControl(ImperialExodroneConsoleComponent console)
    {
        if (console.Drone is { } drone && TryComp<ImperialExodroneComponent>(drone, out var comp) && comp.Controller != null)
            comp.Controller = null;
        console.Drone = null;
    }

    private string DroneDescription(ImperialExodroneComponent drone) => drone.Status switch
    {
        ImperialExodroneStatus.Travel => drone.TravelTarget != null ? $"Летит к: {GetSite(drone.TravelTarget)?.DisplayName}." : "Возвращается на станцию.",
        ImperialExodroneStatus.Exploration or ImperialExodroneStatus.Adventure or ImperialExodroneStatus.Busy =>
            $"Исследует: {GetSite(drone.Location)?.DisplayName ?? "ОШИБКА"}.",
        _ => "Ожидает.",
    };

    private void UpdateConsoleUi(Entity<ImperialExodroneConsoleComponent> ent)
    {
        var state = new ImperialExodroneConsoleState
        {
            SignalLost = ent.Comp.SignalLost,
            AllBands = AllBands.ToList(),
            AllTools = AllTools.Select(t => new ImperialExoNamed { Id = t, Name = ToolDescriptions[t] }).ToList(),
        };

        if (ent.Comp.Drone is { } droneUid && TryComp<ImperialExodroneComponent>(droneUid, out var drone))
        {
            var droneEnt = new Entity<ImperialExodroneComponent>(droneUid, drone);
            state.HasDrone = true;
            state.Status = drone.Status;
            state.DroneName = Name(droneUid);
            state.Integrity = drone.Integrity;
            state.MaxIntegrity = drone.MaxIntegrity;
            state.Log = new List<string>(drone.Log);
            state.Configurable = drone.Status == ImperialExodroneStatus.Idle;
            state.TravelCoefficient = TravelCoefficient(droneEnt);
            var error = TravelError(droneEnt);
            state.CanTravel = error == null;
            state.TravelError = error ?? string.Empty;

            foreach (var tool in drone.Tools)
                state.Cargo.Add(new ImperialExoCargoEntry { Type = "tool", Name = tool });
            foreach (var item in Cargo(droneUid).ContainedEntities)
                state.Cargo.Add(new ImperialExoCargoEntry { Type = "cargo", Name = Name(item), Entity = GetNetEntity(item) });
            for (var i = 0; i < SpaceLeft(droneEnt); i++)
                state.Cargo.Add(new ImperialExoCargoEntry { Type = "empty", Name = "Свободно" });

            switch (drone.Status)
            {
                case ImperialExodroneStatus.Idle:
                    state.Sites = AllSiteData();
                    break;
                case ImperialExodroneStatus.Travel:
                    state.TravelTime = drone.TravelTime;
                    state.TravelEnd = drone.TravelEnd;
                    break;
                case ImperialExodroneStatus.Busy:
                    state.WaitEnd = drone.BusyEnd;
                    state.WaitMessage = drone.BusyMessage;
                    break;
                case ImperialExodroneStatus.Exploration:
                    state.Sites = AllSiteData();
                    if (GetSite(drone.Location) is { } site)
                        state.Site = SiteData(site, true);
                    if (drone.CurrentEvent != null)
                        state.Event = EventData(drone, drone.CurrentEvent);
                    break;
                case ImperialExodroneStatus.Adventure:
                    state.Adventure = drone.Adventure?.UiData(text => Keywords(drone, text));
                    break;
            }
        }
        else
        {
            var query = EntityQueryEnumerator<ImperialExodroneComponent>();
            while (query.MoveNext(out var uid, out var d))
            {
                state.AllDrones.Add(new ImperialExoDroneEntry
                {
                    Drone = GetNetEntity(uid),
                    Name = Name(uid),
                    Controlled = d.Controller != null,
                    Description = DroneDescription(d),
                });
            }
        }

        _ui.SetUiState(ent.Owner, ImperialExodroneConsoleUiKey.Key, state);
    }

    private void OnConsoleAction(Entity<ImperialExodroneConsoleComponent> ent, ref ImperialExodroneActionMessage args)
    {
        var console = ent.Comp;
        Entity<ImperialExodroneComponent>? drone = console.Drone is { } d && TryComp<ImperialExodroneComponent>(d, out var dc) ? (d, dc) : null;

        switch (args.Action)
        {
            case "select_drone":
                if (GetEntity(args.Target) is { } target && TryComp<ImperialExodroneComponent>(target, out var targetComp) && targetComp.Controller == null)
                {
                    EndControl(console);
                    console.Drone = target;
                    targetComp.Controller = ent.Owner;
                    _audio.PlayPvs(new SoundPathSpecifier("/Audio/Imperial/Exodrone/terminal_on.ogg"), ent, AudioParams.Default.WithVolume(-6));
                }
                break;
            case "end_control":
                EndControl(console);
                break;
            case "confirm_signal_lost":
                console.SignalLost = false;
                break;
            case "self_destruct" when drone != null:
                Destroy(drone.Value);
                break;
            case "add_tool" when drone is { Comp.Status: ImperialExodroneStatus.Idle } idle:
                if (AllTools.Contains(args.Argument) && SpaceLeft(idle) > 0)
                    idle.Comp.Tools.Add(args.Argument);
                break;
            case "remove_tool" when drone is { Comp.Status: ImperialExodroneStatus.Idle } idle:
                idle.Comp.Tools.Remove(args.Argument);
                break;
            case "start_travel" when drone != null && TravelError(drone.Value) == null:
                Site? site = null;
                if (int.TryParse(args.Argument, out var siteId))
                {
                    site = GetSite(siteId);
                    if (site == null)
                        break;
                    if (!CheckBlacklist(drone.Value))
                    {
                        _popup.PopupEntity(Loc.GetString("imperial-exodrone-blacklist"), ent);
                        break;
                    }
                }
                else if (drone.Value.Comp.Location == null)
                {
                    break; // со станции на станцию не летают
                }
                LaunchFor(drone.Value, site);
                break;
            case "explore" when drone is { Comp.Status: ImperialExodroneStatus.Exploration } exploring && exploring.Comp.CurrentEvent == null:
                Explore(exploring, null);
                break;
            case "explore_event" when drone is { Comp.Status: ImperialExodroneStatus.Exploration } exploring && exploring.Comp.CurrentEvent == null:
                Explore(exploring, args.Argument);
                break;
            case "adventure_choice" when drone is { Comp.Status: ImperialExodroneStatus.Adventure } adventuring:
                adventuring.Comp.Adventure?.SelectChoice(args.Argument);
                break;
            case "start_event" when drone != null:
                FireEvent(drone.Value);
                break;
            case "skip_event" when drone != null:
                SkipEvent(drone.Value);
                break;
            case "jettison" when drone != null:
                if (GetEntity(args.Target) is { } thing && Cargo(drone.Value).Contains(thing))
                {
                    DroneLog(drone.Value.Comp, $"Сброшено: {Name(thing)}.");
                    if (drone.Value.Comp.Status == ImperialExodroneStatus.Idle)
                        _container.Remove(thing, Cargo(drone.Value), destination: Transform(drone.Value).Coordinates);
                    else
                        QueueDel(thing);
                }
                break;
        }

        UpdateConsoleUi(ent);
    }

    #endregion

    #region Консоль сканеров

    private void UpdateScannerUi(Entity<ImperialExoscannerConsoleComponent> ent)
    {
        var state = new ImperialExoscannerConsoleState
        {
            Failed = ent.Comp.Failed,
            AllBands = AllBands.ToList(),
            Dishes = ReadyDishes().Count,
        };

        if (GetSite(ent.Comp.SelectedSite) is { } site)
        {
            state.SelectedSite = site.Id;
            state.SiteData = SiteData(site);
            state.ScanPower = ScanPower(site.Conditions);
            if (state.ScanPower > 0)
            {
                state.PointScanEta = BasePointScan / state.ScanPower;
                state.DeepScanEta = BaseDeepScan * site.Distance / state.ScanPower;
            }
            state.ScanConditions = site.Conditions.Select(ConditionDescription).ToList();
        }
        else
        {
            state.ScanPower = ScanPower(null);
            if (state.ScanPower > 0)
                state.WideScanEta = WideScanTime(_wideBand, state.ScanPower);
            state.PossibleSites = AllSiteData();
        }

        if (_scan != null)
        {
            state.ScanInProgress = true;
            state.ScanEnd = _scan.End;
            state.CurrentScanPower = _scan.Power;
            state.ScanDescription = ScanDescription(_scan);
        }

        _ui.SetUiState(ent.Owner, ImperialExoscannerConsoleUiKey.Key, state);
    }

    private void OnScannerAction(Entity<ImperialExoscannerConsoleComponent> ent, ref ImperialExoscannerActionMessage args)
    {
        var comp = ent.Comp;
        switch (args.Action)
        {
            case "select_site":
                comp.SelectedSite = GetSite(args.Site)?.Id;
                break;
            case "stop_scan":
                _scan = null;
                break;
            case "start_wide_scan":
                if (_wideBand <= MaxScanDistance && StartScan(ScanType.Wide, null))
                    _audio.PlayPvs(ProcessingSound, ent, AudioParams.Default.WithVolume(-6));
                break;
            case "start_point_scan":
                if (GetSite(comp.SelectedSite) is { PointScanComplete: false } point && StartScan(ScanType.Point, point))
                    _audio.PlayPvs(ProcessingSound, ent, AudioParams.Default.WithVolume(-6));
                break;
            case "start_deep_scan":
                if (GetSite(comp.SelectedSite) is { DeepScanComplete: false } deep && StartScan(ScanType.Deep, deep))
                    _audio.PlayPvs(ProcessingSound, ent, AudioParams.Default.WithVolume(-6));
                break;
            case "confirm_fail":
                comp.Failed = false;
                break;
        }

        UpdateAllUis();
    }

    #endregion
}
