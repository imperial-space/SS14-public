using System.Linq;
using System.Reflection;
using Content.Server.Antag.Components;
using Content.Server.Explosion.EntitySystems;
using Content.Server.GameTicking;
using Content.Server.Imperial.Languages;
using Content.Server.Shuttles.Components;
using Content.Server.Silicons.Laws;
using Content.Shared.Buckle.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.Imperial.Languages;
using Content.Shared.Imperial.StationTraits;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.PDA;
using Content.Shared.PDA.Ringer;
using Content.Shared.Damage.Systems;
using Content.Shared.Popups;
using Content.Shared.Silicons.Laws;
using Content.Shared.Silicons.Laws.Components;
using Content.Shared.Speech;
using Content.Shared.Tag;
using Content.Shared.Tools;
using Content.Shared.Tools.Systems;
using Content.Shared.VendingMachines;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.Imperial.StationTraits.Traits;

/// <summary>bot_languages / machine_languages: боты или машины станции заговорили на случайном языке.</summary>
[RegisterComponent]
public sealed partial class ImperialTraitLanguageGlitchComponent : Component
{
    /// <summary>true — боты, false — машины (всё, что говорит и не является существом).</summary>
    [DataField]
    public bool Bots = true;

    /// <summary>GLOB.uncommon_roundstart_languages.</summary>
    [DataField]
    public List<ProtoId<ImperialLanguagePrototype>> Languages = new();

    /// <summary>event_source TG: что сожгло языковую матрицу.</summary>
    [DataField]
    public List<LocId> Sources = new();

    [ViewVariables]
    public LocId? Source;
}

/// <summary>glitched_pdas: КПК звонят странно.</summary>
[RegisterComponent]
public sealed partial class ImperialTraitGlitchedPdasComponent : Component;

/// <summary>unique_ai: законы ИИ на эту смену отличаются от стандартных.</summary>
[RegisterComponent]
public sealed partial class ImperialTraitUniqueAiComponent : Component
{
    [DataField]
    public List<ProtoId<SiliconLawsetPrototype>> Lawsets = new();

    [ViewVariables]
    public ProtoId<SiliconLawsetPrototype>? Chosen;
}

/// <summary>background_checks: экипаж не становится врагом станции — остаются только пришлые антагонисты.</summary>
[RegisterComponent]
public sealed partial class ImperialTraitBackgroundChecksComponent : Component;

/// <summary>spiked_drinks: 65% напитков из автоматов с газировкой разбавлены алкоголем.</summary>
[RegisterComponent]
public sealed partial class ImperialTraitSpikedDrinksComponent : Component
{
    [DataField]
    public List<EntProtoId> Machines = new();

    [DataField]
    public Dictionary<ProtoId<ReagentPrototype>, float> Booze = new();

    [DataField]
    public float Chance = 0.65f;
}

/// <summary>structural_weakness: 4–8 трещин в полу станции, которые расходятся от взрывов.</summary>
[RegisterComponent]
public sealed partial class ImperialTraitWeakpointsComponent : Component
{
    [DataField]
    public EntProtoId Weakpoint = "ImperialWeakpoint";

    [DataField]
    public int Min = 4;

    [DataField]
    public int Max = 8;
}

/// <summary>/obj/effect/weakpoint.</summary>
[RegisterComponent]
public sealed partial class ImperialWeakpointComponent : Component
{
    /// <summary>required_strength: урон от взрыва, после которого трещина расходится.</summary>
    [DataField]
    public float RequiredDamage = 20f;

    /// <summary>CRACK_LENGTH_DEFAULT.</summary>
    [DataField]
    public int CrackLength = 8;

    [DataField]
    public int SplitCount = 2;

    [DataField]
    public int NewWeakpoints = 2;

    [DataField]
    public bool SpawnsChildren = true;

    [DataField]
    public SoundSpecifier Creak = new SoundCollectionSpecifier("ImperialHullCreak");

    [DataField]
    public ProtoId<ToolQualityPrototype> SealQuality = "Welding";

    [DataField]
    public TimeSpan SealTime = TimeSpan.FromSeconds(4f);

    [DataField]
    public float PropagateTotalIntensity = 4f;

    [DataField]
    public float PropagateSlope = 2f;

    [DataField]
    public float PropagateMaxTileIntensity = 2f;

    [DataField]
    public float PropagateChance = 0.33f;
}

