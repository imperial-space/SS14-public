using System.Linq;
using Content.Server.Imperial.StationTraits;
using Content.Server.Objectives.Components;
using Content.Shared.Access.Components;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Imperial.Mood;
using Content.Shared.Imperial.Spy;
using Content.Shared.Mind;
using Content.Shared.Objectives;
using Content.Shared.Objectives.Components;
using Content.Shared.PDA;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using SharedLoc = Robust.Shared.Localization.Loc;

namespace Content.Server.Imperial.Spy;

public sealed partial class ImperialSpyBountySystem
{
    /// <summary>machine/random/easy: random_options TG, переведённые на машины SS14.</summary>
    private static readonly string[][] EasyMachines =
    {
        new[] { "ImperialComputerOperating" },
        new[] { "ComputerSalvageJobBoard" },
        new[] { "ComputerMedicalRecords" },
        new[] { "CryoPod" },
        new[] { "FaxMachineBase" },
        new[] { "hydroponicsTray" },
        new[] { "KitchenMicrowave" },
        new[] { "ImperialOven" },
        new[] { "BorgCharger" },
        new[] { "VendingMachineBooze" },
        new[] { "VendingMachineMedical" },
        new[]
        {
            "VendingMachineAtmosDrobe", "VendingMachineCargoDrobe", "VendingMachineChefDrobe", "VendingMachineChemDrobe",
            "VendingMachineCuraDrobe", "VendingMachineDetDrobe", "VendingMachineEngiDrobe", "VendingMachineGeneDrobe",
            "VendingMachineJaniDrobe", "VendingMachineLawDrobe", "VendingMachineMediDrobe", "VendingMachineRoboDrobe",
            "VendingMachineSciDrobe", "VendingMachineSecDrobe", "VendingMachineViroDrobe",
        },
    };

    /// <summary>machine/random/medium.</summary>
    private static readonly string[][] MediumMachines =
    {
        new[] { "ChemDispenser" },
        new[] { "ComputerCargoOrders" },
        new[] { "ComputerCrewMonitoring" },
        new[] { "ComputerStationRecords" },
        new[] { "ComputerResearchAndDevelopment" },
        new[] { "ComputerCriminalRecords" },
        new[] { "ImperialDnaConsole" },
        new[] { "ComputerSurveillanceCameraMonitor" },
        new[] { "ImperialDnaScanner" },
        new[] { "ExosuitFabricator" },
    };

    /// <summary>machine/random/hard: с доступом командования их было бы слишком просто украсть.</summary>
    private static readonly string[][] HardMachines =
    {
        new[] { "ComputerFundingAllocation" },
        new[] { "ComputerComms" },
        new[] { "ComputerRoboticsControl" },
        new[] { "ComputerId" },
    };

    /// <summary>targets_person/some_item/limb_or_organ: категории органов SS14.</summary>
    private static readonly string[] OrganCategories =
    {
        "ArmLeft", "ArmRight", "LegLeft", "LegRight", "Stomach", "Appendix", "Liver", "Eyes",
    };

    private static readonly ProtoId<StealTargetGroupPrototype> NukeDiskStealTargetGroup = "NukeDisk";

