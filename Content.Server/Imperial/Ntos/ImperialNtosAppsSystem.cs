using System.Linq;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Atmos.Monitor.Components;
using Content.Server.CartridgeLoader;
using Content.Server.Imperial.StationTraits;
using Content.Server.Popups;
using Content.Server.Station.Systems;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Monitor;
using Content.Shared.CartridgeLoader;
using Content.Shared.Imperial.Ntos;
using Content.Shared.Imperial.Power.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.PDA;
using Content.Shared.Popups;
using Content.Shared.Power.EntitySystems;
using Content.Shared.PowerCell;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Tag;
using Content.Shared.VendingMachines;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server.Imperial.Ntos;

/// <summary>
/// Программы NtOS TG сверх первой партии: тревоги станции, мониторинг суперматерии, управление ботами,
/// монитор киборгов, учёт запасов торгоматов, аркада Outbomb Cuban Pete и чат NTNet. Плюс ноутбук и планшет.
/// </summary>
public sealed class ImperialNtosAppsSystem : EntitySystem
{
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly CartridgeLoaderSystem _loader = default!;
    [Dependency] private readonly AtmosphereSystem _atmos = default!;
    [Dependency] private readonly StationSystem _station = default!;
    [Dependency] private readonly ImperialStationPlacesSystem _places = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly PowerCellSystem _cell = default!;
    [Dependency] private readonly SharedBatterySystem _battery = default!;
    [Dependency] private readonly TagSystem _tag = default!;
    [Dependency] private readonly PopupSystem _popup = default!;
    [Dependency] private readonly AudioSystem _audio = default!;
    [Dependency] private readonly SharedContainerSystem _container = default!;
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;
    [Dependency] private readonly UserInterfaceSystem _ui = default!;

    private static readonly ProtoId<TagPrototype> BotTag = "Bot";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ImperialNtosAlarmsComponent, CartridgeUiReadyEvent>((u, c, a) => UpdateAlarms(a.Loader));
        SubscribeLocalEvent<ImperialNtosAlarmsComponent, CartridgeMessageEvent>((u, c, a) => UpdateAlarms(GetEntity(a.LoaderUid)));

        SubscribeLocalEvent<ImperialNtosSupermatterComponent, CartridgeUiReadyEvent>((u, c, a) => UpdateSupermatter((u, c), a.Loader));
        SubscribeLocalEvent<ImperialNtosSupermatterComponent, CartridgeMessageEvent>(OnSupermatterMessage);

        SubscribeLocalEvent<ImperialNtosBotsComponent, CartridgeUiReadyEvent>((u, c, a) => UpdateBots(a.Loader));
        SubscribeLocalEvent<ImperialNtosBotsComponent, CartridgeMessageEvent>((u, c, a) => UpdateBots(GetEntity(a.LoaderUid)));

        SubscribeLocalEvent<ImperialNtosBorgsComponent, CartridgeUiReadyEvent>((u, c, a) => UpdateBorgs(a.Loader));
        SubscribeLocalEvent<ImperialNtosBorgsComponent, CartridgeMessageEvent>(OnBorgMessage);

        SubscribeLocalEvent<ImperialNtosRestockComponent, CartridgeUiReadyEvent>((u, c, a) => UpdateRestock(a.Loader));
        SubscribeLocalEvent<ImperialNtosRestockComponent, CartridgeMessageEvent>((u, c, a) => UpdateRestock(GetEntity(a.LoaderUid)));

        SubscribeLocalEvent<ImperialNtosArcadeComponent, CartridgeUiReadyEvent>((u, c, a) => UpdateArcade((u, c), a.Loader));
        SubscribeLocalEvent<ImperialNtosArcadeComponent, CartridgeMessageEvent>(OnArcadeMessage);

        SubscribeLocalEvent<ImperialNtosChatComponent, CartridgeUiReadyEvent>((u, c, a) => UpdateChat((u, c), a.Loader));
        SubscribeLocalEvent<ImperialNtosChatComponent, CartridgeMessageEvent>(OnChatMessage);

