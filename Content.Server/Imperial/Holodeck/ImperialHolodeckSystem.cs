using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Chat.Systems;
using Content.Server.Power.Components;
using Content.Shared.Atmos;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Emag.Components;
using Content.Shared.Emag.Systems;
using Content.Shared.Imperial.Holodeck;
using Content.Shared.Maps;
using Content.Shared.Mobs;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Weapons.Melee.Events;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.ContentPack;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using YamlDotNet.RepresentationModel;

namespace Content.Server.Imperial.Holodeck;

/// <summary>/obj/machinery/computer/holodeck: консоль голодека.</summary>
[RegisterComponent]
public sealed partial class ImperialHolodeckConsoleComponent : Component
{
    /// <summary>offline_program.</summary>
    [DataField]
    public string Offline = "holodeck_offline";

    /// <summary>На каком расстоянии искать комнату голодека.</summary>
    [DataField]
    public float LinkRange = 25f;

    [ViewVariables]
    public string Program = string.Empty;

    [ViewVariables]
    public string? LastProgram;

    [ViewVariables]
    public EntityUid? Origin;

    [ViewVariables]
    public readonly List<EntityUid> Spawned = new();

    /// <summary>emagged: защиты сняты (emag или силикон).</summary>
    [ViewVariables]
    public bool SafetyOff;

    [ViewVariables]
    public bool Damaged;

    [ViewVariables]
    public TimeSpan NextLoad;

    [ViewVariables]
    public TimeSpan NextCheck;

    [DataField]
    public TimeSpan PowerChangedDelay = TimeSpan.FromSeconds(2.5);
}

/// <summary>Левый нижний угол комнаты голодека (area/station/holodeck). Комната — 9×10 клеток.</summary>
[RegisterComponent]
public sealed partial class ImperialHolodeckOriginComponent : Component
{
    [DataField]
    public int Width = 9;

    [DataField]
    public int Height = 10;
}

/// <summary>HOLOGRAM_1: сущность создана голодеком и исчезает вместе с программой.</summary>
[RegisterComponent]
public sealed partial class ImperialHologramComponent : Component
{
    [ViewVariables]
    public EntityUid Console;
}

/// <summary>/turf/open/floor/holofloor/plating/burnmix: на клетке смесь кислорода и плазмы.</summary>
[RegisterComponent]
public sealed partial class ImperialHoloGasComponent : Component
{
    [DataField]
    public float Oxygen = 2500f;

    [DataField]
    public float Plasma = 5000f;

    [DataField]
    public float Temperature = 370f;
}

/// <summary>/obj/effect/holodeck_effect/sparks: искры и поджог при загрузке.</summary>
[RegisterComponent]
public sealed partial class ImperialHoloSparksComponent : Component;

public sealed class ImperialHolodeckSystem : EntitySystem
{
    [Dependency] private readonly Content.Server.Imperial.Helpers.Schedule.ImperialScheduleSystem _schedule = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IResourceManager _res = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly UserInterfaceSystem _ui = default!;
    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly TileSystem _tiles = default!;
    [Dependency] private readonly ITileDefinitionManager _tileDefs = default!;
    [Dependency] private readonly SharedTransformSystem _xform = default!;
    [Dependency] private readonly ChatSystem _chat = default!;
    [Dependency] private readonly AudioSystem _audio = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly EmagSystem _emag = default!;
    [Dependency] private readonly DamageableSystem _damage = default!;
    [Dependency] private readonly AtmosphereSystem _atmos = default!;
    [Dependency] private readonly TurfSystem _turf = default!;

    /// <summary>HOLODECK_CD и HOLODECK_DMG_CD.</summary>
    private static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan DamagedCooldown = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan CheckRate = TimeSpan.FromSeconds(1);
    private static readonly SoundSpecifier SparkSound = new SoundCollectionSpecifier("sparks");
    private static readonly ProtoId<DamageTypePrototype> Stamina = "Stamina";

    private readonly Dictionary<ResPath, Layout> _layouts = new();