    private void RegisterBountyTypes()
    {
        // objective_item/random_easy, random_medium, random_hard
        _types.Add((ImperialSpyDifficulty.Easy, 4, () => new ObjectiveItemBounty()));
        _types.Add((ImperialSpyDifficulty.Medium, 2, () => new ObjectiveItemBounty()));
        _types.Add((ImperialSpyDifficulty.Hard, 1, () => new ObjectiveItemBounty()));

        // machine/random/easy, medium, hard и engineering_emitter
        _types.Add((ImperialSpyDifficulty.Easy, 4, () => new MachineBounty(EasyMachines, null)));
        _types.Add((ImperialSpyDifficulty.Medium, 4, () => new MachineBounty(MediumMachines, null)));
        _types.Add((ImperialSpyDifficulty.Medium, 1, () => new MachineBounty(new[] { new[] { "Emitter" } }, "Engineering")));
        _types.Add((ImperialSpyDifficulty.Hard, 1, () => new MachineBounty(HardMachines, "Command")));

        // targets_person/some_item: id, pda, heirloom, limb_or_organ
        _types.Add((ImperialSpyDifficulty.Hard, 1, () => new PersonItemBounty(PersonItemKind.Id)));
        _types.Add((ImperialSpyDifficulty.Hard, 1, () => new PersonItemBounty(PersonItemKind.Pda)));
        _types.Add((ImperialSpyDifficulty.Hard, 1, () => new PersonItemBounty(PersonItemKind.Heirloom)));
        _types.Add((ImperialSpyDifficulty.Hard, 4, () => new PersonItemBounty(PersonItemKind.Organ)));

        // some_bot: Бипски, Офитсер, Армски, Пингски и Скрабс → боты SS14
        _types.Add((ImperialSpyDifficulty.Easy, 1, () => new BotBounty("MobCleanBot", "imperial-spy-bot-cleanbot", null)));
        _types.Add((ImperialSpyDifficulty.Easy, 1, () => new BotBounty("MobMedibot", "imperial-spy-bot-medibot", "Medical")));
        _types.Add((ImperialSpyDifficulty.Medium, 1, () => new BotBounty("MobHonkBot", "imperial-spy-bot-honkbot", null)));
        _types.Add((ImperialSpyDifficulty.Medium, 1, () => new BotBounty("MobSupplyBot", "imperial-spy-bot-supplybot", "Cargo")));
        _types.Add((ImperialSpyDifficulty.Hard, 1, () => new BotBounty("MobMimeBot", "imperial-spy-bot-mimebot", null)));
    }

    /// <summary>/datum/spy_bounty: один заказ; при обновлении все заказы пересоздаются.</summary>
    public abstract class ImperialSpyBounty
    {
        public int Id;
        public string Name = string.Empty;
        public string Help = string.Empty;
        public ImperialSpyDifficulty Difficulty;
        public TimeSpan TheftTime = TimeSpan.FromSeconds(2);
        public float BlackMarketProb = 0.5f;
        public bool Claimed;
        public ImperialSpyDifficulty LootDifficulty;
        public ImperialSpyReward? Reward;

        public virtual bool CanClaim(ImperialSpyBountySystem sys, EntityUid? spyMind) => true;

        /// <summary>init_bounty(): false — заказ перебрасывается.</summary>
        public abstract bool Init(ImperialSpyBountySystem sys);

        public abstract bool IsStealable(ImperialSpyBountySystem sys, EntityUid stealing);

        public virtual string DupeKey(ImperialSpyBountySystem sys, EntityUid stealing) => sys.PrototypeId(stealing) ?? stealing.ToString();

        public virtual void CleanUp(ImperialSpyBountySystem sys, EntityUid stealing, EntityUid spy) => sys.DefaultCleanUp(this, stealing);
    }

    /// <summary>objective_item: любой предмет кражи из целей предателей и воров.</summary>
    private sealed class ObjectiveItemBounty : ImperialSpyBounty
    {
        private string _group = string.Empty;

        public override bool Init(ImperialSpyBountySystem sys)
        {
            var valid = new List<(string Group, string Name)>();
            foreach (var (group, difficulty) in sys.StealCandidates())
            {
                if (sys.CheckDupe(group, 33))
                    continue;

                // Пересечение сложностей допустимо, как в TG.
                var fits = Difficulty switch
                {
                    ImperialSpyDifficulty.Easy => difficulty < 1f,
                    ImperialSpyDifficulty.Medium => difficulty >= 1f && difficulty < 2.75f,
                    _ => difficulty >= 2.5f,
                };
                if (!fits || !sys.StealTargetExists(group))
                    continue;
                if (sys._bounties.OfType<ObjectiveItemBounty>().Any(b => b._group == group))
                    continue;
                if (!sys._proto.TryIndex<StealTargetGroupPrototype>(group, out var proto))
                    continue;

                valid.Add((group, SharedLoc.GetString(proto.Name)));
            }

            if (valid.Count == 0)
                return false;

            var (picked, name) = sys._random.Pick(valid);
            _group = picked;
            Name = SharedLoc.GetString(Difficulty == ImperialSpyDifficulty.Hard ? "imperial-spy-bounty-item-grand" : "imperial-spy-bounty-item", ("item", name));
            Help = SharedLoc.GetString("imperial-spy-bounty-item-help", ("item", name));
            return true;
        }