        SubscribeLocalEvent<ImperialNtosDeviceComponent, BoundUIOpenedEvent>((u, c, a) => _appearance.SetData(u, ImperialNtosDeviceVisuals.Open, true));
        SubscribeLocalEvent<ImperialNtosDeviceComponent, BoundUIClosedEvent>((u, c, a) =>
            _appearance.SetData(u, ImperialNtosDeviceVisuals.Open, _ui.IsUiOpen(u, ImperialNtosDeviceUiKey.Key)));
    }

    private string Location(EntityUid uid) => _places.NearestBeacon(uid) ?? "неизвестно";

    private EntityUid? StationOf(EntityUid uid) => _station.GetOwningStation(uid);

    private bool SameStation(EntityUid loader, EntityUid other)
    {
        var a = StationOf(loader);
        return a == null || a == StationOf(other);
    }

    // ───────────── Тревоги ─────────────

    /// <summary>alarm.dm: тревоги атмосферы и пожара на станции.</summary>
    private void UpdateAlarms(EntityUid loader)
    {
        var alarms = new List<ImperialNtosAlarmEntry>();
        var query = EntityQueryEnumerator<AtmosAlarmableComponent>();
        while (query.MoveNext(out var uid, out var alarm))
        {
            if (alarm.LastAlarmState is not (AtmosAlarmType.Warning or AtmosAlarmType.Danger) || !SameStation(loader, uid))
                continue;

            string category;
            if (HasComp<AirAlarmComponent>(uid))
                category = "Атмосфера";
            else if (HasComp<FireAlarmComponent>(uid))
                category = "Пожар";
            else
                continue;

            alarms.Add(new ImperialNtosAlarmEntry
            {
                Category = category,
                Name = Location(uid),
                Danger = alarm.LastAlarmState == AtmosAlarmType.Danger,
            });
        }

        _loader.UpdateCartridgeUiState(loader, new ImperialNtosAlarmsUiState(alarms.OrderBy(a => a.Category).ThenBy(a => a.Name).ToList()));
    }

    // ───────────── Суперматерия ─────────────

    private void UpdateSupermatter(Entity<ImperialNtosSupermatterComponent> ent, EntityUid loader)
    {
        var crystals = new List<ImperialNtosSupermatterEntry>();
        var query = EntityQueryEnumerator<SupermatterIntegrityComponent>();
        while (query.MoveNext(out var uid, out var sm))
        {
            if (!SameStation(loader, uid))
                continue;

            var entry = new ImperialNtosSupermatterEntry
            {
                Entity = GetNetEntity(uid),
                Name = Name(uid),
                Location = Location(uid),
                Integrity = sm.MaxIntegrity > 0 ? sm.Integrity / sm.MaxIntegrity * 100f : 0,
                Active = sm.Activated,
            };

            if (_atmos.GetContainingMixture(uid) is { } mixture)
            {
                entry.Pressure = mixture.Pressure;
                entry.Temperature = mixture.Temperature;
                var total = mixture.TotalMoles;
                for (var i = 0; i < Atmospherics.TotalNumberOfGases; i++)
                {
                    var moles = mixture.GetMoles(i);
                    if (moles <= 0.01f)
                        continue;
                    var gas = _atmos.GetGas(i);
                    entry.Gases.Add(new ImperialNtosGasEntry
                    {
                        Gas = Loc.GetString(gas.Name),
                        Moles = moles,
                        Percent = total > 0 ? moles / total * 100f : 0,
                    });
                }
            }

            crystals.Add(entry);
        }

        _loader.UpdateCartridgeUiState(loader, new ImperialNtosSupermatterUiState(crystals, ent.Comp.Selected));
    }

    private void OnSupermatterMessage(Entity<ImperialNtosSupermatterComponent> ent, ref CartridgeMessageEvent args)
    {
        if (args is ImperialNtosSupermatterSelectMessage select)
            ent.Comp.Selected = select.Crystal;
        UpdateSupermatter(ent, GetEntity(args.LoaderUid));
    }

    // ───────────── Боты и киборги ─────────────

    /// <summary>robocontrol.dm: список ботов с местом и состоянием.</summary>
    private void UpdateBots(EntityUid loader)
    {
        var units = new List<ImperialNtosUnitEntry>();
        var query = EntityQueryEnumerator<TagComponent>();
        while (query.MoveNext(out var uid, out var tags))
        {
            if (!_tag.HasTag(tags, BotTag) || !SameStation(loader, uid))
                continue;

            var dead = _mobState.IsDead(uid);
            units.Add(new ImperialNtosUnitEntry
            {
                Entity = GetNetEntity(uid),
                Name = Name(uid),
                Location = Location(uid),
                Status = dead ? "Уничтожен" : "Активен",
                Ok = !dead,
            });
        }

        _loader.UpdateCartridgeUiState(loader, new ImperialNtosUnitsUiState(units.OrderBy(u => u.Name).ToList()));
    }

    /// <summary>borg_monitor.dm: киборги станции, заряд и место.</summary>
    private void UpdateBorgs(EntityUid loader)
    {
        var units = new List<ImperialNtosUnitEntry>();
        var query = EntityQueryEnumerator<BorgChassisComponent>();
        while (query.MoveNext(out var uid, out var chassis))
        {
            if (!SameStation(loader, uid))
                continue;

            float? charge = null;
            if (_cell.TryGetBatteryFromSlot(uid, out var battery))
                charge = _battery.GetChargeLevel(battery.Value.AsNullable()) * 100f;

            var dead = _mobState.IsDead(uid);
            units.Add(new ImperialNtosUnitEntry
            {
                Entity = GetNetEntity(uid),
                Name = Name(uid),
                Location = Location(uid),
                Status = dead ? "Уничтожен" : chassis.BrainEntity == null ? "Без мозга" : chassis.Active ? "Работает" : "Выключен",
                Charge = charge,
                Ok = !dead && chassis.Active,
            });
        }

        _loader.UpdateCartridgeUiState(loader, new ImperialNtosUnitsUiState(units.OrderBy(u => u.Name).ToList()));
    }

    /// <summary>borg_monitor: сообщение киборгу.</summary>
    private void OnBorgMessage(Entity<ImperialNtosBorgsComponent> ent, ref CartridgeMessageEvent args)
    {
        var loader = GetEntity(args.LoaderUid);
        if (args is ImperialNtosBorgMessage message && GetEntity(message.Borg) is { } borg && HasComp<BorgChassisComponent>(borg))
        {
            var text = message.Text.Trim();
            if (text.Length > 200)
                text = text.Substring(0, 200);
            if (text.Length > 0)
            {
                var sender = TryComp<PdaComponent>(loader, out var pda) && pda.OwnerName != null ? pda.OwnerName : Name(args.Actor);
                _popup.PopupEntity(Loc.GetString("imperial-ntos-borg-message", ("sender", sender), ("text", text)), borg, borg, PopupType.Large);
                _audio.PlayEntity(new SoundPathSpecifier("/Audio/Machines/twobeep.ogg"), borg, borg);
            }
        }
        UpdateBorgs(loader);
    }

    // ───────────── Торгоматы ─────────────

    /// <summary>restock_tracker.dm: торгоматы по степени пустоты.</summary>
    private void UpdateRestock(EntityUid loader)
    {
        var units = new List<ImperialNtosUnitEntry>();
        var query = EntityQueryEnumerator<VendingMachineComponent>();
        while (query.MoveNext(out var uid, out var vending))
        {
            if (!SameStation(loader, uid) || !_proto.TryIndex<VendingMachineInventoryPrototype>(vending.PackPrototypeId, out var pack))
                continue;

            var full = pack.StartingInventory.Values.Sum(v => (long) v);
            if (full <= 0)
                continue;
            var current = vending.Inventory.Values.Sum(v => (long) v.Amount);
            var percent = Math.Clamp(current * 100f / full, 0, 100);
            units.Add(new ImperialNtosUnitEntry
            {
                Entity = GetNetEntity(uid),
                Name = Name(uid),
                Location = Location(uid),
                Status = $"{percent:0}%",
                Charge = percent,
                Ok = percent > 50,
            });
        }

        _loader.UpdateCartridgeUiState(loader, new ImperialNtosUnitsUiState(units.OrderBy(u => u.Charge).ToList()));
    }

    // ───────────── Аркада ─────────────

    private static readonly string[] BossNames =
    {
        "Прислужник Кубинца Пита", "Кубинец Пит", "Джордж Мелон", "Космический Карл", "Проклятый ассистент", "Робо-клоун",
    };

    private void UpdateArcade(Entity<ImperialNtosArcadeComponent> ent, EntityUid loader)
    {
        var c = ent.Comp;
        _loader.UpdateCartridgeUiState(loader, new ImperialNtosArcadeUiState(c.BossHp, c.BossMp, c.PlayerHp, c.PlayerMp, c.Tickets, c.Active, c.Status, c.BossName));
    }

    private void PlayArcade(EntityUid loader, string sound)
    {
        _audio.PlayPvs(new SoundPathSpecifier($"/Audio/Imperial/Ntos/arcade_{sound}.ogg"), loader, AudioParams.Default.WithVolume(-4));
    }

    /// <summary>arcade.dm: удар, лечение, восстановление маны; ответ босса; новая игра.</summary>
    private void OnArcadeMessage(Entity<ImperialNtosArcadeComponent> ent, ref CartridgeMessageEvent args)
    {
        var loader = GetEntity(args.LoaderUid);
        var c = ent.Comp;
        if (args is not ImperialNtosArcadeMessage message)
            return;

        if (message.Action == "start")
        {
            c.BossHp = c.StartBossHp;
            c.BossMp = c.StartBossMp;
            c.PlayerHp = c.StartPlayerHp;
            c.PlayerMp = c.StartPlayerMp;
            c.Active = true;
            c.BossName = _random.Pick(BossNames);
            c.Status = "«Нанотрейзен» говорит: победители приносят нам деньги.";
            UpdateArcade(ent, loader);
            return;
        }

        if (!c.Active)
            return;

        switch (message.Action)
        {
            case "attack":
                var attack = _random.Next(2, 7);
                c.BossHp -= attack;
                c.Status = $"Вы атакуете на {attack} урона.";
                PlayArcade(loader, "hit");
                break;
            case "heal":
                var heal = _random.Next(6, 9);
                c.PlayerHp += heal;
                c.PlayerMp -= _random.Next(1, 4);
                c.Status = $"Вы восстанавливаете {heal} здоровья.";
                PlayArcade(loader, "heal");
                break;
            case "recharge":
                var mana = _random.Next(4, 8);
                c.PlayerMp += mana;
                c.Status = $"Вы восстанавливаете {mana} маны.";
                PlayArcade(loader, "mana");
                break;
            default:
                return;
        }

        if (!CheckArcadeEnd(ent, loader))
        {
            // enemy_check(): воровство маны, лечение или удар.
            var bossAttack = _random.Next(3, 7);
            var bossMana = _random.Next(2, 5);
            var bossHeal = _random.Next(4, 7);
            if (c.BossMp <= 5)
            {
                c.Status += $" {c.BossName} крадёт у вас {bossMana} маны!";
                c.PlayerMp -= bossMana;
                c.BossMp += bossMana;
                PlayArcade(loader, "steal");
            }
            else if (c.BossHp < 12)
            {
                c.Status += $" {c.BossName} лечится на {bossHeal}!";
                c.BossHp += bossHeal;
                c.BossMp -= bossMana;
                PlayArcade(loader, "heal");
            }
            else
            {
                c.Status += $" {c.BossName} бьёт вас на {bossAttack} урона!";
                c.PlayerHp -= bossAttack;
                PlayArcade(loader, "hit");
            }
            CheckArcadeEnd(ent, loader);
        }

        UpdateArcade(ent, loader);
    }

    /// <summary>game_check(): победа даёт билет, поражение — конец игры.</summary>
    private bool CheckArcadeEnd(Entity<ImperialNtosArcadeComponent> ent, EntityUid loader)
    {
        var c = ent.Comp;
        if (c.BossHp <= 0)
        {
            c.Status = $"Вы сокрушили: {c.BossName}! Ликуйте!";
            c.Active = false;
            c.Tickets++;
            PlayArcade(loader, "win");
            return true;
        }
        if (c.PlayerHp <= 0 || c.PlayerMp <= 0)
        {
            c.Status = "Вы повержены... как же теперь станция?";
            c.Active = false;
            PlayArcade(loader, "lose");
            return true;
        }
        return false;
    }

    // ───────────── Чат NTNet ─────────────

    private sealed class ChatChannel
    {
        public int Id;
        public string Title = string.Empty;
        public string? Password;
        public EntityUid Operator;
        public readonly HashSet<EntityUid> Members = new();
        public readonly List<string> Messages = new();
    }

    private readonly List<ChatChannel> _channels = new();
    private int _nextChannel;
    private const int MaxMessages = 100;

    private string ChatName(Entity<ImperialNtosChatComponent> ent, EntityUid loader)
    {
        if (ent.Comp.Username.Length > 0)
            return ent.Comp.Username;
        if (TryComp<PdaComponent>(loader, out var pda) && pda.OwnerName != null)
            return pda.OwnerName;
        return _container.TryGetOuterContainer(loader, Transform(loader), out var container) ? Name(container.Owner) : $"Гость{loader.Id % 1000}";
    }

    private void UpdateChat(Entity<ImperialNtosChatComponent> ent, EntityUid loader)
    {
        _channels.RemoveAll(c => c.Members.Count == 0 && c.Id != 0);
        if (_channels.All(c => c.Id != 0))
            _channels.Insert(0, new ChatChannel { Id = 0, Title = "#общий" });

        var active = _channels.FirstOrDefault(c => c.Id == ent.Comp.Channel && c.Members.Contains(ent));
        var channels = _channels.Select(c => new ImperialNtosChatChannelEntry
        {
            Id = c.Id,
            Title = c.Title,
            Members = c.Members.Count,
            Joined = c.Members.Contains(ent),
            Password = c.Password != null,
        }).ToList();

        var members = active?.Members.Where(m => !Deleted(m)).Select(m =>
            TryComp<ImperialNtosChatComponent>(m, out var chat) && chat.Username.Length > 0 ? chat.Username : Name(m)).ToList() ?? new List<string>();

        _loader.UpdateCartridgeUiState(loader, new ImperialNtosChatUiState(ChatName(ent, loader), channels, active?.Id,
            active?.Messages.ToList() ?? new List<string>(), members, active != null && active.Operator == ent.Owner));
    }

    /// <summary>NTNet Relay Chat: каналы, вход по паролю, сообщения, смена ника.</summary>
    private void OnChatMessage(Entity<ImperialNtosChatComponent> ent, ref CartridgeMessageEvent args)
    {
        var loader = GetEntity(args.LoaderUid);
        if (args is not ImperialNtosChatMessage message)
            return;

        var text = message.Text.Trim();
        if (text.Length > 300)
            text = text.Substring(0, 300);
        var name = ChatName(ent, loader);
        var channel = _channels.FirstOrDefault(c => c.Id == message.Channel);

        switch (message.Action)
        {
            case "create" when text.Length > 0:
                var created = new ChatChannel { Id = ++_nextChannel, Title = text.StartsWith('#') ? text : "#" + text, Operator = ent };
                created.Members.Add(ent);
                _channels.Add(created);
                ent.Comp.Channel = created.Id;
                break;
            case "join" when channel != null:
                if (channel.Password != null && channel.Password != text && channel.Operator != ent.Owner)
                {
                    _popup.PopupEntity(Loc.GetString("imperial-ntos-chat-wrong-password"), args.Actor, args.Actor);
                    break;
                }
                if (channel.Members.Add(ent))
                    AddChatLine(channel, $"*** {name} заходит в канал.");
                ent.Comp.Channel = channel.Id;
                break;
            case "leave" when channel != null:
                if (channel.Members.Remove(ent))
                    AddChatLine(channel, $"*** {name} покидает канал.");
                if (ent.Comp.Channel == channel.Id)
                    ent.Comp.Channel = null;
                break;
            case "send" when channel != null && channel.Members.Contains(ent) && text.Length > 0:
                AddChatLine(channel, $"{name}: {text}");
                break;
            case "nick" when text.Length > 0:
                ent.Comp.Username = text.Length > 24 ? text.Substring(0, 24) : text;
                break;
            case "password" when channel != null && channel.Operator == ent.Owner:
                channel.Password = text.Length > 0 ? text : null;
                break;
        }

        UpdateChat(ent, loader);
        RefreshChatViewers();
    }

    private void AddChatLine(ChatChannel channel, string line)
    {
        channel.Messages.Add(line);
        if (channel.Messages.Count > MaxMessages)
            channel.Messages.RemoveAt(0);
    }

    /// <summary>Обновить чат у всех, у кого он сейчас открыт.</summary>
    private void RefreshChatViewers()
    {
        var query = EntityQueryEnumerator<CartridgeLoaderComponent>();
        while (query.MoveNext(out var loader, out var comp))
        {
            if (comp.ActiveProgram is { } program && TryComp<ImperialNtosChatComponent>(program, out var chat))
                UpdateChat((program, chat), loader);
        }
    }
}