/// <summary>cramped_escape_pods / luxury_escape_pods.</summary>
[RegisterComponent]
public sealed partial class ImperialTraitEscapePodsComponent : Component
{
    /// <summary>Сколько мест оставить: доля от имевшихся (тесные), 1 — без изменений.</summary>
    [DataField]
    public float SeatShare = 1f;

    /// <summary>Что добавить в каждую капсулу (роскошные).</summary>
    [DataField]
    public List<EntProtoId> Extras = new();
}

public sealed class ImperialStationMiscTraitsSystem : EntitySystem
{
    [Dependency] private readonly Content.Server.Imperial.Helpers.Schedule.ImperialScheduleSystem _schedule = default!;
    [Dependency] private readonly GameTicker _ticker = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly ImperialStationPlacesSystem _places = default!;
    [Dependency] private readonly ImperialLanguageSystem _languages = default!;
    [Dependency] private readonly SiliconLawSystem _laws = default!;
    [Dependency] private readonly SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private readonly TagSystem _tag = default!;
    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly ExplosionSystem _explosions = default!;
    [Dependency] private readonly AudioSystem _audio = default!;
    [Dependency] private readonly SharedToolSystem _tools = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedTransformSystem _xform = default!;

    private static readonly ProtoId<TagPrototype> BotTag = "Bot";
    private readonly List<(EntityUid Drink, ImperialTraitSpikedDrinksComponent Trait)> _pendingSpike = new();
    private static readonly FieldInfo RingtoneField = typeof(RingerComponent).GetField(nameof(RingerComponent.Ringtone))!;

