using System.Linq;
using System.Text.RegularExpressions;
using Content.Server.Explosion.EntitySystems;
using Content.Server.Imperial.Cargo;
using Content.Server.Popups;
using Content.Shared.Audio;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Imperial.Exodrone;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Tools.Systems;
using Content.Shared.Verbs;
using Content.Shared.Examine;
using Content.Shared.EntityTable;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.Imperial.Exodrone;

public sealed partial class ImperialExodroneSystem
{
    [Dependency] private readonly SharedContainerSystem _container = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly PopupSystem _popup = default!;
    [Dependency] private readonly AudioSystem _audio = default!;
    [Dependency] private readonly ExplosionSystem _explosion = default!;
    [Dependency] private readonly ImperialSupplyPodSystem _pods = default!;
    [Dependency] private readonly EntityTableSystem _tables = default!;
    [Dependency] private readonly SharedEntityStorageSystem _storage = default!;
    [Dependency] private readonly SharedToolSystem _tool = default!;
    [Dependency] private readonly MetaDataSystem _metaData = default!;

    private static readonly Regex KeywordRegex = new(@"\$\$(\S*)", RegexOptions.Compiled);
    private static readonly SoundSpecifier LaunchSound = new SoundPathSpecifier("/Audio/Imperial/Exodrone/podwoosh.ogg");
    private static readonly ProtoId<Content.Shared.Tools.ToolQualityPrototype> PryingQuality = "Prying";

    private static readonly EntProtoId EffectSparks = "EffectSparks";

    private const float DestroyTotalIntensity = 10f;
    private const float DestroySlope = 5f;
    private const float DestroyMaxTileIntensity = 3f;
    private const float PadUnderRange = 0.5f;

    private void InitializeDrone()
    {
        SubscribeLocalEvent<ImperialExodroneComponent, ComponentInit>(OnDroneInit);
        SubscribeLocalEvent<ImperialExodroneComponent, InteractUsingEvent>(OnDroneInteractUsing);
        SubscribeLocalEvent<ImperialExodroneComponent, GetVerbsEvent<AlternativeVerb>>(OnDroneVerbs);
        SubscribeLocalEvent<ImperialExodroneComponent, ExaminedEvent>(OnDroneExamined);
        SubscribeLocalEvent<ImperialExodroneComponent, EntityTerminatingEvent>(OnDroneTerminating);
        SubscribeLocalEvent<ImperialExodroneLauncherComponent, InteractUsingEvent>(OnLauncherInteractUsing);
        SubscribeLocalEvent<ImperialExodroneLauncherComponent, ExaminedEvent>(OnLauncherExamined);
    }

    #region Дрон

    /// <summary>Имя дрона — из probe_names, с римским номером для повторов.</summary>
    private readonly Dictionary<string, int> _nameCounter = new();

    private void OnDroneInit(Entity<ImperialExodroneComponent> ent, ref ComponentInit args)
    {
        _container.EnsureContainer<Container>(ent, ImperialExodroneComponent.CargoContainer);
        ent.Comp.Integrity = ent.Comp.MaxIntegrity;

        var name = PickFlavor("probe_names", "Вояджер");
        _nameCounter[name] = _nameCounter.GetValueOrDefault(name) + 1;
        var count = _nameCounter[name];
        _metaData.SetEntityName(ent, count > 1 ? $"{name} {ToRoman(count)}" : name);
    }

