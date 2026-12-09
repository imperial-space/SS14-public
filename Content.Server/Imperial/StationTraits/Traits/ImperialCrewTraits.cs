using System.Linq;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Rules;
using Content.Server.Imperial.Cargo;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Spawners.EntitySystems;
using Content.Server.Station.Systems;
using Content.Shared.Chat;
using Content.Shared.Drunk;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Imperial.Mood;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Movement.Components;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.Stacks;
using Content.Shared.Standing;
using Content.Shared.Storage.EntitySystems;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Content.Server.Imperial.Mood;

namespace Content.Server.Imperial.StationTraits.Traits;

/// <summary>Откуда экипаж начинает смену (get_roundstart_spawn_point TG).</summary>
public enum ImperialTraitArrivalMode : byte
{
    /// <summary>late_arrivals: все прилетают шаттлом прибытия.</summary>
    LateArrivals,

    /// <summary>random_spawns: капсулами в случайные коридоры.</summary>
    RandomPods,

    /// <summary>hangover: просыпаются после вечеринки в спальнях и баре.</summary>
    Hangover,
}

[RegisterComponent]
public sealed partial class ImperialTraitArrivalComponent : Component
{
    [DataField(required: true)]
    public ImperialTraitArrivalMode Mode;

    /// <summary>random_spawns_possible = FALSE: силиконы и заключённые остаются на своих местах.</summary>
    [DataField]
    public List<ProtoId<JobPrototype>> Excluded = new() { "StationAi", "Borg", "Prisoner" };

    /// <summary>hangover: каждый опоздавший с вероятностью 35% надевает что-то с вечеринки.</summary>
    [DataField]
    public List<EntProtoId> Hats = new();

    [DataField]
    public float HatChance = 0.35f;

    /// <summary>hangover: что остаётся вокруг проснувшегося.</summary>
    [DataField]
    public EntProtoId? Vomit;

    [DataField]
    public EntProtoId? Bottle;

    /// <summary>Комнаты похмелья: с кроватями (спальни) и бар.</summary>
    [DataField]
    public List<EntProtoId> HangoverMarkers = new();

    [DataField]
    public ProtoId<ImperialMoodEventPrototype>? HangoverMood;

    [DataField]
    public float MakeHungoverChance = 0.5f;

    [DataField]
    public float MakeHungoverChance2 = 0.6f;

    [DataField]
    public float MakeHungoverChance3 = 0.7f;
}

/// <summary>Что выдать при появлении: всем или отдельным должностям (поставка бананиума клоуну).</summary>
[RegisterComponent]
public sealed partial class ImperialTraitSpawnGiftsComponent : Component
{
    [DataField]
    public Dictionary<ProtoId<JobPrototype>, List<EntProtoId>> Jobs = new();

    [DataField]
    public List<EntProtoId> Everyone = new();
}

/// <summary>premium_internals_box: в аварийной коробке ещё фальшфейер и рация.</summary>
[RegisterComponent]
public sealed partial class ImperialTraitPremiumBoxComponent : Component
{
    [DataField]
    public List<EntProtoId> Extra = new();

    /// <summary>Прототипы аварийных коробок начинаются так.</summary>
    [DataField]
    public string BoxPrefix = "BoxSurvival";
}

/// <summary>birthday: колпаки и игрушки всем, именинник объявляется через 10 секунд после начала смены.</summary>
[RegisterComponent]
public sealed partial class ImperialTraitBirthdayComponent : Component
{
    [DataField]
    public Dictionary<EntProtoId, float> Hats = new();

    [DataField]
    public Dictionary<EntProtoId, float> Toys = new();

    [DataField]
    public EntProtoId Invitation = "ImperialBirthdayInvitation";

    [DataField]
    public TimeSpan AnnounceDelay = TimeSpan.FromSeconds(10);

    [DataField]
    public SoundSpecifier Horn = new SoundPathSpecifier("/Audio/Imperial/StationTraits/party_horn.ogg");

    [DataField]
    public ProtoId<ImperialMoodEventPrototype> Mood = "birthday";

    [ViewVariables]
    public TimeSpan? AnnounceAt;

    [ViewVariables]
    public EntityUid? Person;

    [ViewVariables]
    public string? PersonName;

    [ViewVariables]
    public int PersonAge;
}

