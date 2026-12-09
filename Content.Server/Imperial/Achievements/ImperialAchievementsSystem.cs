using System.Linq;
using System.Text.Json;
using Content.Server.Chat.Managers;
using Content.Server.GameTicking;
using Content.Server.Imperial.Heretic;
using Content.Server.Mining;
using Content.Shared.Chat;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Imperial.Achievements;
using Content.Server.Imperial.Heretic.Rule;
using Content.Shared.Imperial.Heretic.Core;
using Content.Shared.Imperial.ICCVar;
using Content.Shared.Item;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.ContentPack;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server.Imperial.Achievements;

/// <summary>Метка оружия ближнего боя: удар по себе (selfouch).</summary>
[RegisterComponent]
public sealed partial class ImperialAchievementMeleeComponent : Component;

/// <summary>Метка метеора: осмотр летящего обломка (meteor_examine).</summary>
[RegisterComponent]
public sealed partial class ImperialAchievementMeteorComponent : Component;

/// <summary>
/// SSachievements и /datum/achievement_data TG. В TG значения лежат в базе данных; у нас — JSON-файл на игрока
/// в данных сервера (imperial_achievements/&lt;userId&gt;.json) и общий файл с числом получивших и рекордами.
/// </summary>
public sealed class ImperialAchievementsSystem : EntitySystem
{
    [Dependency] private readonly IChatManager _chat = default!;
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly IPlayerManager _players = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly IResourceManager _resources = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly ExamineSystemShared _examine = default!;
    [Dependency] private readonly GameTicker _ticker = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly SharedMindSystem _mind = default!;

    private static readonly ResPath Dir = new("/imperial_achievements");
    private static readonly ResPath GlobalPath = Dir / "_global.json";

    /// <summary>achievement_range kill_achievement.</summary>
    private const float KillRange = 7f;

    /// <summary>DESENSITIZED: (1 - 0.1) / 0.025 смертей людей на виду за смену.</summary>
    private const int DesensitizedDeaths = 36;
    private const float DeathViewRange = 7f;

    /// <summary>Сколько рекордов показывать.</summary>
    private const int HighScoreCount = 5;

    private static readonly ProtoId<ImperialAchievementPrototype> ImperialAchievementSelfOuch = "ImperialAchievementSelfOuch";
    private static readonly ProtoId<ImperialAchievementPrototype> ImperialAchievementMeteorExamine = "ImperialAchievementMeteorExamine";
    private static readonly ProtoId<ImperialAchievementPrototype> ImperialAchievementDesensitized = "ImperialAchievementDesensitized";
    private static readonly ProtoId<ImperialAchievementPrototype> ImperialAchievementSpeedRound = "ImperialAchievementSpeedRound";

    private static readonly TimeSpan RoundEndTextDelay = TimeSpan.FromMinutes(10);

    private sealed class UserAchievements
    {
        public Dictionary<string, int> Values { get; set; } = new();
        public Dictionary<string, List<string>> Progress { get; set; } = new();
    }

    private sealed class HighScoreRecord
    {
        public string User { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public int Value { get; set; }
    }

    private sealed class GlobalAchievements
    {
        public Dictionary<string, int> Times { get; set; } = new();
        public Dictionary<string, List<HighScoreRecord>> High { get; set; } = new();
    }

    private readonly Dictionary<NetUserId, UserAchievements> _cache = new();
    private GlobalAchievements? _global;

    /// <summary>GLOB.achievements_unlocked: отчёт в конце смены.</summary>
    private readonly List<(string Winner, string Key, string Achievement)> _unlockedThisRound = new();

    /// <summary>deaths_witnessed по разуму.</summary>
    private readonly Dictionary<EntityUid, int> _deathsWitnessed = new();

    private readonly Dictionary<EntProtoId, List<ImperialAchievementPrototype>> _killMap = new();

    public override void Initialize()
    {
        base.Initialize();
        EntityManager.EntityInitialized += OnEntityInitialized;

        SubscribeNetworkEvent<ImperialAchievementsRequestEvent>(OnRequest);
        SubscribeLocalEvent<MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<RoundEndTextAppendEvent>(OnRoundEndText);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnCleanup);
        SubscribeLocalEvent<HereticAscendedEvent>(OnHereticAscended);
        SubscribeLocalEvent<ImperialAchievementMeleeComponent, MeleeHitEvent>(OnMeleeHit);
        SubscribeLocalEvent<ImperialAchievementMeteorComponent, ExaminedEvent>(OnMeteorExamined);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);