        public override bool IsStealable(ImperialSpyBountySystem sys, EntityUid stealing)
        {
            return sys.TryComp<StealTargetComponent>(stealing, out var target) && target.StealGroup == _group;
        }

        public override string DupeKey(ImperialSpyBountySystem sys, EntityUid stealing) => _group;
    }

    /// <summary>machine: машина в конкретном помещении; украсть можно её или любую такую же из того же помещения.</summary>
    private sealed class MachineBounty(string[][] options, string? forbiddenDepartment) : ImperialSpyBounty
    {
        private string[] _target = Array.Empty<string>();
        private readonly HashSet<EntityUid> _originals = new();
        private EntityUid _grid;
        private HashSet<Vector2i> _roomTiles = new();

        public override bool CanClaim(ImperialSpyBountySystem sys, EntityUid? spyMind)
        {
            return forbiddenDepartment == null || !sys.InDepartment(spyMind, forbiddenDepartment);
        }

        public override bool Init(ImperialSpyBountySystem sys)
        {
            TheftTime = TimeSpan.FromSeconds(10);

            var existing = sys._bounties.OfType<MachineBounty>().ToList();
            var choices = options.Where(o => existing.All(b => b._target != o) && !sys.CheckDupe(o[0], 33)).ToList();
            if (choices.Count == 0)
                return false;

            _target = sys._random.Pick(choices);
            var targets = _target.ToHashSet();

            // Техтоннели и помещения, где уже есть заказ, не подходят.
            var all = new List<(EntityUid Machine, ImperialStationRoom Room)>();
            var query = sys.EntityQueryEnumerator<MetaDataComponent, TransformComponent>();
            while (query.MoveNext(out var uid, out _, out var xform))
            {
                if (!xform.Anchored || !sys.IsType(uid, targets) || !sys._places.OnStation(uid))
                    continue;
                if (sys._places.RoomOf(uid) is not { Maintenance: false } room)
                    continue;
                if (existing.Any(b => b._grid == room.Grid && room.Tiles.Any(b._roomTiles.Contains)))
                    continue;
                all.Add((uid, room));
            }

            if (all.Count == 0)
                return false;

            var (machine, picked) = sys._random.Pick(all);
            _grid = picked.Grid;
            _roomTiles = picked.Tiles.ToHashSet();
            foreach (var (other, room) in all)
            {
                if (room.Grid == picked.Grid && room.Tiles.Count == picked.Tiles.Count && room.Tiles.Contains(picked.Tiles[0]))
                    _originals.Add(other);
            }

            var place = sys._places.NearestBeacon(machine) ?? SharedLoc.GetString("imperial-spy-unknown-place");
            Name = SharedLoc.GetString("imperial-spy-bounty-machine", ("machine", sys.Name(machine)));
            Help = SharedLoc.GetString("imperial-spy-bounty-machine-help", ("machine", sys.Name(machine)), ("place", place));
            return true;
        }

        public override bool IsStealable(ImperialSpyBountySystem sys, EntityUid stealing)
        {
            if (!sys.IsType(stealing, _target))
                return false;
            if (_originals.Contains(stealing))
                return true;

            var xform = sys.Transform(stealing);
            if (xform.GridUid != _grid || !sys.TryComp<MapGridComponent>(_grid, out var grid))
                return false;
            return _roomTiles.Contains(sys._map.TileIndicesFor(_grid, grid, xform.Coordinates));
        }

        public override string DupeKey(ImperialSpyBountySystem sys, EntityUid stealing) => _target[0];

        public override void CleanUp(ImperialSpyBountySystem sys, EntityUid stealing, EntityUid spy) => sys.MachineCleanUp(this, stealing);
    }

    private enum PersonItemKind : byte
    {
        Id,
        Pda,
        Heirloom,
        Organ,
    }