/// <summary>deathrattle_department / deathrattle_all: смерть одного слышат все с тем же имплантом.</summary>
[RegisterComponent]
public sealed partial class ImperialTraitDeathrattleComponent : Component
{
    /// <summary>Пусто — вся станция.</summary>
    [DataField]
    public List<ProtoId<DepartmentPrototype>> Departments = new();

    [DataField]
    public SoundSpecifier Knell = new SoundCollectionSpecifier("ImperialDeathrattleKnell");
}

/// <summary>Носитель импланта предсмертного хрипа: группа — правило особенности.</summary>
[RegisterComponent]
public sealed partial class ImperialDeathrattleComponent : Component
{
    [ViewVariables]
    public EntityUid Group;
}

/// <summary>
/// assistant_gimmicks и colored_assistants: ассистент получает случайный набор снаряжения или комбинезон
/// из выбранной на смену гаммы.
/// </summary>
[RegisterComponent]
public sealed partial class ImperialTraitAssistantsComponent : Component
{
    [DataField]
    public ProtoId<JobPrototype> Job = "Passenger";

    /// <summary>gimmick: набор снаряжения → outfit_weight.</summary>
    [DataField]
    public Dictionary<ProtoId<StartingGearPrototype>, float> Gimmicks = new();

    /// <summary>colored_assistant: гаммы комбинезонов, одна выбирается на смену. Пустая гамма — один случайный цвет.</summary>
    [DataField]
    public List<ImperialTraitColorScheme> Schemes = new();

    /// <summary>Все одноцветные комбинезоны: из них берётся цвет для сплошной гаммы.</summary>
    [DataField]
    public List<ImperialTraitJumpsuit> Solid = new();

    [ViewVariables]
    public List<ImperialTraitJumpsuit>? Chosen;

    [ViewVariables]
    public int Counter;
}

[DataDefinition]
public sealed partial class ImperialTraitColorScheme
{
    [DataField]
    public List<ImperialTraitJumpsuit> Suits = new();
}

[DataDefinition]
public sealed partial class ImperialTraitJumpsuit
{
    [DataField(required: true)]
    public EntProtoId Suit;

    [DataField(required: true)]
    public EntProtoId Skirt;
}

/// <summary>wallets: каждому кошелёк, в него переходят деньги со счёта и мелочь.</summary>
[RegisterComponent]
public sealed partial class ImperialTraitWalletsComponent : Component
{
    [DataField]
    public EntProtoId Wallet = "ImperialWallet";

    [DataField]
    public EntProtoId Cash = "SpaceCash";

    /// <summary>wallet_storage: что ещё бывает в кошельке.</summary>
    [DataField]
    public List<EntProtoId> Trinkets = new();
}

/// <summary>skub: каждый за скуб или против (кнопки в лобби у нас нет — выбор случайный, как у не выбравших в TG).</summary>
[RegisterComponent]
public sealed partial class ImperialTraitSkubComponent : Component
{
    [DataField]
    public List<EntProtoId> Pro = new();

    [DataField]
    public List<EntProtoId> Anti = new();
}

/// <summary>
/// Особенности, срабатывающие при появлении экипажа: COMSIG_GLOB_JOB_AFTER_SPAWN и get_roundstart_spawn_point TG.
/// </summary>
public sealed class ImperialCrewTraitsSystem : EntitySystem
{
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly Robust.Shared.Timing.IGameTiming _timing = default!;
    [Dependency] private readonly IChatManager _chatManager = default!;
    [Dependency] private readonly Content.Server.GameTicking.GameTicker _ticker = default!;
    [Dependency] private readonly StationSpawningSystem _spawning = default!;
    [Dependency] private readonly ArrivalsSystem _arrivals = default!;
    [Dependency] private readonly ImperialStationPlacesSystem _places = default!;
    [Dependency] private readonly ImperialSupplyPodSystem _pods = default!;
    [Dependency] private readonly InventorySystem _inventory = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedStorageSystem _storage = default!;
    [Dependency] private readonly SharedDrunkSystem _drunk = default!;
    [Dependency] private readonly StandingStateSystem _standing = default!;
    [Dependency] private readonly SharedTransformSystem _xform = default!;
    [Dependency] private readonly ChatSystem _chat = default!;
    [Dependency] private readonly AudioSystem _audio = default!;
    [Dependency] private readonly SharedStackSystem _stack = default!;
    [Dependency] private readonly ImperialBankSystem _bank = default!;
    [Dependency] private readonly SharedMindSystem _mind = default!;
    [Dependency] private readonly SharedJobSystem _jobs = default!;