    private const float CrackChainChance = 0.25f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ImperialTraitLanguageGlitchComponent, GameRuleStartedEvent>((u, c, a) => GlitchLanguages(c));
        SubscribeLocalEvent<ImperialTraitLanguageGlitchComponent, ImperialStationTraitReportEvent>(OnLanguageReport);
        SubscribeLocalEvent<ImperialTraitGlitchedPdasComponent, GameRuleStartedEvent>((u, c, a) => GlitchAllPdas());
        SubscribeLocalEvent<ImperialTraitUniqueAiComponent, GameRuleStartedEvent>((u, c, a) => UniqueAi(c));
        SubscribeLocalEvent<ImperialTraitBackgroundChecksComponent, GameRuleStartedEvent>((u, c, a) => EndCrewAntags());
        SubscribeLocalEvent<GameRuleAddedEvent>(OnRuleAdded);
        SubscribeLocalEvent<ImperialTraitWeakpointsComponent, GameRuleStartedEvent>((u, c, a) => PlaceWeakpoints(c));
        SubscribeLocalEvent<ImperialWeakpointComponent, DamageChangedEvent>(OnWeakpointDamaged);
        SubscribeLocalEvent<ImperialWeakpointComponent, InteractUsingEvent>(OnWeakpointInteract);
        SubscribeLocalEvent<ImperialWeakpointComponent, ImperialWeakpointSealDoAfterEvent>(OnWeakpointSealed);
        SubscribeLocalEvent<ImperialWeakpointComponent, ExaminedEvent>(OnWeakpointExamined);
        SubscribeLocalEvent<ImperialTraitEscapePodsComponent, GameRuleStartedEvent>((u, c, a) => Pods(c));
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawnComplete);
        EntityManager.EntityInitialized += OnEntityInitialized;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        EntityManager.EntityInitialized -= OnEntityInitialized;
    }

    private IEnumerable<T> Active<T>() where T : Component
    {
        return _ticker.GetActiveGameRules<T>().Select(r => r.Comp);
    }

    // ───────────── Языки ─────────────

    /// <summary>randomize_language_if_on_station: случайный необычный язык становится основным.</summary>
    private void GlitchLanguages(ImperialTraitLanguageGlitchComponent trait)
    {
        if (trait.Languages.Count == 0)
            return;
        var targets = new List<EntityUid>();
        var query = EntityQueryEnumerator<SpeechComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            var mob = HasComp<MobStateComponent>(uid);
            var isBot = mob && _tag.HasTag(uid, BotTag);
            if ((trait.Bots ? isBot : !mob) && _places.OnStation(uid))
                targets.Add(uid);
        }
        foreach (var uid in targets)
        {
            var language = _random.Pick(trait.Languages);
            _languages.GrantLanguage(uid, language);
            var speaker = Comp<ImperialLanguageSpeakerComponent>(uid);
            speaker.Current = language;
            Dirty(uid, speaker);
        }
    }

    private void OnLanguageReport(Entity<ImperialTraitLanguageGlitchComponent> ent, ref ImperialStationTraitReportEvent args)
    {
        if (ent.Comp.Sources.Count == 0)
            return;
        ent.Comp.Source ??= _random.Pick(ent.Comp.Sources);
        args.Message = Loc.GetString(ent.Comp.Bots ? "imperial-trait-bot-languages-report" : "imperial-trait-machine-languages-report",
            ("source", Loc.GetString(ent.Comp.Source.Value)));
    }

    // ───────────── КПК ─────────────

    private void GlitchAllPdas()
    {
        var query = EntityQueryEnumerator<RingerComponent>();
        while (query.MoveNext(out var uid, out var ringer))
            GlitchPda(uid, ringer);
    }

    /// <summary>Вместо мелодии — сбивчивые случайные ноты.</summary>
    private void GlitchPda(EntityUid uid, RingerComponent ringer)
    {
        var notes = Enum.GetValues<Note>();
        var tune = new Note[ringer.Ringtone.Length];
        for (var i = 0; i < tune.Length; i++)
            tune[i] = _random.Pick(notes);
        RingtoneField.SetValue(ringer, tune);
        Dirty(uid, ringer);
    }

    // ───────────── ИИ ─────────────

    private void UniqueAi(ImperialTraitUniqueAiComponent trait)
    {
        var query = EntityQueryEnumerator<SiliconLawProviderComponent>();
        while (query.MoveNext(out var uid, out var provider))
        {
            if (_places.OnStation(uid))
                ApplyUniqueLaws(uid, provider, trait);
        }
    }

    /// <summary>pick_weighted_lawset: любой набор, кроме того, что стоит по умолчанию.</summary>
    private void ApplyUniqueLaws(EntityUid uid, SiliconLawProviderComponent provider, ImperialTraitUniqueAiComponent trait)
    {
        if (trait.Chosen == null)
        {
            var options = trait.Lawsets.Where(l => l != provider.Laws).ToList();
            if (options.Count == 0)
                return;
            trait.Chosen = _random.Pick(options);
        }
        _laws.SetLaws(_laws.GetLawset(trait.Chosen.Value).Laws, uid);
    }

    // ───────────── Проверка биографий ─────────────

    /// <summary>Правила, превращающие во врага кого-то из экипажа: без точки появления у антагониста.</summary>
    private static bool IsCrewAntagRule(AntagSelectionComponent selection)
    {
        return selection.Definitions.Any(d => d.SpawnerPrototype == null);
    }

    private void EndCrewAntags()
    {
        foreach (var rule in _ticker.GetAddedGameRules<AntagSelectionComponent>().ToList())
        {
            if (IsCrewAntagRule(rule.Comp))
                _ticker.EndGameRule(rule);
        }
    }

    private void OnRuleAdded(ref GameRuleAddedEvent args)
    {
        if (!Active<ImperialTraitBackgroundChecksComponent>().Any() ||
            !TryComp<AntagSelectionComponent>(args.RuleEntity, out var selection) || !IsCrewAntagRule(selection))
            return;
        _ticker.EndGameRule(args.RuleEntity);
    }

    // ───────────── Газировка ─────────────

    private void OnEntityInitialized(Entity<MetaDataComponent> ent)
    {
        if (ent.Comp.EntityPrototype == null || _ticker.RunLevel != GameRunLevel.InRound)
            return;
        foreach (var trait in Active<ImperialTraitSpikedDrinksComponent>())
            TrySpike(ent, trait);
    }

    /// <summary>on_dispense: напиток только что выпал из автомата с газировкой рядом.</summary>
    private void TrySpike(EntityUid drink, ImperialTraitSpikedDrinksComponent trait)
    {
        if (trait.Booze.Count == 0)
            return;
        var pos = _xform.GetMapCoordinates(drink);
        var vended = false;
        var vendors = EntityQueryEnumerator<VendingMachineComponent, MetaDataComponent, TransformComponent>();
        while (vendors.MoveNext(out _, out var vendor, out var meta, out var xform))
        {
            // EjectItem спавнит напиток, пока NextItemToEject ещё указывает на него.
            if (vendor.NextItemToEject == MetaData(drink).EntityPrototype?.ID && meta.EntityPrototype is { } proto && trait.Machines.Contains(proto.ID) &&
                xform.MapID == pos.MapId && (_xform.GetWorldPosition(xform) - pos.Position).Length() < 1.6f)
            {
                vended = true;
                break;
            }
        }
        if (!vended || !_random.Prob(trait.Chance))
            return;
        // Растворы напитка появляются на MapInit — разбавляем на следующем тике.
        _pendingSpike.Add((drink, trait));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_pendingSpike.Count == 0)
            return;
        foreach (var (drink, trait) in _pendingSpike.ToList())
        {
            if (!TerminatingOrDeleted(drink))
                Spike(drink, trait);
        }
        _pendingSpike.Clear();
    }

    private void Spike(EntityUid drink, ImperialTraitSpikedDrinksComponent trait)
    {
        if (!_solutions.TryGetDrainableSolution(drink, out var soln, out var solution))
            return;
        // Алкоголь в алкоголь не добавляется.
        if (solution.Contents.Any(r => r.Reagent.Prototype.Contains("Beer") || trait.Booze.ContainsKey(r.Reagent.Prototype)))
            return;
        var max = solution.MaxVolume.Float() * 0.5f;
        if (max < 5)
            return;
        var removed = _solutions.SplitSolution(soln.Value, FixedPoint2.New(_random.NextFloat(5, max))).Volume;
        if (removed <= 0)
            return;
        var roll = _random.NextFloat(trait.Booze.Values.Sum());
        var booze = trait.Booze.Keys.Last();
        foreach (var (id, weight) in trait.Booze)
        {
            roll -= weight;
            if (roll > 0)
                continue;
            booze = id;
            break;
        }
        _solutions.TryAddReagent(soln.Value, new ReagentQuantity(booze, removed), out _);
    }

    // ───────────── Слабые места ─────────────

    /// <summary>place_weakpoints: на полу станции вне техтоннелей.</summary>
    private void PlaceWeakpoints(ImperialTraitWeakpointsComponent trait)
    {
        for (var i = _random.Next(trait.Min, trait.Max + 1); i > 0; i--)
        {
            if (_places.RandomFreeTile(r => !r.Maintenance) is { } coords)
                Spawn(trait.Weakpoint, coords);
        }
    }

    private void OnWeakpointDamaged(Entity<ImperialWeakpointComponent> ent, ref DamageChangedEvent args)
    {
        if (args.DamageDelta == null || !args.DamageIncreased)
            return;
        var damage = args.DamageDelta.GetTotal().Float();
        if (damage < ent.Comp.RequiredDamage)
        {
            // Слабый взрыв: зловещий скрип и только.
            _audio.PlayPvs(ent.Comp.Creak, ent, AudioParams.Default.WithVariation(0.2f));
            _popup.PopupEntity(Loc.GetString("imperial-weakpoint-crack"), ent, PopupType.SmallCaution);
            return;
        }
        Propagate(ent);
    }

    /// <summary>ex_act: трещина бежит по полу цепочкой маленьких взрывов и оставляет новые трещины.</summary>
    private void Propagate(Entity<ImperialWeakpointComponent> ent)
    {
        var xform = Transform(ent);
        if (xform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
        {
            QueueDel(ent);
            return;
        }
        var start = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
        var chain = CrackChain(start, ent.Comp.CrackLength, ent.Comp.SplitCount);
        var delay = 0;
        foreach (var tile in chain)
        {
            var coords = _xform.ToMapCoordinates(_map.GridTileToLocal(gridUid, grid, tile));
            var creak = ent.Comp.Creak;
            _schedule.Schedule(TimeSpan.FromSeconds(0.1 * delay), () =>
            {
                _explosions.QueueExplosion(coords, "Default", ent.Comp.PropagateTotalIntensity, ent.Comp.PropagateSlope, ent.Comp.PropagateMaxTileIntensity, null);
                _audio.PlayPvs(creak, new EntityCoordinates(gridUid, _map.TileCenterToVector((gridUid, grid), tile)), AudioParams.Default.WithVolume(-4));
            });
            if (_random.Prob(ent.Comp.PropagateChance))
                delay++;
        }

        if (ent.Comp.SpawnsChildren && MetaData(ent).EntityPrototype is { } proto)
        {
            var spots = chain.ToList();
            var made = 0;
            while (made < ent.Comp.NewWeakpoints && spots.Count > 0)
            {
                var spot = _random.PickAndTake(spots);
                _schedule.Schedule(TimeSpan.FromSeconds(0.1 * delay + 0.5), () =>
                {
                    if (Exists(gridUid))
                        Spawn(proto.ID, _map.GridTileToLocal(gridUid, grid, spot));
                });
                made++;
            }
        }
        QueueDel(ent);
    }

    /// <summary>get_crack_chain: извилистая цепочка клеток с ответвлениями.</summary>
    private List<Vector2i> CrackChain(Vector2i start, int length, int splits)
    {
        var dirs = new[] { new Vector2i(0, 1), new Vector2i(1, 0), new Vector2i(0, -1), new Vector2i(-1, 0) };
        var result = new List<Vector2i>();
        void Walk(Vector2i from, int steps)
        {
            var dir = _random.Pick(dirs);
            var current = from;
            for (var i = 0; i < steps; i++)
            {
                if (_random.Prob(CrackChainChance))
                    dir = _random.Pick(dirs);
                current += dir;
                result.Add(current);
            }
        }
        Walk(start, length);
        var main = result.ToList();
        for (var i = 0; i < splits && main.Count > 0; i++)
            Walk(_random.Pick(main), length / 2);
        return result;
    }

    private void OnWeakpointInteract(Entity<ImperialWeakpointComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = _tools.UseTool(args.Used, args.User, ent, (float) ent.Comp.SealTime.TotalSeconds, ent.Comp.SealQuality, new ImperialWeakpointSealDoAfterEvent(), fuel: 1);
    }

    private void OnWeakpointSealed(Entity<ImperialWeakpointComponent> ent, ref ImperialWeakpointSealDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;
        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("imperial-weakpoint-sealed"), ent, args.User);
        QueueDel(ent);
    }

    private void OnWeakpointExamined(Entity<ImperialWeakpointComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("imperial-weakpoint-examine-weld"));
        args.PushMarkup(Loc.GetString("imperial-weakpoint-examine-explode"));
    }

    // ───────────── Спасательные капсулы ─────────────

    private void Pods(ImperialTraitEscapePodsComponent trait)
    {
        var pods = EntityQueryEnumerator<EscapePodComponent, MapGridComponent>();
        while (pods.MoveNext(out var pod, out _, out var grid))
        {
            var seats = new List<EntityUid>();
            var children = Transform(pod).ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                if (HasComp<StrapComponent>(child))
                    seats.Add(child);
            }
            if (trait.SeatShare < 1f && seats.Count > 1)
            {
                var keep = Math.Max(1, (int) Math.Floor(seats.Count * trait.SeatShare));
                _random.Shuffle(seats);
                foreach (var seat in seats.Skip(keep))
                    QueueDel(seat);
            }
            foreach (var extra in trait.Extras)
            {
                var free = new List<Vector2i>();
                var tiles = _map.GetAllTilesEnumerator(pod, grid);
                while (tiles.MoveNext(out var tile))
                {
                    if (_places.IsFree((pod, grid), tile.Value.GridIndices))
                        free.Add(tile.Value.GridIndices);
                }
                if (free.Count > 0)
                    Spawn(extra, _map.GridTileToLocal(pod, grid, _random.Pick(free)));
            }
        }
    }

    // ───────────── Появление ─────────────

    private void OnSpawnComplete(PlayerSpawnCompleteEvent ev)
    {
        if (Active<ImperialTraitGlitchedPdasComponent>().Any())
        {
            foreach (var item in EnumerateCarried(ev.Mob))
            {
                if (TryComp<RingerComponent>(item, out var ringer))
                    GlitchPda(item, ringer);
            }
        }
        foreach (var trait in Active<ImperialTraitUniqueAiComponent>())
        {
            if (TryComp<SiliconLawProviderComponent>(ev.Mob, out var provider))
                ApplyUniqueLaws(ev.Mob, provider, trait);
        }
    }

    private IEnumerable<EntityUid> EnumerateCarried(EntityUid mob)
    {
        var inventory = EntityManager.System<Content.Shared.Inventory.InventorySystem>();
        var slots = inventory.GetSlotEnumerator(mob);
        while (slots.NextItem(out var item))
            yield return item;
    }
}
