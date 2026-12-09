using System.Linq;
using Content.Server.Construction.Components;
using Content.Server.Imperial.StationTraits;
using Content.Server.Imperial.Uplink.Conditions;
using Content.Server.Imperial.Vending;
using Content.Server.Mind;
using Content.Server.Objectives.Components;
using Content.Server.Popups;
using Content.Shared.Access.Components;
using Content.Shared.Body;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Imperial.ICCVar;
using Content.Shared.Imperial.Mood;
using Content.Shared.Imperial.Spy;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Objectives.Components;
using Content.Shared.PDA;
using Content.Shared.Popups;
using Content.Shared.Roles.Jobs;
using Content.Shared.Store;
using Content.Shared.Stunnable;
using Content.Shared.Bed.Sleep;
using Content.Shared.Verbs;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.Audio;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server.Imperial.Spy;

/// <summary>
/// /datum/spy_bounty_handler и /datum/component/spy_uplink TG (code/modules/antagonists/spy/*):
/// общий на всех шпионов список заказов, обновление по таймеру, кража сканированием аплинка и награды из аплинка.
/// </summary>
public sealed partial class ImperialSpyBountySystem : EntitySystem
{
    [Dependency] private readonly Content.Server.Imperial.Helpers.Schedule.ImperialScheduleSystem _schedule = default!;
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly IPlayerManager _players = default!;
    [Dependency] private readonly IComponentFactory _factory = default!;
    [Dependency] private readonly AudioSystem _audio = default!;
    [Dependency] private readonly MindSystem _mind = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly PopupSystem _popup = default!;
    [Dependency] private readonly SharedDoAfterSystem _doAfter = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedContainerSystem _container = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly SharedStunSystem _stun = default!;
    [Dependency] private readonly SharedJobSystem _job = default!;
    [Dependency] private readonly UserInterfaceSystem _ui = default!;
    [Dependency] private readonly ImperialStationPlacesSystem _places = default!;
    [Dependency] private readonly ImperialBlackMarketSystem _blackMarket = default!;

    private static readonly SoundSpecifier ScanSound = new SoundPathSpecifier("/Audio/Imperial/Spy/pshoom.ogg",
        AudioParams.Default.WithVolume(-5f).WithPitchScale(0.33f).WithMaxDistance(4f));
    private static readonly SoundSpecifier ClaimSound = new SoundPathSpecifier("/Audio/Imperial/Spy/wewewew.ogg",
        AudioParams.Default.WithMaxDistance(4f));

    /// <summary>PAYCHECK_COMMAND: цены краденого на чёрном рынке.</summary>
    private const int PaycheckCommand = 100;

    private const string TelecrystalCurrency = "Telecrystal";

    /// <summary>Категории аплинка, из которых шпионам нельзя получить награду (UPLINK_SPY снят у командных и особых позиций).</summary>
    private static readonly HashSet<string> ExcludedCategories = new()
    {
        "ImperialUplinkNukeAmmo", "ImperialUplinkWeaponKits", "ImperialUplinkReinforcements", "ImperialUplinkMech",
        "ImperialUplinkBundles", "ImperialUplinkContractor", "ImperialUplinkRoleRestricted", "ImperialUplinkSpeciesRestricted",
        "ImperialUplinkAmmo",
    };

    private readonly List<ImperialSpyBounty> _bounties = new();
    private readonly List<(ImperialSpyDifficulty Difficulty, float Weight, Func<ImperialSpyBounty> Make)> _types = new();

    /// <summary>all_claimed_bounty_types: сколько раз что крали.</summary>
    private readonly Dictionary<string, int> _allClaimed = new();

    /// <summary>claimed_bounties_from_last_pool.</summary>
    private readonly HashSet<string> _claimedLastPool = new();

    /// <summary>possible_uplink_items по сложностям.</summary>
    private readonly Dictionary<ImperialSpyDifficulty, List<ImperialSpyReward>> _rewards = new();

    private readonly HashSet<EntityUid> _scanning = new();

    private bool _initialized;
    private int _refreshes;
    private int _nextId;
    private TimeSpan _refreshAt;

    private static readonly EntProtoId Telecrystal1 = "Telecrystal1";
    private static readonly EntProtoId EffectSparks = "EffectSparks";