    private static readonly EntProtoId EffectSparks = "EffectSparks";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ImperialHolodeckConsoleComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<ImperialHolodeckConsoleComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<ImperialHolodeckConsoleComponent, PowerChangedEvent>(OnPowerChanged);
        SubscribeLocalEvent<ImperialHolodeckConsoleComponent, GotEmaggedEvent>(OnEmagged);
        SubscribeLocalEvent<ImperialHolodeckConsoleComponent, BoundUIOpenedEvent>((u, c, a) => UpdateUi((u, c), a.Actor));
        Subs.BuiEvents<ImperialHolodeckConsoleComponent>(ImperialHolodeckUiKey.Key, subs =>
        {
            subs.Event<ImperialHolodeckLoadMessage>(OnLoad);
            subs.Event<ImperialHolodeckSafetyMessage>(OnSafety);
        });
        SubscribeLocalEvent<ImperialHologramComponent, MeleeHitEvent>(OnHologramHit);
        SubscribeLocalEvent<ImperialHologramComponent, MobStateChangedEvent>(OnHologramDied);
    }

    // ───────────── Связь с комнатой ─────────────

    private void OnMapInit(Entity<ImperialHolodeckConsoleComponent> ent, ref MapInitEvent args)
    {
        Link(ent);
        ent.Comp.NextLoad = _timing.CurTime + Cooldown;
        LoadProgram(ent, ent.Comp.Offline, force: true);
    }

    /// <summary>linked: ближайшая комната голодека на той же сетке.</summary>
    private bool Link(Entity<ImperialHolodeckConsoleComponent> ent)
    {
        if (ent.Comp.Origin is { } existing && !TerminatingOrDeleted(existing))
            return true;
        var xform = Transform(ent);
        var pos = _xform.GetWorldPosition(xform);
        EntityUid? best = null;
        var bestDist = ent.Comp.LinkRange;
        var query = EntityQueryEnumerator<ImperialHolodeckOriginComponent, TransformComponent>();
        while (query.MoveNext(out var origin, out _, out var originXform))
        {
            if (originXform.GridUid != xform.GridUid)
                continue;
            var dist = (_xform.GetWorldPosition(originXform) - pos).Length();
            if (dist >= bestDist)
                continue;
            bestDist = dist;
            best = origin;
        }
        ent.Comp.Origin = best;
        return best != null;
    }

    private void OnShutdown(Entity<ImperialHolodeckConsoleComponent> ent, ref ComponentShutdown args)
    {
        Clear(ent);
    }

    private bool Powered(EntityUid uid) => !TryComp<ApcPowerReceiverComponent>(uid, out var power) || power.Powered;

    /// <summary>toggle_power: без питания голодек выключается и потом возвращает программу.</summary>
    private void OnPowerChanged(Entity<ImperialHolodeckConsoleComponent> ent, ref PowerChangedEvent args)
    {
        if (!args.Powered)
        {
            if (ent.Comp.Program != ent.Comp.Offline)
                ent.Comp.LastProgram = ent.Comp.Program;
            LoadProgram(ent, ent.Comp.Offline, force: true);
        }
        else if (ent.Comp.LastProgram is { } last && last != ent.Comp.Offline)
        {
            var program = last;
            _schedule.Schedule(ent.Comp.PowerChangedDelay, () =>
            {
                if (!TerminatingOrDeleted(ent) && Powered(ent))
                    LoadProgram(ent, program, force: true);
            });
        }
    }

    // ───────────── Интерфейс ─────────────

    private bool CanToggleSafety(EntityUid user) => HasComp<BorgChassisComponent>(user) || HasComp<StationAiHeldComponent>(user);

    private void UpdateUi(Entity<ImperialHolodeckConsoleComponent> ent, EntityUid? user = null)
    {
        var state = new ImperialHolodeckBuiState
        {
            Program = ent.Comp.Program,
            SafetyOff = ent.Comp.SafetyOff,
            CanToggleSafety = user != null && CanToggleSafety(user.Value),
            Linked = Link(ent),
            Programs = _proto.EnumeratePrototypes<ImperialHolodeckProgramPrototype>()
                .Where(p => p.ID != ent.Comp.Offline && (!p.Restricted || ent.Comp.SafetyOff))
                .OrderBy(p => p.Restricted).ThenBy(p => p.Order)
                .Select(p => new ImperialHolodeckProgramData { Id = p.ID, Name = Loc.GetString(p.Name), Restricted = p.Restricted })
                .ToList(),
        };
        _ui.SetUiState(ent.Owner, ImperialHolodeckUiKey.Key, state);
    }

    private void OnLoad(Entity<ImperialHolodeckConsoleComponent> ent, ref ImperialHolodeckLoadMessage args)
    {
        if (!_proto.TryIndex<ImperialHolodeckProgramPrototype>(args.Program, out var program) || program.Restricted && !ent.Comp.SafetyOff)
            return;
        if (program.Restricted)
            Log.Info($"{ToPrettyString(args.Actor)} loaded a restricted Holodeck program: {program.ID}.");
        LoadProgram(ent, program.ID);
        UpdateUi(ent, args.Actor);
    }

    /// <summary>«safety»: силикон переключает защиту; при снятии защиты текущая программа аварийно выключается.</summary>
    private void OnSafety(Entity<ImperialHolodeckConsoleComponent> ent, ref ImperialHolodeckSafetyMessage args)
    {
        if (!ent.Comp.SafetyOff && !CanToggleSafety(args.Actor))
            return;
        if (ent.Comp.SafetyOff && ent.Comp.Program != ent.Comp.Offline)
            EmergencyShutdown(ent);
        ent.Comp.SafetyOff = !ent.Comp.SafetyOff;
        Say(ent, Loc.GetString("imperial-holodeck-safety-reset"));
        UpdateUi(ent, args.Actor);
    }

    private void OnEmagged(Entity<ImperialHolodeckConsoleComponent> ent, ref GotEmaggedEvent args)
    {
        if (!_emag.CompareFlag(args.Type, EmagType.Interaction) || ent.Comp.SafetyOff)
            return;
        args.Handled = true;
        ent.Comp.SafetyOff = true;
        _audio.PlayPvs(SparkSound, ent);
        _popup.PopupEntity(Loc.GetString("imperial-holodeck-emagged-user"), ent, args.UserUid);
        Say(ent, Loc.GetString("imperial-holodeck-emagged"));
        Log.Info($"{ToPrettyString(args.UserUid)} emagged the Holodeck Control Console.");
    }

    private void Say(EntityUid uid, string text) =>
        _chat.TrySendInGameICMessage(uid, text, InGameICChatType.Speak, ChatTransmitRange.Normal);

    // ───────────── Загрузка программ ─────────────

    /// <summary>load_program: убрать прежнюю проекцию, положить полы и расставить голограммы.</summary>
    public void LoadProgram(Entity<ImperialHolodeckConsoleComponent> ent, string programId, bool force = false)
    {
        if (ent.Comp.Program == programId)
            return;
        if (!Powered(ent))
        {
            programId = ent.Comp.Offline;
            force = true;
        }
        if (!force && _timing.CurTime < ent.Comp.NextLoad)
        {
            Say(ent, Loc.GetString("imperial-holodeck-recalibrating"));
            return;
        }
        ent.Comp.NextLoad = _timing.CurTime + (ent.Comp.Damaged ? Cooldown + DamagedCooldown : Cooldown);
        if (ent.Comp.Damaged && FloorIntact(ent))
            ent.Comp.Damaged = false;

        if (!_proto.TryIndex<ImperialHolodeckProgramPrototype>(programId, out var program) ||
            !Link(ent) || ent.Comp.Origin is not { } origin ||
            !TryComp<ImperialHolodeckOriginComponent>(origin, out var room) ||
            Transform(origin).GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid) ||
            GetLayout(program.Layout) is not { } layout)
            return;

        ent.Comp.Program = programId;
        Clear(ent);

        var start = _map.TileIndicesFor(gridUid, grid, Transform(origin).Coordinates);
        var tiles = new List<(Vector2i, Tile)>();
        var spawns = new List<(Vector2i Pos, string Proto, float Rot)>();
        for (var row = 0; row < layout.Rows.Count && row < room.Height; row++)
        {
            var line = layout.Rows[row];
            var y = room.Height - 1 - row;
            for (var col = 0; col * layout.KeyLength < line.Length && col < room.Width; col++)
            {
                var key = line.Substring(col * layout.KeyLength, layout.KeyLength);
                if (!layout.Legend.TryGetValue(key, out var cell))
                    continue;
                var pos = start + new Vector2i(col, y);
                // Голодек проецирует только на пол комнаты: стены и космос остаются как есть.
                if (!_map.TryGetTileRef(gridUid, grid, pos, out var tileRef) || tileRef.Tile.IsEmpty || _turf.IsSpace(tileRef))
                    continue;
                if (cell.Tile is { } tileId && _tileDefs.TryGetDefinition(tileId, out var def))
                    tiles.Add((pos, new Tile(def.TileId)));
                foreach (var (proto, rot) in cell.Entities)
                    spawns.Add((pos, proto, rot));
            }
        }
        _map.SetTiles(gridUid, grid, tiles);

        foreach (var (pos, raw, rot) in spawns)
        {
            if (raw.StartsWith('#'))
                continue;
            var proto = raw.StartsWith("rand:") ? _random.Pick(raw[5..].Split(',')) : raw;
            if (!_proto.HasIndex<EntityPrototype>(proto))
            {
                Log.Warning($"Holodeck program {programId}: unknown prototype {proto}");
                continue;
            }
            var spawned = Spawn(proto, new EntityCoordinates(gridUid, pos + new Vector2(0.5f, 0.5f)));
            if (rot != 0)
                _xform.SetLocalRotation(spawned, Angle.FromDegrees(rot));
            Track(ent, spawned);
            Activate(spawned, gridUid, pos);
        }
    }

    /// <summary>finalize_spawned: голограмма знает свою консоль.</summary>
    private void Track(Entity<ImperialHolodeckConsoleComponent> ent, EntityUid spawned)
    {
        EnsureComp<ImperialHologramComponent>(spawned).Console = ent;
        ent.Comp.Spawned.Add(spawned);
    }

    /// <summary>holodeck_effect/activate: газ для огневых испытаний и искры.</summary>
    private void Activate(EntityUid spawned, EntityUid gridUid, Vector2i pos)
    {
        if (TryComp<ImperialHoloGasComponent>(spawned, out var gas) && _atmos.GetTileMixture(gridUid, null, pos, true) is { } mixture)
        {
            mixture.AdjustMoles(Gas.Oxygen, gas.Oxygen / 10f);
            mixture.AdjustMoles(Gas.Plasma, gas.Plasma / 10f);
            mixture.Temperature = gas.Temperature;
        }
        if (HasComp<ImperialHoloSparksComponent>(spawned))
        {
            Spawn(EffectSparks, Transform(spawned).Coordinates);
            _audio.PlayPvs(SparkSound, spawned);
            _atmos.HotspotExpose(gridUid, pos, 5000f, 500f, spawned, true);
        }
    }

    /// <summary>clear_projection / derez.</summary>
    private void Clear(Entity<ImperialHolodeckConsoleComponent> ent)
    {
        foreach (var holo in ent.Comp.Spawned)
        {
            if (!TerminatingOrDeleted(holo))
                QueueDel(holo);
        }
        ent.Comp.Spawned.Clear();
    }

    private void EmergencyShutdown(Entity<ImperialHolodeckConsoleComponent> ent)
    {
        ent.Comp.LastProgram = ent.Comp.Program;
        LoadProgram(ent, ent.Comp.Offline, force: true);
    }

    // ───────────── Голограммы ─────────────

    /// <summary>nerf: с защитой оружие голодека бьёт только по выносливости.</summary>
    private void OnHologramHit(Entity<ImperialHologramComponent> ent, ref MeleeHitEvent args)
    {
        if (!TryComp<ImperialHolodeckConsoleComponent>(ent.Comp.Console, out var console) || console.SafetyOff || args.HitEntities.Count == 0)
            return;
        var total = args.BaseDamage.GetTotal() + args.BonusDamage.GetTotal();
        args.BonusDamage = -args.BaseDamage;
        var stamina = new DamageSpecifier(_proto.Index(Stamina), total);
        foreach (var hit in args.HitEntities)
            _damage.TryChangeDamage(hit, stamina, origin: args.User);
    }

    /// <summary>Голографическое существо после смерти рассеивается.</summary>
    private void OnHologramDied(Entity<ImperialHologramComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead)
            QueueDel(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<ImperialHolodeckConsoleComponent>();
        while (query.MoveNext(out var uid, out var console))
        {
            if (now < console.NextCheck)
                continue;
            console.NextCheck = now + CheckRate;
            var ent = (uid, console);
            if (console.Program == console.Offline || console.Origin is not { } origin || TerminatingOrDeleted(origin))
                continue;

            // floorcheck: пробитый пол — перегрузка, искры и аварийное отключение.
            if (!FloorIntact(ent))
            {
                EmergencyShutdown(ent);
                console.Damaged = true;
                _popup.PopupEntity(Loc.GetString("imperial-holodeck-overload"), uid, PopupType.LargeCaution);
                Spawn(EffectSparks, Transform(origin).Coordinates);
                continue;
            }

            // С защитой всё, что вынесли из комнаты, рассеивается.
            if (console.SafetyOff)
                continue;
            console.Spawned.RemoveAll(e => TerminatingOrDeleted(e));
            foreach (var holo in console.Spawned.ToList())
            {
                if (InRoom(origin, holo))
                    continue;
                _popup.PopupEntity(Loc.GetString("imperial-holodeck-fades", ("item", holo)), holo);
                console.Spawned.Remove(holo);
                QueueDel(holo);
            }
        }
    }

    private bool InRoom(EntityUid origin, EntityUid holo)
    {
        var originXform = Transform(origin);
        if (originXform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid) ||
            !TryComp<ImperialHolodeckOriginComponent>(origin, out var room))
            return false;
        var coords = _xform.GetMapCoordinates(holo);
        if (coords.MapId != originXform.MapID)
            return false;
        var start = _map.TileIndicesFor(gridUid, grid, originXform.Coordinates);
        var tile = _map.TileIndicesFor(gridUid, grid, coords);
        var d = tile - start;
        return d.X >= 0 && d.Y >= 0 && d.X < room.Width && d.Y < room.Height;
    }

    /// <summary>Все клетки комнаты — пол (не космос).</summary>
    private bool FloorIntact(Entity<ImperialHolodeckConsoleComponent> ent)
    {
        if (ent.Comp.Origin is not { } origin || !TryComp<ImperialHolodeckOriginComponent>(origin, out var room) ||
            Transform(origin).GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return true;
        var start = _map.TileIndicesFor(gridUid, grid, Transform(origin).Coordinates);
        for (var x = 0; x < room.Width; x++)
        for (var y = 0; y < room.Height; y++)
        {
            if (!_map.TryGetTileRef(gridUid, grid, start + new Vector2i(x, y), out var tile) || tile.Tile.IsEmpty)
                return false;
        }
        return true;
    }

    // ───────────── Раскладки ─────────────

    private sealed class Layout
    {
        public int KeyLength = 1;
        public readonly Dictionary<string, Cell> Legend = new();
        public readonly List<string> Rows = new();
    }

    private sealed class Cell
    {
        public string? Tile;
        public readonly List<(string Proto, float Rot)> Entities = new();
    }

    private Layout? GetLayout(ResPath path)
    {
        if (_layouts.TryGetValue(path, out var cached))
            return cached;
        if (!_res.TryContentFileRead(path, out var stream))
        {
            Log.Error($"Holodeck layout not found: {path}");
            return null;
        }
        using var reader = new StreamReader(stream);
        var yaml = new YamlStream();
        yaml.Load(reader);
        var root = (YamlMappingNode) yaml.Documents[0].RootNode;
        var layout = new Layout
        {
            KeyLength = int.Parse(((YamlScalarNode) root["keyLength"]).Value!, CultureInfo.InvariantCulture),
        };
        foreach (var (keyNode, valueNode) in (YamlMappingNode) root["legend"])
        {
            var cell = new Cell();
            var map = (YamlMappingNode) valueNode;
            if (map.Children.TryGetValue(new YamlScalarNode("t"), out var t))
                cell.Tile = ((YamlScalarNode) t).Value;
            if (map.Children.TryGetValue(new YamlScalarNode("e"), out var e))
            {
                foreach (var entNode in (YamlSequenceNode) e)
                {
                    var raw = ((YamlScalarNode) entNode).Value!;
                    var at = raw.IndexOf('@');
                    cell.Entities.Add(at < 0 ? (raw, 0f) : (raw[..at], float.Parse(raw[(at + 1)..], CultureInfo.InvariantCulture)));
                }
            }
            layout.Legend[((YamlScalarNode) keyNode).Value!] = cell;
        }
        foreach (var row in (YamlSequenceNode) root["rows"])
            layout.Rows.Add(((YamlScalarNode) row).Value!);
        _layouts[path] = layout;
        return layout;
    }
}