    private static string ToRoman(int number)
    {
        var map = new[] { (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I") };
        var result = string.Empty;
        foreach (var (value, symbol) in map)
        {
            while (number >= value)
            {
                result += symbol;
                number -= value;
            }
        }
        return result;
    }

    private Container Cargo(EntityUid drone) => _container.EnsureContainer<Container>(drone, ImperialExodroneComponent.CargoContainer);

    /// <summary>space_left(): 6 ячеек делят груз и инструменты.</summary>
    private int SpaceLeft(Entity<ImperialExodroneComponent> drone) =>
        ImperialExodroneComponent.CargoSlots - Cargo(drone).ContainedEntities.Count - drone.Comp.Tools.Count;

    public void DroneLog(ImperialExodroneComponent drone, string message)
    {
        drone.Log.Insert(0, message);
        if (drone.Log.Count > ImperialExodroneComponent.LogSize)
            drone.Log.RemoveAt(drone.Log.Count - 1);
    }

    /// <summary>Положить груз в дрон на станции (у TG — хранилище дрона).</summary>
    private void OnDroneInteractUsing(Entity<ImperialExodroneComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || ent.Comp.Status != ImperialExodroneStatus.Idle || !HasComp<ItemComponent>(args.Used) || HasComp<ImperialExodroneComponent>(args.Used))
            return;

        args.Handled = true;
        if (SpaceLeft(ent) <= 0)
        {
            _popup.PopupEntity(Loc.GetString("imperial-exodrone-cargo-full"), ent, args.User);
            return;
        }

        _container.Insert(args.Used, Cargo(ent));
        _popup.PopupEntity(Loc.GetString("imperial-exodrone-cargo-loaded", ("item", args.Used)), ent, args.User);
    }

    private void OnDroneVerbs(Entity<ImperialExodroneComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || ent.Comp.Status != ImperialExodroneStatus.Idle || Cargo(ent).ContainedEntities.Count == 0)
            return;

        var uid = ent.Owner;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("imperial-exodrone-unload"),
            Act = () =>
            {
                var coords = Transform(uid).Coordinates;
                foreach (var item in Cargo(uid).ContainedEntities.ToList())
                    _container.Remove(item, Cargo(uid), destination: coords);
            },
        });
    }

    private void OnDroneExamined(Entity<ImperialExodroneComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("imperial-exodrone-examine",
            ("integrity", (int) ent.Comp.Integrity), ("max", (int) ent.Comp.MaxIntegrity),
            ("cargo", Cargo(ent).ContainedEntities.Count), ("tools", ent.Comp.Tools.Count)));
    }

    /// <summary>drone_destroyed(): консоль теряет сигнал.</summary>
    private void OnDroneTerminating(Entity<ImperialExodroneComponent> ent, ref EntityTerminatingEvent args)
    {
        var query = EntityQueryEnumerator<ImperialExodroneConsoleComponent>();
        while (query.MoveNext(out var uid, out var console))
        {
            if (console.Drone != ent.Owner)
                continue;
            console.Drone = null;
            console.SignalLost = true;
            _audio.PlayPvs(new SoundPathSpecifier("/Audio/Imperial/Exodrone/terminal_alert.ogg"), uid, AudioParams.Default.WithVolume(-6));
            UpdateConsoleUi((uid, console));
        }
    }

    /// <summary>damage(): половина прочности за провал приключения, 30 — за опасность.</summary>
    public void Damage(Entity<ImperialExodroneComponent> drone, float amount)
    {
        drone.Comp.Integrity -= amount;
        DroneLog(drone.Comp, $"Получено повреждений: {amount:0}.");
        if (drone.Comp.Integrity <= 0)
            Destroy(drone);
    }

    /// <summary>handle_deconstruct(): небольшой взрыв и искры, если дрон на станции.</summary>
    public void Destroy(EntityUid drone)
    {
        var coords = _transform.GetMapCoordinates(drone);
        if (coords.MapId != MapId.Nullspace)
        {
            _explosion.QueueExplosion(coords, "Default", DestroyTotalIntensity, DestroySlope, DestroyMaxTileIntensity, drone, maxTileBreak: 0);
            Spawn(EffectSparks, coords);
        }
        QueueDel(drone);
    }

    public bool HasTool(ImperialExodroneComponent drone, string? tool) => tool == null || drone.Tools.Contains(tool);

    /// <summary>try_transfer(): добыча в трюм, если есть место; иначе бросается.</summary>
    public void TryTransfer(Entity<ImperialExodroneComponent> drone, EntityUid loot)
    {
        if (SpaceLeft(drone) > 0)
        {
            _container.Insert(loot, Cargo(drone));
            DroneLog(drone.Comp, $"Получено: {Name(loot)}.");
        }
        else
        {
            DroneLog(drone.Comp, $"Брошено из-за нехватки места: {Name(loot)}.");
            QueueDel(loot);
        }
    }

    /// <summary>adventure_loot_generator: предмет, таблица техтоннелей или питомец в переноске.</summary>
    public void GiveLoot(Entity<ImperialExodroneComponent> drone, string lootId)
    {
        if (_proto.HasIndex<EntityPrototype>(lootId))
        {
            TryTransfer(drone, Spawn(lootId, MapCoordinates.Nullspace));
            return;
        }

        if (!_proto.TryIndex<ImperialExoLootPrototype>(lootId, out var loot))
            return;

        var options = new List<Action>();
        if (loot.Items.Count > 0)
            options.Add(() => TryTransfer(drone, Spawn(_random.Pick(loot.Items), MapCoordinates.Nullspace)));
        if (loot.Tables.Count > 0)
        {
            options.Add(() =>
            {
                if (!_proto.TryIndex<EntityTablePrototype>(_random.Pick(loot.Tables), out var table))
                    return;
                var spawn = _tables.GetSpawns(table).FirstOrDefault();
                if (spawn != default)
                    TryTransfer(drone, Spawn(spawn, MapCoordinates.Nullspace));
            });
        }
        if (loot.Pets.Count > 0)
        {
            options.Add(() =>
            {
                var carrier = Spawn(loot.Carrier, MapCoordinates.Nullspace);
                var pet = Spawn(_random.Pick(loot.Pets), MapCoordinates.Nullspace);
                if (!_storage.Insert(pet, carrier))
                    QueueDel(pet);
                TryTransfer(drone, carrier);
            });
        }

        if (options.Count > 0)
            _random.Pick(options)();
        else if (loot.Fallback != null)
            GiveLoot(drone, loot.Fallback);
    }

    #endregion

    #region Площадка

    private EntityUid? Fuel(EntityUid launcher)
    {
        var container = _container.EnsureContainer<ContainerSlot>(launcher, ImperialExodroneLauncherComponent.FuelContainer);
        return container.ContainedEntity;
    }

    private void UpdateLauncherVisuals(EntityUid launcher)
    {
        var fuel = Fuel(launcher);
        var type = fuel != null && TryComp<ImperialExodroneFuelComponent>(fuel, out var comp) && comp.Uses > 0 ? comp.FuelType : "none";
        _appearanceSystem.SetData(launcher, ImperialExodroneVisuals.Fuel, type);
    }

    [Dependency] private readonly SharedAppearanceSystem _appearanceSystem = default!;

    /// <summary>attackby(): гранула заправляется, дрон ставится на площадку; ломом — вынуть гранулу.</summary>
    private void OnLauncherInteractUsing(Entity<ImperialExodroneLauncherComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (HasComp<ImperialExodroneFuelComponent>(args.Used))
        {
            args.Handled = true;
            if (Fuel(ent) != null)
            {
                _popup.PopupEntity(Loc.GetString("imperial-exodrone-fuel-already"), ent, args.User);
                return;
            }
            _container.Insert(args.Used, _container.EnsureContainer<ContainerSlot>(ent, ImperialExodroneLauncherComponent.FuelContainer));
            UpdateLauncherVisuals(ent);
            return;
        }

        if (HasComp<ImperialExodroneComponent>(args.Used))
        {
            args.Handled = _hands.TryDrop(args.User, args.Used, Transform(ent).Coordinates);
            return;
        }

        if (_tool.HasQuality(args.Used, PryingQuality) && Fuel(ent) is { } fuel)
        {
            args.Handled = true;
            _container.Remove(fuel, _container.EnsureContainer<ContainerSlot>(ent, ImperialExodroneLauncherComponent.FuelContainer),
                destination: Transform(ent).Coordinates);
            _popup.PopupEntity(Loc.GetString("imperial-exodrone-fuel-removed", ("fuel", fuel)), ent, args.User);
            UpdateLauncherVisuals(ent);
        }
    }

    private void OnLauncherExamined(Entity<ImperialExodroneLauncherComponent> ent, ref ExaminedEvent args)
    {
        if (Fuel(ent) is { } fuel && TryComp<ImperialExodroneFuelComponent>(fuel, out var comp))
            args.PushMarkup(Loc.GetString("imperial-exodrone-launcher-fuel", ("fuel", fuel), ("uses", comp.Uses)));
        else
            args.PushMarkup(Loc.GetString("imperial-exodrone-launcher-nofuel"));
    }

    /// <summary>Площадка под дроном (locate() in loc).</summary>
    private EntityUid? PadUnder(EntityUid drone)
    {
        var xform = Transform(drone);
        if (_container.IsEntityInContainer(drone) || xform.MapID == MapId.Nullspace)
            return null;
        foreach (var ent in _lookup.GetEntitiesInRange(xform.Coordinates, PadUnderRange, LookupFlags.Static | LookupFlags.Sundries))
        {
            if (HasComp<ImperialExodroneLauncherComponent>(ent))
                return ent;
        }
        return null;
    }

    /// <summary>travel_error(): почему нельзя лететь (null — можно).</summary>
    public string? TravelError(Entity<ImperialExodroneComponent> drone)
    {
        switch (drone.Comp.Status)
        {
            case ImperialExodroneStatus.Idle:
                if (PadUnder(drone) is not { } pad)
                    return "Нет площадки запуска";
                if (Fuel(pad) is not { } fuel || !TryComp<ImperialExodroneFuelComponent>(fuel, out var comp))
                    return "На площадке нет топлива";
                return comp.Uses <= 0 ? "Топливо площадки израсходовано" : null;
            case ImperialExodroneStatus.Exploration:
                return drone.Comp.CurrentEvent != null ? "Занят" : null;
            default:
                return string.Empty;
        }
    }

    public float TravelCoefficient(Entity<ImperialExodroneComponent> drone)
    {
        if (drone.Comp.Status == ImperialExodroneStatus.Idle && PadUnder(drone) is { } pad && Fuel(pad) is { } fuel
            && TryComp<ImperialExodroneFuelComponent>(fuel, out var comp))
            return comp.Coefficient;
        return drone.Comp.TravelCoefficient;
    }

    /// <summary>check_blacklist(): живых существ в трюме не возят.</summary>
    private bool CheckBlacklist(EntityUid drone)
    {
        foreach (var item in Cargo(drone).ContainedEntities)
        {
            if (HasComp<MobStateComponent>(item) || AllContents(item).Any(HasComp<MobStateComponent>))
                return false;
        }
        return true;
    }

    private IEnumerable<EntityUid> AllContents(EntityUid uid)
    {
        if (!TryComp<ContainerManagerComponent>(uid, out var manager))
            yield break;
        foreach (var container in manager.Containers.Values)
        {
            foreach (var child in container.ContainedEntities)
            {
                yield return child;
                foreach (var nested in AllContents(child))
                    yield return nested;
            }
        }
    }

    #endregion

    #region Полёт

    /// <summary>launch_for(): со станции — заправка площадкой, полёт по дальности; между местами — по разнице дальностей.</summary>
    public void LaunchFor(Entity<ImperialExodroneComponent> drone, Site? target)
    {
        var comp = drone.Comp;
        var location = GetSite(comp.Location);
        if (location == null)
        {
            if (PadUnder(drone) is { } pad && Fuel(pad) is { } fuel && TryComp<ImperialExodroneFuelComponent>(fuel, out var fuelComp))
            {
                comp.TravelCoefficient = fuelComp.Coefficient;
                fuelComp.Uses--;
                if (fuelComp.Uses <= 0)
                    QueueDel(fuel);
                comp.LastPad = pad;
                _audio.PlayPvs(LaunchSound, pad);
                Spawn(EffectSparks, Transform(pad).Coordinates);
                UpdateLauncherVisuals(pad);
                DroneLog(comp, $"Запуск с площадки {Name(pad)}, курс на {target?.DisplayName ?? "станцию"}.");
            }
        }
        else
        {
            DroneLog(comp, $"Вылет с {location.DisplayName}, курс на {target?.DisplayName ?? "станцию"}.");
        }

        comp.Status = ImperialExodroneStatus.Travel;
        _transform.DetachEntity(drone, Transform(drone));

        var distance = target?.Distance ?? location?.Distance ?? 1;
        if (location != null && target != null)
            distance = Math.Max(Math.Abs(target.Distance - location.Distance), 1);

        comp.TravelTarget = target?.Id;
        comp.TravelTime = TimeSpan.FromSeconds(comp.TravelCoefficient * distance);
        comp.TravelEnd = _timing.CurTime + comp.TravelTime;
    }

    /// <summary>finish_travel(): прибытие на место или посадка на площадку (иначе — аварийная капсула на станцию).</summary>
    private void FinishTravel(Entity<ImperialExodroneComponent> drone)
    {
        var comp = drone.Comp;
        comp.Location = comp.TravelTarget;
        var site = GetSite(comp.Location);
        if (site != null)
        {
            var known = site.Revealed;
            site.Revealed = true;
            DroneLog(comp, known ? $"Прибытие: {site.DisplayName}." : $"Обнаружено: {site.Name} ({site.Coordinates}).");
            comp.Status = ImperialExodroneStatus.Exploration;
            return;
        }

        comp.Location = null;
        comp.Status = ImperialExodroneStatus.Idle;
        var pad = comp.LastPad is { } last && !Deleted(last) ? last : FindAnyPad();
        if (pad is { } landing)
        {
            _transform.SetCoordinates(drone, Transform(landing).Coordinates);
            DroneLog(comp, $"Прибытие на станцию. Посадка на {Name(landing)}.");
            return;
        }

        if (_places.RandomFreeTile() is { } tile)
        {
            _pods.Launch(tile, new List<EntityUid> { drone }, false);
            DroneLog(comp, "Прибытие на станцию. Аварийная посадка.");
        }
    }

    private EntityUid? FindAnyPad()
    {
        var query = EntityQueryEnumerator<ImperialExodroneLauncherComponent>();
        return query.MoveNext(out var uid, out _) ? uid : null;
    }

    private void SetBusy(Entity<ImperialExodroneComponent> drone, string message, float seconds, Action finished)
    {
        drone.Comp.Status = ImperialExodroneStatus.Busy;
        drone.Comp.BusyMessage = message;
        drone.Comp.BusyEnd = _timing.CurTime + TimeSpan.FromSeconds(seconds);
        drone.Comp.BusyFinished = finished;
    }

    private void UpdateDrones(TimeSpan now)
    {
        var query = EntityQueryEnumerator<ImperialExodroneComponent>();
        var changed = false;
        while (query.MoveNext(out var uid, out var drone))
        {
            if (drone.Status == ImperialExodroneStatus.Travel && now >= drone.TravelEnd)
            {
                FinishTravel((uid, drone));
                changed = true;
            }
            else if (drone.Status == ImperialExodroneStatus.Busy && now >= drone.BusyEnd)
            {
                var finished = drone.BusyFinished;
                drone.BusyFinished = null;
                drone.BusyMessage = string.Empty;
                finished?.Invoke();
                changed = true;
            }
        }

        if (changed)
            UpdateAllUis();
    }

    #endregion

    #region События

    /// <summary>is_targetable(): к ресурсам и торговцам можно вернуться, пока что-то осталось.</summary>
    private static bool IsTargetable(ImperialExoEventInstance e) =>
        e.Proto?.Kind is ImperialExoEventKind.Resource or ImperialExoEventKind.Trader && e.Amount > 0;

    /// <summary>explore_site(): случайное непосещённое событие или выбранное повторно.</summary>
    public void Explore(Entity<ImperialExodroneComponent> drone, string? eventId)
    {
        if (GetSite(drone.Comp.Location) is not { } site)
            return;

        ImperialExoEventInstance? chosen;
        if (eventId != null)
        {
            chosen = site.Events.FirstOrDefault(e => e.Id == eventId);
            if (chosen == null || !IsTargetable(chosen))
                return;
        }
        else
        {
            var unvisited = site.Events.Where(e => !e.Visited).ToList();
            if (unvisited.Count == 0)
            {
                DroneLog(drone.Comp, $"Похоже, вокруг {site.Name} больше ничего интересного.");
                return;
            }
            chosen = _random.Pick(unvisited);
        }

        Encounter(drone, site, chosen);
    }

    private void Encounter(Entity<ImperialExodroneComponent> drone, Site site, ImperialExoEventInstance e)
    {
        if (!e.Visited)
        {
            var log = DiscoveryMessage(drone.Comp, site, e);
            if (!string.IsNullOrEmpty(log))
                DroneLog(drone.Comp, log);
        }
        e.Visited = true;

        if (e.Adventure != null)
        {
            StartAdventure(drone, site, e.Adventure);
            return;
        }

        if (e.Proto == null)
            return; // fluff: только запись в журнале

        drone.Comp.CurrentEvent = e;
    }

    private string? DiscoveryMessage(ImperialExodroneComponent drone, Site site, ImperialExoEventInstance e)
    {
        if (e.Adventure == null && e.Proto == null)
            return PickFlavor(site.Fluff, "Ничего интересного.");

        if (e.Proto?.Kind == ImperialExoEventKind.Trader)
        {
            if (e.Proto.RequiresTranslator && !HasTool(drone, "translator"))
                return $"Встречен {e.Name}, но без переводчика не понять, чего он хочет.";
            return $"Встречен {e.Name}: готов обменять {GiveName(e)} на {WantName(e)}.";
        }

        return e.DiscoveryLog;
    }

    private string WantName(ImperialExoEventInstance e) => e.Wanted != null && e.Proto!.Wants.TryGetValue(e.Wanted, out var n) ? n : "?";
    private string GiveName(ImperialExoEventInstance e) => e.Given != null && e.Proto!.Gives.TryGetValue(e.Given, out var n) ? n : "?";

    /// <summary>build_ui_event().</summary>
    public ImperialExoEventData EventData(ImperialExodroneComponent drone, ImperialExoEventInstance e)
    {
        var proto = e.Proto!;
        var data = new ImperialExoEventData
        {
            Image = proto.Image,
            Skippable = proto.Kind != ImperialExoEventKind.Danger,
            IgnoreText = proto.IgnoreText,
            ActionText = proto.ActionText,
            ActionEnabled = true,
        };

        switch (proto.Kind)
        {
            case ImperialExoEventKind.Resource:
                data.Description = e.Description + "\n" + (HasTool(drone, proto.Tool) ? proto.HasToolDescription : proto.NoToolDescription);
                data.ActionEnabled = e.Amount > 0 && HasTool(drone, proto.Tool);
                break;
            case ImperialExoEventKind.Danger:
                var escape = HasTool(drone, proto.Tool);
                data.Description = e.Description + "\n" + (escape ? proto.HasToolDescription : proto.NoToolDescription);
                data.ActionText = escape ? proto.HasToolActionText : proto.NoToolActionText;
                break;
            case ImperialExoEventKind.Trader:
                data.Image = "trade";
                if (proto.RequiresTranslator && !HasTool(drone, "translator"))
                {
                    data.Description = $"Вы встречаете: {e.Name}, но без переводчика не понять, чего он хочет.";
                    data.ActionEnabled = false;
                }
                else
                {
                    data.Description = $"Вы встречаете: {e.Name}. Готов обменять {WantName(e)} на {GiveName(e)}" +
                                       (e.Amount > 1 ? $" (ещё {e.Amount} раз)." : ".");
                    data.ActionEnabled = e.Amount > 0 && FindWanted(drone, e) != null;
                }
                break;
        }

        return data;
    }

    private EntityUid? FindWanted(ImperialExodroneComponent drone, ImperialExoEventInstance e)
    {
        if (e.Wanted == null)
            return null;
        var owner = drone.Owner;
        foreach (var item in Cargo(owner).ContainedEntities)
        {
            var id = MetaData(item).EntityPrototype?.ID;
            if (id == null)
                continue;
            if (id == e.Wanted || _proto.EnumerateParents<EntityPrototype>(id).Any(p => p.ID == e.Wanted))
                return item;
        }
        return null;
    }

    /// <summary>fire(): ресурс — добыча с задержкой, опасность — урон без инструмента, торговец — обмен.</summary>
    public void FireEvent(Entity<ImperialExodroneComponent> drone)
    {
        if (drone.Comp.CurrentEvent is not { Proto: { } proto } e)
            return;

        switch (proto.Kind)
        {
            case ImperialExoEventKind.Resource:
                if (e.Amount <= 0 || !HasTool(drone.Comp, proto.Tool))
                    break;
                e.Amount--;
                drone.Comp.CurrentEvent = null;
                void Finish()
                {
                    drone.Comp.Status = ImperialExodroneStatus.Exploration;
                    DroneLog(drone.Comp, e.SuccessLog ?? proto.SuccessLog);
                    if (e.Material != null)
                        TryTransfer(drone, Spawn(e.Material, MapCoordinates.Nullspace));
                    else if (proto.Loot != null)
                        GiveLoot(drone, proto.Loot);
                }
                if (proto.Delay > 0)
                    SetBusy(drone, proto.DelayMessage, proto.Delay, Finish);
                else
                    Finish();
                return;

            case ImperialExoEventKind.Danger:
                drone.Comp.CurrentEvent = null;
                if (HasTool(drone.Comp, proto.Tool))
                    DroneLog(drone.Comp, e.AvoidLog ?? proto.AvoidLog);
                else
                    Damage(drone, proto.Damage);
                return;

            case ImperialExoEventKind.Trader:
                if (e.Amount <= 0 || proto.RequiresTranslator && !HasTool(drone.Comp, "translator") || FindWanted(drone.Comp, e) is not { } good)
                    break;
                e.Amount--;
                DroneLog(drone.Comp, $"Обменяно: {Name(good)} на {GiveName(e)}.");
                _container.Remove(good, Cargo(drone));
                QueueDel(good);
                if (e.Given != null)
                    TryTransfer(drone, Spawn(e.Given, MapCoordinates.Nullspace));
                break;
        }

        drone.Comp.CurrentEvent = null;
    }

    public void SkipEvent(Entity<ImperialExodroneComponent> drone)
    {
        if (drone.Comp.CurrentEvent?.Proto is { Kind: not ImperialExoEventKind.Danger })
            drone.Comp.CurrentEvent = null;
    }

    #endregion

    #region Приключения

    private void StartAdventure(Entity<ImperialExodroneComponent> drone, Site site, ImperialExoAdventure adventure)
    {
        drone.Comp.Adventure = adventure;
        drone.Comp.Status = ImperialExodroneStatus.Adventure;

        adventure.Finished = result =>
        {
            adventure.Finished = null;
            adventure.DelayStarted = null;
            drone.Comp.Adventure = null;
            switch (result)
            {
                case ImperialExoAdventure.Result.Success:
                    drone.Comp.Status = ImperialExodroneStatus.Exploration;
                    if (adventure.LootCategories.Count > 0)
                        GiveLoot(drone, _random.Pick(adventure.LootCategories));
                    break;
                case ImperialExoAdventure.Result.Damage:
                    drone.Comp.Status = ImperialExodroneStatus.Exploration;
                    Damage(drone, drone.Comp.MaxIntegrity * 0.5f);
                    break;
                default:
                    Destroy(drone);
                    break;
            }
        };

        adventure.DelayStarted = (seconds, message, exit) =>
        {
            SetBusy(drone, message, seconds, () =>
            {
                drone.Comp.Status = ImperialExodroneStatus.Adventure;
                adventure.NavigateTo(exit);
            });
        };

        adventure.Start(drone.Comp.Tools);
    }

    /// <summary>updateKeywords(): $$SITE_NAME и $$Качество.</summary>
    private string Keywords(ImperialExodroneComponent drone, string text)
    {
        return KeywordRegex.Replace(text, match =>
        {
            var key = match.Groups[1].Value;
            if (key == "SITE_NAME")
                return GetSite(drone.Location)?.DisplayName ?? string.Empty;
            return drone.Adventure?.Qualities.TryGetValue(key, out var value) == true && value != null ? value.ToString() : string.Empty;
        });
    }

    #endregion
}