    private const float SpawnCompleteChance = 0.5f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerSpawningEvent>(OnSpawning,
            before: new[] { typeof(ArrivalsSystem), typeof(SpawnPointSystem) },
            after: new[] { typeof(ContainerSpawnPointSystem) });
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawnComplete);
        SubscribeLocalEvent<ImperialDeathrattleComponent, MobStateChangedEvent>(OnDeathrattle);
    }

    private IEnumerable<T> Active<T>() where T : Component
    {
        return _ticker.GetActiveGameRules<T>().Select(r => r.Comp);
    }

    // ───────────── Где начинается смена ─────────────

    private void OnSpawning(PlayerSpawningEvent ev)
    {
        if (ev.SpawnResult != null || _ticker.RunLevel == GameRunLevel.InRound && !Active<ImperialTraitArrivalComponent>().Any())
            return;
        foreach (var trait in Active<ImperialTraitArrivalComponent>())
        {
            // Латджойн и так прилетает шаттлом; особенности TG меняют только начало смены.
            if (_ticker.RunLevel == GameRunLevel.InRound || ev.Job is not { } job || trait.Excluded.Contains(job))
                return;

            EntityCoordinates? spot = trait.Mode switch
            {
                ImperialTraitArrivalMode.LateArrivals => ArrivalsSpot(ev.Station),
                ImperialTraitArrivalMode.RandomPods => _places.RandomFreeTile(r => r.Tiles.Count > 200 && !r.Maintenance && !r.Command),
                ImperialTraitArrivalMode.Hangover => HangoverSpot(trait),
                _ => null,
            };
            if (spot is not { } coords)
                return;
            ev.SpawnResult = _spawning.SpawnPlayerMob(coords, ev.Job, ev.HumanoidCharacterProfile, ev.Station);
            if (trait.Mode == ImperialTraitArrivalMode.LateArrivals)
            {
                EnsureComp<PendingClockInComponent>(ev.SpawnResult.Value);
                EnsureComp<AutoOrientComponent>(ev.SpawnResult.Value);
            }
            return;
        }
    }

    /// <summary>get_latejoin_spawn_point: точки опоздавших на шаттле прибытия, а без него — на станции.</summary>
    private EntityCoordinates? ArrivalsSpot(EntityUid? station)
    {
        var arrivalsMap = MapId.Nullspace;
        var shuttles = EntityQueryEnumerator<ArrivalsShuttleComponent, TransformComponent>();
        if (shuttles.MoveNext(out _, out _, out var shuttleXform))
            arrivalsMap = shuttleXform.MapID;
        var onShuttle = new List<EntityCoordinates>();
        var onStation = new List<EntityCoordinates>();
        var points = EntityQueryEnumerator<Content.Server.Spawners.Components.SpawnPointComponent, TransformComponent>();
        while (points.MoveNext(out var uid, out var point, out var xform))
        {
            if (point.SpawnType != Content.Server.Spawners.Components.SpawnPointType.LateJoin)
                continue;
            if (xform.MapID == arrivalsMap)
                onShuttle.Add(xform.Coordinates);
            else if (station == null || _places.OnStation(uid))
                onStation.Add(xform.Coordinates);
        }
        var pool = onShuttle.Count > 0 ? onShuttle : onStation;
        return pool.Count > 0 ? _random.Pick(pool) : null;
    }

    /// <summary>/obj/effect/landmark/start/hangover: в спальнях и баре, рядом с кроватью или стойкой.</summary>
    private EntityCoordinates? HangoverSpot(ImperialTraitArrivalComponent trait)
    {
        var rooms = new HashSet<ImperialStationRoom>();
        var query = EntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out var ent, out var meta))
        {
            if (meta.EntityPrototype is { } proto && trait.HangoverMarkers.Contains(proto.ID) && _places.OnStation(ent) &&
                _places.RoomOf(ent) is { } room)
                rooms.Add(room);
        }
        return rooms.Count > 0 ? _places.RandomFreeTile(rooms.Contains) : null;
    }

    // ───────────── После появления ─────────────

    private void OnSpawnComplete(PlayerSpawnCompleteEvent ev)
    {
        var mob = ev.Mob;
        var job = ev.JobId;

        foreach (var trait in Active<ImperialTraitArrivalComponent>())
        {
            if (job == null || trait.Excluded.Contains(job))
                continue;
            if (trait.Mode == ImperialTraitArrivalMode.Hangover)
            {
                if (!ev.LateJoin)
                    MakeHungover(mob, trait);
                else if (trait.Hats.Count > 0 && _random.Prob(trait.HatChance))
                    Equip(mob, Spawn(_random.Pick(trait.Hats), Transform(mob).Coordinates), "head", replace: true);
            }
            else if (trait.Mode == ImperialTraitArrivalMode.RandomPods && !ev.LateJoin)
            {
                // Экипаж доставлен капсулами: человек садится в капсулу и падает на свою клетку.
                _pods.Launch(Transform(mob).Coordinates, new List<EntityUid> { mob }, false);
            }
        }

        foreach (var trait in Active<ImperialTraitSpawnGiftsComponent>())
        {
            foreach (var item in trait.Everyone)
                Give(mob, item);
            if (job != null && trait.Jobs.TryGetValue(job, out var items))
            {
                foreach (var item in items)
                    Give(mob, item);
            }
        }

        foreach (var trait in Active<ImperialTraitPremiumBoxComponent>())
            UpgradeBoxes(mob, trait);

        foreach (var trait in _ticker.GetActiveGameRules<ImperialTraitBirthdayComponent>())
            BirthdayGifts(mob, trait);

        foreach (var trait in _ticker.GetActiveGameRules<ImperialTraitDeathrattleComponent>())
        {
            if (trait.Comp.Departments.Count == 0 || job != null && trait.Comp.Departments.Any(d =>
                    _proto.TryIndex(d, out var dept) && dept.Roles.Contains(job!)))
                EnsureComp<ImperialDeathrattleComponent>(mob).Group = trait;
        }

        foreach (var trait in Active<ImperialTraitAssistantsComponent>())
        {
            if (job != null && job == trait.Job.Id)
                DressAssistant(mob, trait);
        }

        foreach (var trait in Active<ImperialTraitWalletsComponent>())
            GiveWallet(mob, trait);

        foreach (var trait in Active<ImperialTraitSkubComponent>())
        {
            foreach (var item in _random.Prob(SpawnCompleteChance) ? trait.Pro : trait.Anti)
            {
                var ent = Spawn(item, Transform(mob).Coordinates);
                if (!Equip(mob, ent, "outerClothing", replace: false))
                    Stash(mob, ent);
            }
        }
    }

    /// <summary>make_hungover: лёжа, тошнит, пьяный или «под чем-то», рядом бутылки и рвота.</summary>
    private void MakeHungover(EntityUid mob, ImperialTraitArrivalComponent trait)
    {
        _standing.Down(mob);
        if (_random.Prob(trait.MakeHungoverChance))
            _drunk.TryApplyDrunkenness(mob, TimeSpan.FromSeconds(_random.Next(15, 26)));
        else
            _drunk.TryApplyDrunkenness(mob, TimeSpan.FromSeconds(_random.Next(30, 41)));
        if (trait.HangoverMood is { } mood)
        {
            var ev = new ImperialMoodAddEvent("hungover", mood);
            RaiseLocalEvent(mob, ref ev);
        }

        var coords = Transform(mob).Coordinates;
        if (trait.Vomit is { } vomit && _random.Prob(trait.MakeHungoverChance2))
            Spawn(vomit, coords);
        if (trait.Bottle is { } bottle && _random.Prob(trait.MakeHungoverChance3))
        {
            for (var i = _random.Next(1, 4); i > 0; i--)
                Spawn(bottle, coords.Offset(_random.NextVector2(0.4f, 1.2f)));
        }
    }

    private void UpgradeBoxes(EntityUid mob, ImperialTraitPremiumBoxComponent trait)
    {
        foreach (var box in AllCarried(mob))
        {
            if (MetaData(box).EntityPrototype is not { } proto || !proto.ID.StartsWith(trait.BoxPrefix))
                continue;
            foreach (var extra in trait.Extra)
            {
                var item = Spawn(extra, Transform(mob).Coordinates);
                if (!_storage.Insert(box, item, out _, playSound: false))
                    Stash(mob, item);
            }
            _metaRename(box);
        }
    }

    private void _metaRename(EntityUid box)
    {
        var meta = MetaData(box);
        if (!meta.EntityName.StartsWith(Loc.GetString("imperial-trait-premium-box-prefix")))
            EntityManager.System<MetaDataSystem>().SetEntityName(box, Loc.GetString("imperial-trait-premium-box-name", ("name", meta.EntityName)), meta);
    }

    /// <summary>Всё, что человек несёт: слоты, руки и содержимое рюкзака.</summary>
    private IEnumerable<EntityUid> AllCarried(EntityUid mob)
    {
        var result = new List<EntityUid>();
        var slots = _inventory.GetSlotEnumerator(mob);
        while (slots.NextItem(out var item))
        {
            result.Add(item);
            if (TryComp<Content.Shared.Storage.StorageComponent>(item, out var storage))
                result.AddRange(storage.Container.ContainedEntities);
        }
        result.AddRange(_hands.EnumerateHeld(mob));
        return result;
    }

    // ───────────── День рождения ─────────────

    private void BirthdayGifts(EntityUid mob, Entity<ImperialTraitBirthdayComponent> trait)
    {
        var coords = Transform(mob).Coordinates;
        if (trait.Comp.Hats.Count > 0)
        {
            var hat = Spawn(Weighted(trait.Comp.Hats), coords);
            if (!Equip(mob, hat, "head", replace: false))
                Stash(mob, hat);
        }
        if (trait.Comp.Toys.Count > 0)
            Give(mob, Weighted(trait.Comp.Toys));
        // Опоздавшие после поздравления получают приглашение на праздник.
        if (trait.Comp.PersonName is { } name)
        {
            var card = Spawn(trait.Comp.Invitation, coords);
            EntityManager.System<MetaDataSystem>().SetEntityDescription(card,
                Loc.GetString("imperial-trait-birthday-invitation-desc", ("name", name)));
            Give(mob, card);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        foreach (var trait in _ticker.GetActiveGameRules<ImperialTraitBirthdayComponent>())
        {
            var comp = trait.Comp;
            if (comp.AnnounceAt == null && comp.PersonName == null)
                comp.AnnounceAt = _timing.CurTime + comp.AnnounceDelay;
            if (comp.AnnounceAt is not { } at || _timing.CurTime < at)
                continue;
            comp.AnnounceAt = null;
            AnnounceBirthday(trait);
        }
    }

    /// <summary>announce_birthday: случайный член экипажа с должностью.</summary>
    private void AnnounceBirthday(Entity<ImperialTraitBirthdayComponent> trait)
    {
        var comp = trait.Comp;
        if (comp.Person == null)
        {
            var options = new List<EntityUid>();
            var humans = EntityQueryEnumerator<HumanoidProfileComponent, ActorComponent>();
            while (humans.MoveNext(out var human, out _, out _))
            {
                if (_mind.GetMind(human) is { } mind && _jobs.MindTryGetJobId(mind, out var humanJob) && humanJob != null &&
                    _places.OnStation(human))
                    options.Add(human);
            }
            if (options.Count > 0)
                comp.Person = _random.Pick(options);
        }

        if (comp.Person is { } person && !TerminatingOrDeleted(person))
        {
            comp.PersonName = Name(person);
            comp.PersonAge = TryComp<HumanoidProfileComponent>(person, out var profile) ? profile.Age : 30;
            _audio.PlayPvs(comp.Horn, person);
            var ev = new ImperialMoodAddEvent("birthday", comp.Mood);
            RaiseLocalEvent(person, ref ev);
        }
        comp.PersonName ??= Loc.GetString("imperial-trait-birthday-nobody");
        _chat.DispatchGlobalAnnouncement(Loc.GetString("imperial-trait-birthday-announcement",
                ("name", comp.PersonName), ("age", comp.Person != null ? comp.PersonAge + 1 : 255)),
            Loc.GetString("imperial-station-traits-report-sender"), colorOverride: Color.FromHex("#4c8fd0"));
    }

    // ───────────── Предсмертный хрип ─────────────

    private void OnDeathrattle(Entity<ImperialDeathrattleComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
            return;
        var name = _mind.GetMind(ent) is { } mind && TryComp<MindComponent>(mind, out var mindComp) && mindComp.CharacterName != null
            ? mindComp.CharacterName
            : Name(ent);
        var place = _places.NearestBeacon(ent) ?? Loc.GetString("imperial-trait-deathrattle-nowhere");
        var sound = TryComp<ImperialTraitDeathrattleComponent>(ent.Comp.Group, out var group) ? group.Knell : null;
        var message = Loc.GetString("imperial-trait-deathrattle-message", ("name", name), ("place", place));

        var members = EntityQueryEnumerator<ImperialDeathrattleComponent, ActorComponent>();
        var resolved = sound != null ? _audio.ResolveSound(sound) : null;
        while (members.MoveNext(out var member, out var comp, out var actor))
        {
            if (member == ent.Owner || comp.Group != ent.Comp.Group)
                continue;
            _chatManager.ChatMessageToOne(ChatChannel.Local, message, message, EntityUid.Invalid, false, actor.PlayerSession.Channel);
            if (resolved != null)
                _audio.PlayGlobal(resolved, actor.PlayerSession, AudioParams.Default.WithVolume(2));
        }
    }

    // ───────────── Ассистенты ─────────────

    private void DressAssistant(EntityUid mob, ImperialTraitAssistantsComponent trait)
    {
        if (trait.Gimmicks.Count > 0)
        {
            var gear = Weighted(trait.Gimmicks);
            if (!_proto.TryIndex(gear, out var gearProto))
                return;
            // Снаряжение ложится поверх: занятые слоты освобождаются под вещи набора.
            foreach (var (slot, _) in gearProto.Equipment)
            {
                if (_inventory.TryUnequip(mob, slot, out var old, silent: true, force: true))
                    QueueDel(old);
            }
            _spawning.EquipStartingGear(mob, gear);
            return;
        }

        if (trait.Schemes.Count == 0)
            return;
        if (trait.Chosen == null)
        {
            var scheme = _random.Pick(trait.Schemes);
            trait.Chosen = scheme.Suits.Count > 0 ? scheme.Suits : new List<ImperialTraitJumpsuit> { _random.Pick(trait.Solid) };
        }
        trait.Counter++;
        var pick = trait.Chosen[trait.Counter % trait.Chosen.Count];
        // Юбка остаётся юбкой: по прототипу выданной формы.
        var skirt = _inventory.TryGetSlotEntity(mob, "jumpsuit", out var current) &&
                    MetaData(current.Value).EntityPrototype?.ID.Contains("Jumpskirt") == true;
        var suit = Spawn(skirt ? pick.Skirt : pick.Suit, Transform(mob).Coordinates);
        if (!Equip(mob, suit, "jumpsuit", replace: true))
            QueueDel(suit);
    }

    // ───────────── Кошельки ─────────────

    private void GiveWallet(EntityUid mob, ImperialTraitWalletsComponent trait)
    {
        var coords = Transform(mob).Coordinates;
        var wallet = Spawn(trait.Wallet, coords);
        if (_bank.AccountOf(mob) is { } account && account.Balance > 0)
        {
            var amount = account.Balance;
            _bank.Adjust(account, -amount, Loc.GetString("imperial-trait-wallets-withdraw"));
            var cash = Spawn(trait.Cash, coords);
            _stack.SetCount(cash, amount);
            _storage.Insert(wallet, cash, out _, playSound: false);
        }
        if (trait.Trinkets.Count > 0)
        {
            var trinket = Spawn(_random.Pick(trait.Trinkets), coords);
            if (!_storage.Insert(wallet, trinket, out _, playSound: false))
                QueueDel(trinket);
        }
        Give(mob, wallet);
    }

    // ───────────── Вспомогательное ─────────────

    /// <summary>pick_weight.</summary>
    private T Weighted<T>(Dictionary<T, float> options) where T : notnull
    {
        var roll = _random.NextFloat(options.Values.Sum());
        foreach (var (key, weight) in options)
        {
            roll -= weight;
            if (roll <= 0)
                return key;
        }
        return options.Keys.Last();
    }

    private bool Equip(EntityUid mob, EntityUid item, string slot, bool replace)
    {
        if (replace && _inventory.TryUnequip(mob, slot, out var old, silent: true, force: true))
            QueueDel(old);
        return _inventory.TryEquip(mob, item, slot, silent: true, force: true);
    }

    /// <summary>equip_to_storage: в рюкзак, иначе в руки, иначе под ноги.</summary>
    private void Stash(EntityUid mob, EntityUid item)
    {
        if (_inventory.TryGetSlotEntity(mob, "back", out var back) && _storage.Insert(back.Value, item, out _, playSound: false))
            return;
        _hands.TryPickupAnyHand(mob, item, checkActionBlocker: false);
    }

    private void Give(EntityUid mob, EntProtoId proto)
    {
        Give(mob, Spawn(proto, Transform(mob).Coordinates));
    }

    private void Give(EntityUid mob, EntityUid item)
    {
        Stash(mob, item);
    }
}