    /// <summary>targets_person/some_item: вещь конкретного члена экипажа — её саму или его, пока он без сознания.</summary>
    private sealed class PersonItemBounty(PersonItemKind kind) : ImperialSpyBounty
    {
        private EntityUid _target;
        private EntityUid _targetMind;
        private EntityUid _original;
        private string _organ = string.Empty;

        public override bool CanClaim(ImperialSpyBountySystem sys, EntityUid? spyMind) => spyMind != _targetMind;

        public override bool Init(ImperialSpyBountySystem sys)
        {
            TheftTime = TimeSpan.FromSeconds(12);
            if (kind == PersonItemKind.Heirloom)
                BlackMarketProb = 1f;
            if (kind == PersonItemKind.Organ)
                _organ = sys._random.Pick(OrganCategories);

            var possible = new List<(EntityUid Body, EntityUid Mind)>();
            var query = sys.EntityQueryEnumerator<MindComponent>();
            while (query.MoveNext(out var mindId, out var mind))
            {
                if (mind.OwnedEntity is not { } body || mind.UserId is not { } userId || !sys._players.TryGetSessionById(userId, out _)
                    || !sys.HasComp<HumanoidProfileComponent>(body) || !sys._job.MindTryGetJobId(mindId, out var job) || job == null)
                    continue;
                if (sys.CheckDupe(body.ToString(), 50) || Find(sys, body) == null)
                    continue;
                if (sys._bounties.OfType<PersonItemBounty>().Any(b => b._target == body))
                    continue;
                possible.Add((body, mindId));
            }

            if (possible.Count == 0)
                return false;

            (_target, _targetMind) = sys._random.Pick(possible);
            _original = Find(sys, _target)!.Value;

            var name = sys.Name(_target);
            Name = kind switch
            {
                PersonItemKind.Id => SharedLoc.GetString("imperial-spy-bounty-person-id", ("name", name)),
                PersonItemKind.Pda => SharedLoc.GetString("imperial-spy-bounty-person-pda", ("name", name)),
                PersonItemKind.Heirloom => SharedLoc.GetString("imperial-spy-bounty-person-heirloom", ("name", name)),
                _ => SharedLoc.GetString("imperial-spy-bounty-person-item", ("item", sys.Name(_original)), ("name", name)),
            };
            Help = SharedLoc.GetString("imperial-spy-bounty-person-help", ("item", sys.Name(_original)), ("name", name));
            return true;
        }

        /// <summary>find_desired_thing().</summary>
        private EntityUid? Find(ImperialSpyBountySystem sys, EntityUid body)
        {
            var name = sys.Name(body);
            switch (kind)
            {
                case PersonItemKind.Id:
                    // Своя карта: ID, записанная на имя владельца.
                    return sys.AllContents(body).FirstOrDefault(e => sys.TryComp<IdCardComponent>(e, out var id) && id.FullName == name) is { } card
                        && card.IsValid() ? card : null;
                case PersonItemKind.Pda:
                    return sys.AllContents(body).FirstOrDefault(e => sys.TryComp<PdaComponent>(e, out var pda) && pda.OwnerName == name) is { } pdaUid
                        && pdaUid.IsValid() ? pdaUid : null;
                case PersonItemKind.Heirloom:
                    return sys.TryComp<ImperialQuirkFamilyHeirloomComponent>(body, out var quirk) && quirk.Item is { } heirloom
                        && !sys.Deleted(heirloom) ? heirloom : null;
                default:
                    if (!sys.TryComp<ContainerManagerComponent>(body, out var manager)
                        || !manager.Containers.TryGetValue(BodyComponent.ContainerID, out var organs))
                        return null;
                    foreach (var organ in organs.ContainedEntities)
                    {
                        if (sys.TryComp<OrganComponent>(organ, out var comp) && comp.Category?.Id == _organ)
                            return organ;
                    }
                    return null;
            }
        }

        public override bool IsStealable(ImperialSpyBountySystem sys, EntityUid stealing)
        {
            if (stealing == _original)
                return true;
            return stealing == _target && sys.Incapacitated(_target) && Find(sys, _target) != null;
        }