        _players.PlayerStatusChanged += OnPlayerStatusChanged;
        BuildKillMap();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        EntityManager.EntityInitialized -= OnEntityInitialized;
        _players.PlayerStatusChanged -= OnPlayerStatusChanged;
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<ImperialAchievementPrototype>())
            BuildKillMap();
    }

    private void BuildKillMap()
    {
        _killMap.Clear();
        foreach (var proto in _proto.EnumeratePrototypes<ImperialAchievementPrototype>())
        {
            foreach (var kill in proto.Kills)
            {
                if (!_killMap.TryGetValue(kill, out var list))
                    _killMap[kill] = list = new List<ImperialAchievementPrototype>();
                list.Add(proto);
            }
        }
    }

    private void OnPlayerStatusChanged(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus == SessionStatus.Disconnected)
            _cache.Remove(args.Session.UserId);
    }

    #region Хранение

    private UserAchievements GetData(NetUserId user)
    {
        if (_cache.TryGetValue(user, out var data))
            return data;

        data = new UserAchievements();
        var path = Dir / $"{user}.json";
        try
        {
            if (_resources.UserData.Exists(path))
            {
                using var reader = _resources.UserData.OpenText(path);
                data = JsonSerializer.Deserialize<UserAchievements>(reader.ReadToEnd()) ?? data;
            }
        }
        catch (Exception e)
        {
            Log.Error($"Не удалось прочитать достижения {user}: {e.Message}");
        }

        _cache[user] = data;
        return data;
    }

    private void SaveData(NetUserId user, UserAchievements data)
    {
        try
        {
            _resources.UserData.CreateDir(Dir);
            using var writer = _resources.UserData.OpenWriteText(Dir / $"{user}.json");
            writer.Write(JsonSerializer.Serialize(data));
        }
        catch (Exception e)
        {
            Log.Error($"Не удалось сохранить достижения {user}: {e.Message}");
        }
    }

    private GlobalAchievements GetGlobal()
    {
        if (_global != null)
            return _global;

        _global = new GlobalAchievements();
        try
        {
            if (_resources.UserData.Exists(GlobalPath))
            {
                using var reader = _resources.UserData.OpenText(GlobalPath);
                _global = JsonSerializer.Deserialize<GlobalAchievements>(reader.ReadToEnd()) ?? _global;
            }
        }
        catch (Exception e)
        {
            Log.Error($"Не удалось прочитать общие данные достижений: {e.Message}");
        }

        return _global;
    }

    private void SaveGlobal()
    {
        if (_global == null)
            return;

        try
        {
            _resources.UserData.CreateDir(Dir);
            using var writer = _resources.UserData.OpenWriteText(GlobalPath);
            writer.Write(JsonSerializer.Serialize(_global));
        }
        catch (Exception e)
        {
            Log.Error($"Не удалось сохранить общие данные достижений: {e.Message}");
        }
    }

    #endregion

    #region Выдача

    /// <summary>mob.client.give_award(): выдать игроку, управляющему мобом.</summary>
    public void Award(EntityUid mob, ProtoId<ImperialAchievementPrototype> id, int value = 1, string? progressEntry = null)
    {
        if (TryComp<ActorComponent>(mob, out var actor))
            Award(actor.PlayerSession, id, value, progressEntry, mob);
    }

    /// <summary>
    /// client.give_award(). Достижение открывается один раз, счёт прибавляет value,
    /// прогресс добавляет запись progressEntry.
    /// </summary>
    public void Award(ICommonSession session, ProtoId<ImperialAchievementPrototype> id, int value = 1, string? progressEntry = null, EntityUid? mob = null)
    {
        if (!_cfg.GetCVar(ICCVars.AchievementsEnabled) || !_proto.TryIndex(id, out var proto))
            return;

        var data = GetData(session.UserId);
        if (proto.Progress)
        {
            if (progressEntry == null)
                return;
            if (!data.Progress.TryGetValue(id, out var entries))
                data.Progress[id] = entries = new List<string>();
            if (entries.Contains(progressEntry))
                return;
            entries.Add(progressEntry);
            data.Values[id] = entries.Count;
            SaveData(session.UserId, data);
            UpdateHighScore(session, proto, entries.Count);
            return;
        }

        if (proto.Score)
        {
            var total = data.Values.GetValueOrDefault(id) + value;
            data.Values[id] = total;
            SaveData(session.UserId, data);
            UpdateHighScore(session, proto, total);
            return;
        }

        // /datum/award/achievement/unlock(): уже открыто — ничего не делаем.
        if (data.Values.GetValueOrDefault(id) > 0)
            return;

        data.Values[id] = 1;
        SaveData(session.UserId, data);

        var global = GetGlobal();
        global.Times[id] = global.Times.GetValueOrDefault(id) + 1;
        SaveGlobal();

        var name = Loc.GetString(proto.Name);
        var message = Loc.GetString("imperial-achievement-unlocked", ("name", name));
        _chat.ChatMessageToOne(ChatChannel.Server, message, message, EntityUid.Invalid, false, session.Channel, Color.FromHex("#4cd964"));
        RaiseNetworkEvent(new ImperialAchievementUnlockedEvent(id), session);

        var body = mob ?? session.AttachedEntity;
        var character = body != null ? Name(body.Value) : session.Name;
        _unlockedThisRound.Add((character, session.Name, name));
    }

    /// <summary>Игрок уже открыл достижение или набрал счёт.</summary>
    public bool Has(ICommonSession session, ProtoId<ImperialAchievementPrototype> id)
    {
        return GetData(session.UserId).Values.GetValueOrDefault(id) > 0;
    }

    /// <summary>Админ-команда: сбросить значение.</summary>
    public void Reset(ICommonSession session, ProtoId<ImperialAchievementPrototype> id)
    {
        var data = GetData(session.UserId);
        data.Values.Remove(id);
        data.Progress.Remove(id);
        SaveData(session.UserId, data);
    }

    /// <summary>LoadHighScores/high_scores: лучшие результаты всех игроков.</summary>
    private void UpdateHighScore(ICommonSession session, ImperialAchievementPrototype proto, int value)
    {
        if (!proto.HighScores)
            return;

        var global = GetGlobal();
        if (!global.High.TryGetValue(proto.ID, out var list))
            global.High[proto.ID] = list = new List<HighScoreRecord>();

        var user = session.UserId.ToString();
        var record = list.FirstOrDefault(r => r.User == user);
        if (record == null)
        {
            if (list.Count >= HighScoreCount && list.Min(r => r.Value) >= value)
                return;
            list.Add(record = new HighScoreRecord { User = user });
        }

        record.Name = session.Name;
        record.Value = value;
        list.Sort((a, b) => b.Value.CompareTo(a.Value));
        if (list.Count > HighScoreCount)
            list.RemoveRange(HighScoreCount, list.Count - HighScoreCount);
        SaveGlobal();
    }

    #endregion

    #region Окно

    /// <summary>Check Achievements: данные для окна.</summary>
    private void OnRequest(ImperialAchievementsRequestEvent msg, EntitySessionEventArgs args)
    {
        var data = GetData(args.SenderSession.UserId);
        var global = GetGlobal();
        var entries = new List<ImperialAchievementEntry>();
        foreach (var proto in _proto.EnumeratePrototypes<ImperialAchievementPrototype>())
        {
            var entry = new ImperialAchievementEntry
            {
                Id = proto.ID,
                Value = data.Values.GetValueOrDefault(proto.ID),
                TimesAchieved = global.Times.GetValueOrDefault(proto.ID),
            };
            if (data.Progress.TryGetValue(proto.ID, out var progress))
                entry.ProgressEntries = progress.ToList();
            if (global.High.TryGetValue(proto.ID, out var high))
                entry.HighScores = high.Select(h => new ImperialAchievementHighScore { Name = h.Name, Value = h.Value }).ToList();
            entries.Add(entry);
        }

        // most_unlocked_achievement
        var most = global.Times.Where(t => t.Value > 0).OrderByDescending(t => t.Value).Select(t => t.Key).FirstOrDefault();
        RaiseNetworkEvent(new ImperialAchievementsStateEvent(entries, most), args.SenderSession);
    }

    #endregion

    #region Триггеры

    private void OnEntityInitialized(Entity<MetaDataComponent> ent)
    {
        if (HasComp<MeteorComponent>(ent))
            EnsureComp<ImperialAchievementMeteorComponent>(ent);
        else if (HasComp<MeleeWeaponComponent>(ent) && HasComp<ItemComponent>(ent))
            EnsureComp<ImperialAchievementMeleeComponent>(ent);
    }

    /// <summary>item_attack.dm: final_force и target_mob == user.</summary>
    private void OnMeleeHit(Entity<ImperialAchievementMeleeComponent> ent, ref MeleeHitEvent args)
    {
        if (args.IsHit && args.BaseDamage.GetTotal() > 0 && args.HitEntities.Contains(args.User))
            Award(args.User, ImperialAchievementSelfOuch);
    }

    /// <summary>check_examine_award().</summary>
    private void OnMeteorExamined(Entity<ImperialAchievementMeteorComponent> ent, ref ExaminedEvent args)
    {
        if (HasComp<MobStateComponent>(args.Examiner))
            Award(args.Examiner, ImperialAchievementMeteorExamine);
    }

    private void OnMobStateChanged(MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead || args.OldMobState == MobState.Dead)
            return;

        if (MetaData(args.Target).EntityPrototype is { } proto && _killMap.TryGetValue(proto.ID, out var awards))
            OnKill(args.Target, awards);

        if (HasComp<HumanoidProfileComponent>(args.Target))
            OnHumanDeath(args.Target);
    }

    /// <summary>/datum/element/kill_achievement/on_death(): всем живым игрокам в радиусе.</summary>
    private void OnKill(EntityUid dead, List<ImperialAchievementPrototype> awards)
    {
        var coords = Transform(dead).Coordinates;
        var players = new List<EntityUid>();
        foreach (var player in _lookup.GetEntitiesInRange<ActorComponent>(coords, KillRange))
        {
            if (player.Owner != dead && _mobState.IsAlive(player))
                players.Add(player);
        }

        foreach (var award in awards)
        {
            if (award.RequireLast && AnyAlive(award.Kills, dead))
                continue;

            foreach (var player in players)
            {
                Award(player, award.ID);
            }
        }
    }

    private bool AnyAlive(List<EntProtoId> protos, EntityUid except)
    {
        var query = EntityQueryEnumerator<MobStateComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out var mob, out var meta))
        {
            if (uid != except && mob.CurrentState != MobState.Dead && meta.EntityPrototype is { } p && protos.Contains(p.ID))
                return true;
        }
        return false;
    }

    /// <summary>mind.dm: каждая увиденная смерть человека, 36 за смену — «In Flanders Fields».</summary>
    private void OnHumanDeath(EntityUid dead)
    {
        foreach (var witness in _lookup.GetEntitiesInRange<ActorComponent>(Transform(dead).Coordinates, DeathViewRange))
        {
            if (witness.Owner == dead || _mobState.IsIncapacitated(witness) || !_examine.InRangeUnOccluded(witness, dead, DeathViewRange))
                continue;
            if (!_mind.TryGetMind(witness, out var mindId, out _))
                continue;

            var count = _deathsWitnessed.GetValueOrDefault(mindId) + 1;
            _deathsWitnessed[mindId] = count;
            if (count >= DesensitizedDeaths)
                Award(witness, ImperialAchievementDesensitized);
        }
    }

    private void OnHereticAscended(HereticAscendedEvent ev)
    {
        if (!TryComp<HereticComponent>(ev.Heretic, out var heretic))
            return;

        ProtoId<ImperialAchievementPrototype>? id = heretic.CurrentPath switch
        {
            HereticPath.Ash => "ImperialAchievementAshAscension",
            HereticPath.Flesh => "ImperialAchievementFleshAscension",
            HereticPath.Rust => "ImperialAchievementRustAscension",
            HereticPath.Void => "ImperialAchievementVoidAscension",
            HereticPath.Blade => "ImperialAchievementBladeAscension",
            HereticPath.Cosmos => "ImperialAchievementCosmicAscension",
            HereticPath.Lock => "ImperialAchievementLockAscension",
            HereticPath.Moon => "ImperialAchievementMoonAscension",
            _ => null,
        };
        if (id != null)
            Award(ev.Heretic, id.Value);
    }

    #endregion

    #region Конец смены

    private void OnRoundEndText(RoundEndTextAppendEvent ev)
    {
        // declare_completion(): смена короче 10 минут — «Long shift» всем в игре.
        if (_ticker.RoundDuration() <= RoundEndTextDelay)
        {
            foreach (var session in _players.Sessions)
            {
                if (session.Status == SessionStatus.InGame)
                    Award(session, ImperialAchievementSpeedRound);
            }
        }

        if (_unlockedThisRound.Count == 0)
            return;

        // /datum/controller/subsystem/ticker/proc/achievement_report()
        ev.AddLine(Loc.GetString("imperial-achievement-report-header"));
        foreach (var (winner, key, achievement) in _unlockedThisRound)
        {
            ev.AddLine(Loc.GetString("imperial-achievement-report-line", ("winner", winner), ("key", key), ("name", achievement)));
        }
        ev.AddLine(string.Empty);
    }

    private void OnCleanup(RoundRestartCleanupEvent ev)
    {
        _unlockedThisRound.Clear();
        _deathsWitnessed.Clear();
    }

    #endregion
}