    private static readonly TimeSpan DefaultCleanUpDelay = TimeSpan.FromSeconds(0.5);
    private static readonly TimeSpan MachineCleanUpDelay = TimeSpan.FromSeconds(0.5);
    private static readonly TimeSpan PersonCleanUpDuration = TimeSpan.FromSeconds(10);

    private const float RefreshBountyListChance = 0.4f;
    private const float SelectRewardChance = 0.8f;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => Reset());
        SubscribeLocalEvent<ImperialSpyUplinkComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<ImperialSpyUplinkComponent, GetVerbsEvent<Verb>>(OnVerbs);
        SubscribeLocalEvent<ImperialSpyUplinkComponent, GetVerbsEvent<UtilityVerb>>(OnUtilityVerbs);
        SubscribeLocalEvent<ImperialSpyUplinkComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<ImperialSpyUplinkComponent, ImperialSpyStealDoAfterEvent>(OnStealDoAfter);
        SubscribeLocalEvent<ImperialSpyUplinkComponent, BoundUIOpenedEvent>(OnUiOpened);

        RegisterBountyTypes();
    }

    private void Reset()
    {
        _bounties.Clear();
        _allClaimed.Clear();
        _claimedLastPool.Clear();
        _rewards.Clear();
        _scanning.Clear();
        _initialized = false;
        _refreshes = 0;
        _nextId = 0;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_initialized && _timing.CurTime >= _refreshAt)
            RefreshBountyList();
    }

    #region Обработчик

    /// <summary>spy_bounty_handler/New(): пулы наград и первые заказы. Вызывается с появлением первого шпиона.</summary>
    public void EnsureHandler()
    {
        if (_initialized)
            return;

        _initialized = true;
        BuildRewardPools();
        RefreshBountyList();
    }

    private void BuildRewardPools()
    {
        foreach (var difficulty in Enum.GetValues<ImperialSpyDifficulty>())
            _rewards[difficulty] = new List<ImperialSpyReward>();

        foreach (var listing in _proto.EnumeratePrototypes<ListingPrototype>())
        {
            if (listing.ProductEntity is not { } product || listing.Categories.Count == 0
                || !listing.Categories.All(c => c.Id.StartsWith("ImperialUplink")) || listing.Categories.Any(c => ExcludedCategories.Contains(c.Id))
                || listing.Conditions?.OfType<ImperialUplinkPurchasableCondition>().FirstOrDefault() is not { Traitor: true }
                || !listing.Cost.TryGetValue(TelecrystalCurrency, out var cost) || cost <= FixedPoint2.Zero)
                continue;

            var name = ListingLocalisationHelpers.GetLocalisedNameOrEntityName(listing, _proto);
            TryAddToLootPool(new ImperialSpyReward(product, name, cost.Int()));
        }

        foreach (var reward in _proto.EnumeratePrototypes<ImperialSpyRewardPrototype>())
        {
            if (_proto.TryIndex(reward.Item, out var item))
                TryAddToLootPool(new ImperialSpyReward(reward.Item, item.Name, reward.Cost));
        }
    }

    /// <summary>try_add_to_loot_pool(): пулы сложностей частично пересекаются — это задумано.</summary>
    private void TryAddToLootPool(ImperialSpyReward reward)
    {
        var easy = _cfg.GetCVar(ICCVars.SpyEasyRewardThreshold);
        var hard = _cfg.GetCVar(ICCVars.SpyHardRewardThreshold);

        if (reward.Cost <= easy)
            AddUnique(ImperialSpyDifficulty.Easy, reward);
        if (reward.Cost >= easy && reward.Cost <= hard)
            AddUnique(ImperialSpyDifficulty.Medium, reward);
        if (reward.Cost >= hard)
            AddUnique(ImperialSpyDifficulty.Hard, reward);
    }

    private void AddUnique(ImperialSpyDifficulty difficulty, ImperialSpyReward reward)
    {
        var pool = _rewards[difficulty];
        if (!pool.Any(r => r.Item == reward.Item))
            pool.Add(reward);
    }

    /// <summary>refresh_bounty_list(): все заказы заменяются новыми, трудные открываются с обновлениями.</summary>
    private void RefreshBountyList()
    {
        var give = new Dictionary<ImperialSpyDifficulty, int>
        {
            [ImperialSpyDifficulty.Easy] = _cfg.GetCVar(ICCVars.SpyBountyMaxEasy),
            [ImperialSpyDifficulty.Medium] = _cfg.GetCVar(ICCVars.SpyBountyMaxMedium),
            [ImperialSpyDifficulty.Hard] = _cfg.GetCVar(ICCVars.SpyBountyMaxHard),
        };

        // Трудные заказы появляются не сразу; недостающие выдаются средними.
        var maxHard = give[ImperialSpyDifficulty.Hard];
        var hard = Math.Min((int) MathF.Floor(_refreshes * _cfg.GetCVar(ICCVars.SpyBountyHardPerRefresh)), maxHard);
        give[ImperialSpyDifficulty.Hard] = hard;
        give[ImperialSpyDifficulty.Medium] += Math.Max(0, maxHard - hard);

        foreach (var bounty in _bounties)
        {
            // clear_bounty(): невостребованная награда с шансом возвращается в пул.
            if (!bounty.Claimed && bounty.Reward != null && _random.Prob(RefreshBountyListChance))
                AddUnique(bounty.LootDifficulty, bounty.Reward);
        }
        _bounties.Clear();

        foreach (var difficulty in Enum.GetValues<ImperialSpyDifficulty>())
        {
            var pool = _types.Where(t => t.Difficulty == difficulty).ToList();
            var amount = give[difficulty];
            var attempts = Math.Clamp(amount * 4, 10, 25);
            while (amount > 0 && attempts > 0 && pool.Count > 0)
            {
                var bounty = PickWeighted(pool).Make();
                bounty.Difficulty = difficulty;
                if (bounty.Init(this))
                {
                    bounty.Id = ++_nextId;
                    SelectReward(bounty);
                    _bounties.Add(bounty);
                    amount--;
                }
                else
                {
                    attempts--;
                }
            }
        }

        _claimedLastPool.Clear();
        _refreshes++;
        _refreshAt = _timing.CurTime + TimeSpan.FromMinutes(_cfg.GetCVar(ICCVars.SpyBountyRefreshMinutes));
        UpdateAllUis();
    }

    /// <summary>force_refresh() для админов.</summary>
    public void ForceRefresh()
    {
        EnsureHandler();
        RefreshBountyList();
    }

    private (ImperialSpyDifficulty Difficulty, float Weight, Func<ImperialSpyBounty> Make) PickWeighted(
        List<(ImperialSpyDifficulty Difficulty, float Weight, Func<ImperialSpyBounty> Make)> pool)
    {
        var total = pool.Sum(p => p.Weight);
        var roll = _random.NextFloat() * total;
        foreach (var entry in pool)
        {
            roll -= entry.Weight;
            if (roll <= 0)
                return entry;
        }
        return pool[^1];
    }

    /// <summary>select_reward(): пул своей сложности, а если он пуст — ступенью ниже; иначе телекристалл.</summary>
    private void SelectReward(ImperialSpyBounty bounty)
    {
        var difficulty = bounty.Difficulty;
        while (true)
        {
            if (_rewards.TryGetValue(difficulty, out var pool) && pool.Count > 0 || difficulty == ImperialSpyDifficulty.Easy)
                break;
            difficulty--;
        }

        bounty.LootDifficulty = difficulty;
        if (!_rewards.TryGetValue(difficulty, out var loot) || loot.Count == 0)
        {
            bounty.Reward = new ImperialSpyReward(Telecrystal1, Loc.GetString("imperial-spy-reward-telecrystal"), 1);
            return;
        }

        bounty.Reward = _random.Pick(loot);
        // Удаляем сразу, чтобы в одной пачке редко попадались одинаковые награды.
        if (_random.Prob(SelectRewardChance))
            loot.Remove(bounty.Reward);
    }

    public IReadOnlyList<ImperialSpyBounty> Bounties => _bounties;

    /// <summary>check_dupe(): уже крали в прошлой пачке, или с шансом за каждую прошлую кражу.</summary>
    public bool CheckDupe(string key, float dupeProb = 0f)
    {
        if (_claimedLastPool.Contains(key))
            return true;
        return _random.Prob(Math.Clamp(dupeProb / 100f * _allClaimed.GetValueOrDefault(key), 0f, 1f));
    }

    #endregion

    #region Аплинк

    /// <summary>create_spy_uplink(): повесить аплинк шпиона на предмет.</summary>
    public void CreateUplink(EntityUid item, EntityUid spyMind)
    {
        EnsureHandler();
        EnsureComp<ImperialSpyUplinkComponent>(item).SpyMind = spyMind;
        _ui.SetUi(item, ImperialSpyUiKey.Key, new InterfaceData("ImperialSpyUplinkBoundUserInterface"));
    }

    private bool IsSpy(EntityUid user)
    {
        return _mind.TryGetMind(user, out var mindId, out _) && HasComp<ImperialSpyComponent>(mindId);
    }

    private bool IsOurSpy(Entity<ImperialSpyUplinkComponent> ent, EntityUid user)
    {
        return _mind.TryGetMind(user, out var mindId, out _) && mindId == ent.Comp.SpyMind;
    }

    private void OnExamined(Entity<ImperialSpyUplinkComponent> ent, ref ExaminedEvent args)
    {
        if (!IsOurSpy(ent, args.Examiner))
            return;

        args.PushMarkup(Loc.GetString("imperial-spy-uplink-examine"));
    }

    /// <summary>on_attack_self(): окно заказов. В SS14 — отдельным действием, чтобы КПК открывался как обычно.</summary>
    private void OnVerbs(Entity<ImperialSpyUplinkComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !IsSpy(args.User))
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("imperial-spy-uplink-verb"),
            Icon = new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/examine.svg.192dpi.png")),
            Act = () => _ui.TryOpenUi(ent.Owner, ImperialSpyUiKey.Key, user),
            Priority = 5,
        });
    }

    /// <summary>on_item_atom_interaction(): ПКМ по цели заказа — то же действие через меню.</summary>
    private void OnUtilityVerbs(Entity<ImperialSpyUplinkComponent> ent, ref GetVerbsEvent<UtilityVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Using != ent.Owner || !IsSpy(args.User))
            return;

        var target = args.Target;
        var user = args.User;
        if (FindBounty(user, target) == null)
            return;

        args.Verbs.Add(new UtilityVerb
        {
            Text = Loc.GetString("imperial-spy-steal-verb"),
            Act = () => TrySteal(ent, target, user),
        });
    }

    private void OnAfterInteract(Entity<ImperialSpyUplinkComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target || target == args.User || !IsSpy(args.User))
            return;

        if (TrySteal(ent, target, args.User))
            args.Handled = true;
    }

    private ImperialSpyBounty? FindBounty(EntityUid user, EntityUid stealing)
    {
        if (!_mind.TryGetMind(user, out var mindId, out _))
            return null;

        foreach (var bounty in _bounties)
        {
            if (bounty.CanClaim(this, mindId) && bounty.IsStealable(this, stealing))
                return bounty;
        }
        return null;
    }

    /// <summary>try_steal() + start_stealing(): цель на полу или в руках шпиона, сканирование do_after.</summary>
    private bool TrySteal(Entity<ImperialSpyUplinkComponent> ent, EntityUid stealing, EntityUid spy)
    {
        if (FindBounty(spy, stealing) is not { } bounty)
            return false;

        if (bounty.Claimed)
        {
            _popup.PopupEntity(Loc.GetString("imperial-spy-already-claimed"), stealing, spy);
            return true;
        }

        if (_scanning.Contains(spy))
        {
            _popup.PopupEntity(Loc.GetString("imperial-spy-already-scanning"), spy, spy);
            return true;
        }

        var parent = Transform(stealing).ParentUid;
        if (_container.IsEntityInContainer(stealing) && parent != spy)
        {
            _popup.PopupEntity(Loc.GetString("imperial-spy-cant-steal-here", ("item", stealing)), spy, spy);
            return true;
        }

        _audio.PlayPvs(ScanSound, stealing);
        _popup.PopupEntity(Loc.GetString("imperial-spy-scan-others", ("spy", Identity.Entity(spy, EntityManager)), ("item", stealing)),
            spy, Robust.Shared.Player.Filter.PvsExcept(spy), true, PopupType.SmallCaution);
        _popup.PopupEntity(Loc.GetString("imperial-spy-scan-self", ("item", stealing)), spy, spy);

        var args = new DoAfterArgs(EntityManager, spy, bounty.TheftTime, new ImperialSpyStealDoAfterEvent(bounty.Id), ent, stealing, ent)
        {
            Hidden = true,
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            DistanceThreshold = 2f,
        };

        if (_doAfter.TryStartDoAfter(args))
            _scanning.Add(spy);
        return true;
    }

    /// <summary>steal_process(): после сканирования — уборка краденого, отметка заказа и награда.</summary>
    private void OnStealDoAfter(Entity<ImperialSpyUplinkComponent> ent, ref ImperialSpyStealDoAfterEvent args)
    {
        _scanning.Remove(args.User);
        if (args.Cancelled || args.Handled || args.Target is not { } stealing)
            return;
        args.Handled = true;

        var spy = args.User;
        var bountyId = args.Bounty;
        var bounty = _bounties.FirstOrDefault(b => b.Id == bountyId);
        if (bounty == null)
            return;

        if (bounty.Claimed)
        {
            _popup.PopupEntity(Loc.GetString("imperial-spy-claimed-by-other", ("item", stealing)), spy, spy, PopupType.MediumCaution);
            return;
        }

        if (_hands.IsHolding(spy, stealing) && !_hands.TryDrop(spy, stealing))
        {
            _popup.PopupEntity(Loc.GetString("imperial-spy-stuck", ("item", stealing)), spy, spy, PopupType.MediumCaution);
            return;
        }

        var key = bounty.DupeKey(this, stealing);
        _allClaimed[key] = _allClaimed.GetValueOrDefault(key) + 1;
        _claimedLastPool.Add(key);
        bounty.CleanUp(this, stealing, spy);
        bounty.Claimed = true;

        var reward = bounty.Reward ?? new ImperialSpyReward(Telecrystal1, Loc.GetString("imperial-spy-reward-telecrystal"), 1);
        var item = Spawn(reward.Item, Transform(spy).Coordinates);
        var inHand = _hands.TryPickupAnyHand(spy, item);
        _popup.PopupEntity(Loc.GetString(inHand ? "imperial-spy-reward" : "imperial-spy-reward-floor", ("reward", item)),
            spy, spy, PopupType.Medium);
        _audio.PlayPvs(ClaimSound, ent);

        Log.Info($"{ToPrettyString(spy)} completed the spy bounty {bounty.Name} of difficulty {bounty.Difficulty} by stealing {ToPrettyString(stealing)} for {reward.Item}.");

        if (_mind.TryGetMind(spy, out var mindId, out _) && TryComp<ImperialSpyComponent>(mindId, out var spyComp))
        {
            spyComp.BountiesClaimed++;
            spyComp.Loot.Add(reward.Name);
        }

        UpdateAllUis();
    }

    private void OnUiOpened(Entity<ImperialSpyUplinkComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (args.UiKey is ImperialSpyUiKey)
            UpdateUi(ent, args.Actor);
    }

    private void UpdateUi(EntityUid uplink, EntityUid user)
    {
        _mind.TryGetMind(user, out var mindId, out _);
        var data = _bounties.Select(b => new ImperialSpyBountyData
        {
            Name = b.Name,
            Help = b.Help,
            Difficulty = b.Difficulty,
            Reward = b.Reward?.Name ?? string.Empty,
            Claimed = b.Claimed,
            CanClaim = b.CanClaim(this, mindId),
        }).ToList();

        _ui.SetUiState(uplink, ImperialSpyUiKey.Key, new ImperialSpyUplinkState(data, _refreshAt));
    }

    private void UpdateAllUis()
    {
        var query = EntityQueryEnumerator<ImperialSpyUplinkComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            foreach (var actor in _ui.GetActors(uid, ImperialSpyUiKey.Key))
            {
                UpdateUi(uid, actor);
            }
        }
    }

    #endregion

    #region Уборка краденого

    /// <summary>clean_up_stolen_item(): искры, затем чёрный рынок или удаление через полсекунды.</summary>
    public void DefaultCleanUp(ImperialSpyBounty bounty, EntityUid stealing)
    {
        Spawn(EffectSparks, Transform(stealing).Coordinates);
        if (_container.TryGetContainingContainer((stealing, null, null), out var container))
            _container.Remove(stealing, container, force: true);

        var sell = HasComp<ItemComponent>(stealing) && _random.Prob(bounty.BlackMarketProb);
        _schedule.Schedule(DefaultCleanUpDelay, () =>
        {
            if (Deleted(stealing))
                return;
            if (sell)
                SendToBlackMarket(bounty, stealing);
            else
                QueueDel(stealing);
        });
    }

    /// <summary>send_to_black_market(): цена по сложности плюс случайная надбавка.</summary>
    public void SendToBlackMarket(ImperialSpyBounty bounty, EntityUid thing)
    {
        var price = bounty.Difficulty switch
        {
            ImperialSpyDifficulty.Easy => PaycheckCommand * 5 / 2,
            ImperialSpyDifficulty.Medium => PaycheckCommand * 5,
            _ => PaycheckCommand * 10,
        };
        price += _random.Next(0, PaycheckCommand * 5 + 1);
        _blackMarket.AddStolenGood(thing, price);
    }

    /// <summary>machine/send_to_black_market() и finish_cleanup(): продаётся плата, содержимое высыпается, машина исчезает.</summary>
    public void MachineCleanUp(ImperialSpyBounty bounty, EntityUid machine)
    {
        Spawn(EffectSparks, Transform(machine).Coordinates);
        var sell = _random.Prob(bounty.BlackMarketProb);
        _schedule.Schedule(MachineCleanUpDelay, () =>
        {
            if (Deleted(machine))
                return;

            EntityUid? board = null;
            if (sell && TryComp<MachineComponent>(machine, out var machineComp) && machineComp.BoardContainer.ContainedEntities.Count > 0)
            {
                board = machineComp.BoardContainer.ContainedEntities[0];
                _container.Remove(board.Value, machineComp.BoardContainer, force: true);
            }
            else if (sell && TryComp<ComputerComponent>(machine, out var computer) && computer.BoardPrototype != null)
            {
                board = Spawn(computer.BoardPrototype, Transform(machine).Coordinates);
            }

            if (TryComp<ContainerManagerComponent>(machine, out var manager))
            {
                foreach (var container in manager.Containers.Values.ToList())
                {
                    if (container.ID is "machine_board" or "machine_parts" or "board")
                        continue;
                    _container.EmptyContainer(container, force: true);
                }
            }

            if (board != null)
                SendToBlackMarket(bounty, board.Value);
            QueueDel(machine);
        });
    }

    /// <summary>some_item/clean_up_stolen_item() по человеку: вещь вынимается, жертва теряет сознание.</summary>
    public void PersonCleanUp(ImperialSpyBounty bounty, EntityUid victim, EntityUid item)
    {
        Spawn(EffectSparks, Transform(victim).Coordinates);
        _stun.TryUpdateParalyzeDuration(victim, PersonCleanUpDuration);
        _popup.PopupEntity(Loc.GetString("imperial-spy-victim-missing", ("item", item)), victim, victim, PopupType.LargeCaution);
        DefaultCleanUp(bounty, item);
    }

    #endregion

    #region Помощники для заказов

    public string? PrototypeId(EntityUid uid) => MetaData(uid).EntityPrototype?.ID;

    /// <summary>istype(): прототип совпадает или наследуется от одного из списка.</summary>
    public bool IsType(EntityUid uid, ICollection<string> types)
    {
        if (PrototypeId(uid) is not { } id)
            return false;
        if (types.Contains(id))
            return true;
        foreach (var parent in _proto.EnumerateParents<EntityPrototype>(id))
        {
            if (types.Contains(parent.ID))
                return true;
        }
        return false;
    }

    /// <summary>Отдел должности разума (departments_bitflags).</summary>
    public bool InDepartment(EntityUid? mindId, string department)
    {
        if (!_job.MindTryGetJobId(mindId, out var job) || job == null)
            return false;
        _job.TryGetAllDepartments(job.Value, out var departments);
        return departments.Any(d => d.ID == department);
    }

    /// <summary>get_all_gear() / get_all_contents(): содержимое контейнеров рекурсивно.</summary>
    public IEnumerable<EntityUid> AllContents(EntityUid uid)
    {
        if (!TryComp<ContainerManagerComponent>(uid, out var manager))
            yield break;

        foreach (var container in manager.Containers.Values)
        {
            if (container.ID == BodyComponent.ContainerID)
                continue;
            foreach (var child in container.ContainedEntities)
            {
                yield return child;
                foreach (var nested in AllContents(child))
                    yield return nested;
            }
        }
    }

    /// <summary>INCAPACITATED_IGNORING(target, INCAPABLE_RESTRAINTS|INCAPABLE_STASIS).</summary>
    public bool Incapacitated(EntityUid uid)
    {
        return !_mobState.IsAlive(uid) || HasComp<StunnedComponent>(uid) || HasComp<KnockedDownComponent>(uid)
            || HasComp<SleepingComponent>(uid);
    }

    #endregion
}

/// <summary>/datum/uplink_item, выданная наградой.</summary>
public sealed record ImperialSpyReward(EntProtoId Item, string Name, int Cost);