        public override string DupeKey(ImperialSpyBountySystem sys, EntityUid stealing) => _target.ToString();

        public override void CleanUp(ImperialSpyBountySystem sys, EntityUid stealing, EntityUid spy)
        {
            if (stealing != _target)
            {
                sys.DefaultCleanUp(this, stealing);
                return;
            }

            if (Find(sys, _target) is { } item)
                sys.PersonCleanUp(this, _target, item);
        }
    }

    /// <summary>some_bot: конкретный бот станции; на чёрный рынок не идёт.</summary>
    private sealed class BotBounty(string botType, string help, string? forbiddenDepartment) : ImperialSpyBounty
    {
        private EntityUid _bot;

        public override bool CanClaim(ImperialSpyBountySystem sys, EntityUid? spyMind)
        {
            return forbiddenDepartment == null || !sys.InDepartment(spyMind, forbiddenDepartment);
        }

        public override bool Init(ImperialSpyBountySystem sys)
        {
            TheftTime = TimeSpan.FromSeconds(10);
            BlackMarketProb = 0f;

            if (sys._bounties.OfType<BotBounty>().Any(b => b.BotType == botType))
                return false;

            var types = new HashSet<string> { botType };
            var bots = new List<EntityUid>();
            var query = sys.EntityQueryEnumerator<Content.Shared.Mobs.Components.MobStateComponent>();
            while (query.MoveNext(out var uid, out _))
            {
                if (sys.IsType(uid, types) && sys._places.OnStation(uid) && !sys._mobState.IsDead(uid))
                    bots.Add(uid);
            }

            if (bots.Count == 0)
                return false;

            _bot = sys._random.Pick(bots);
            Name = SharedLoc.GetString("imperial-spy-bounty-bot", ("bot", sys.Name(_bot)));
            Help = SharedLoc.GetString(help, ("bot", sys.Name(_bot)));
            return true;
        }

        public string BotType => botType;

        public override bool IsStealable(ImperialSpyBountySystem sys, EntityUid stealing) => stealing == _bot;

        public override string DupeKey(ImperialSpyBountySystem sys, EntityUid stealing) => botType;

        public override void CleanUp(ImperialSpyBountySystem sys, EntityUid stealing, EntityUid spy)
        {
            if (sys._mind.TryGetMind(stealing, out _, out _))
                sys._popup.PopupEntity(SharedLoc.GetString("imperial-spy-bot-stolen"), stealing, stealing, Content.Shared.Popups.PopupType.LargeCaution);
            sys.DefaultCleanUp(this, stealing);
        }
    }

    private List<(string Group, float Difficulty)>? _stealCandidates;

    /// <summary>GLOB.possible_items: цели кражи по одному предмету (без коллекций, диска и ИИ).</summary>
    private List<(string Group, float Difficulty)> StealCandidates()
    {
        if (_stealCandidates != null)
            return _stealCandidates;

        var groups = new Dictionary<string, float>();
        foreach (var proto in _proto.EnumeratePrototypes<EntityPrototype>())
        {
            if (proto.Abstract || !proto.TryGetComponent<StealConditionComponent>(out var steal, _factory)
                || !proto.TryGetComponent<ObjectiveComponent>(out var objective, _factory))
                continue;
            if (steal.MaxCollectionSize > 1 || steal.MinCollectionSize > 1 || steal.StealGroup == NukeDiskStealTargetGroup)
                continue;

            var group = steal.StealGroup.Id;
            groups[group] = groups.TryGetValue(group, out var old) ? Math.Min(old, objective.Difficulty) : objective.Difficulty;
        }

        _stealCandidates = groups.Select(kv => (kv.Key, kv.Value)).ToList();
        return _stealCandidates;
    }

    /// <summary>exists_on_map: предмет есть на станции и его ещё не унесли.</summary>
    private bool StealTargetExists(string group)
    {
        var query = EntityQueryEnumerator<StealTargetComponent>();
        while (query.MoveNext(out var uid, out var target))
        {
            if (target.StealGroup == group && _places.OnStation(uid))
                return true;
        }
        return false;
    }
}
