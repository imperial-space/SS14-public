using System.Linq;
using System.Numerics;
using Content.Server.AlertLevel;
using Content.Server.Chat.Systems;
using Content.Server.Explosion.EntitySystems;
using Content.Server.GameTicking;
using Content.Server.Imperial.Cargo;
using Content.Server.Imperial.StationTraits;
using Content.Server.StationEvents.Components;
using Content.Server.StationEvents.Events;
using Content.Server.SurveillanceCamera;
using Content.Server.VendingMachines;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.Camera;
using Content.Shared.Chat;
using Content.Shared.Destructible.Thresholds;
using Content.Shared.Emp;
using Content.Shared.Examine;
using Content.Shared.GameTicking.Components;
using Content.Shared.Gravity;
using Content.Shared.Humanoid;
using Content.Shared.Imperial.Power.Components;
using Content.Shared.Imperial.TgEvents;
using Content.Shared.Imperial.Vending;
using Content.Shared.Interaction;
using Content.Shared.Light.Components;
using Content.Shared.Lock;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Parallax;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.Radiation.Components;
using Content.Shared.Radio.Components;
using Content.Shared.Station.Components;
using Content.Shared.Store;
using Content.Shared.Stunnable;
using Content.Shared.SurveillanceCamera.Components;
using Content.Shared.Tools.Systems;
using Content.Shared.UserInterface;
using Content.Shared.VendingMachines;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.Audio;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.Imperial.TgEvents;

#region Компоненты правил

/// <summary>earthquake: «хасмическое» землетрясение — только на планетарных станциях.</summary>
[RegisterComponent]
public sealed partial class ImperialEarthquakeRuleComponent : Component
{
    [DataField] public SoundSpecifier Rumble = new SoundCollectionSpecifier("ImperialEarthRumbleDistant");
    [DataField] public SoundSpecifier FinalRumble = new SoundPathSpecifier("/Audio/Imperial/TgEvents/earth_rumble.ogg");
    [DataField] public SoundSpecifier Creak = new SoundPathSpecifier("/Audio/Imperial/TgEvents/metal_creak.ogg");
    [DataField] public SoundSpecifier FarExplosion = new SoundPathSpecifier("/Audio/Effects/explosionfar.ogg");

    public EntityUid? Grid;
    public Vector2i Epicenter;
    public HashSet<Vector2i> Fault = new();
    public TimeSpan StartedAt;
    public TimeSpan NextRumble;
    public bool KnockedDown;

    [DataField]
    public TimeSpan RumbleDelay = TimeSpan.FromSeconds(20);

    [DataField]
    public TimeSpan ActiveTickDelay = TimeSpan.FromSeconds(4);

    [DataField]
    public TimeSpan ActiveTickTime = TimeSpan.FromSeconds(7);

    [DataField]
    public TimeSpan ActiveTickDuration = TimeSpan.FromSeconds(5);

    [DataField]
    public float StartedChance = 0.25f;

    [DataField]
    public float ActiveTickSlope = 6f;

    [DataField]
    public float ActiveTickMaxTileIntensity = 40f;
}

/// <summary>fake_virus: ипохондрия у 1–3 членов экипажа, ещё 1–5 просто кашляют.</summary>
[RegisterComponent]
public sealed partial class ImperialFakeVirusRuleComponent : Component
{
    [DataField]
    public TimeSpan StartedDelay = TimeSpan.FromMinutes(3);
}

/// <summary>status_effect/fake_virus: три минуты ложных симптомов.</summary>
[RegisterComponent]
public sealed partial class ImperialFakeVirusComponent : Component
{
    public TimeSpan Until;
    public TimeSpan StartedAt;
    public TimeSpan NextTick;

    [DataField]
    public TimeSpan TickDelay = TimeSpan.FromSeconds(0.2);

    [DataField]
    public float UpdateChance = 0.01f;

    [DataField]
    public float UpdateChance2 = 0.02f;

    [DataField]
    public float UpdateChance3 = 0.03f;
}

/// <summary>market_crash: цены в торгоматах растут как 5.5·ln(t+1).</summary>
[RegisterComponent]
public sealed partial class ImperialMarketCrashRuleComponent : Component
{
    public TimeSpan StartedAt;
    public TimeSpan NextUpdate;

    [DataField]
    public TimeSpan UpdateDelay = TimeSpan.FromSeconds(10);
}

/// <summary>nightshift: ~22 минуты приглушённого света; при красном коде и выше отключается.</summary>
[RegisterComponent]
public sealed partial class ImperialNightShiftRuleComponent : Component
{
    [DataField] public float Dim = 0.5f;
    public Dictionary<EntityUid, float> Original = new();
    public bool Suspended;
    public TimeSpan NextUpdate;

    [DataField]
    public TimeSpan UpdateDelay = TimeSpan.FromSeconds(5);
}

/// <summary>processor_overload: ЭМИ по телекоммуникационным серверам, 10% из них взрываются.</summary>
[RegisterComponent]
public sealed partial class ImperialProcessorOverloadRuleComponent : Component
{
    [DataField]
    public TimeSpan StartedDuration = TimeSpan.FromSeconds(60);

    [DataField]
    public float StartedChance = 0.8f;

    [DataField]
    public float StartedChance2 = 0.1f;

    [DataField]
    public float StartedTotalIntensity = 40f;

    [DataField]
    public float StartedSlope = 5f;

    [DataField]
    public float StartedMaxTileIntensity = 10f;

    [DataField]
    public float StartedRange = 0.5f;

    [DataField]
    public float StartedEnergyConsumption = 100000f;
}

/// <summary>radiation_leak: машина фонит радиацией, пока инженер не починит её нужным инструментом.</summary>
[RegisterComponent]
public sealed partial class ImperialRadiationLeakRuleComponent : Component
{
    public EntityUid? Machine;

    [DataField]
    public TimeSpan SmokeDelay = TimeSpan.FromSeconds(100);

    [DataField]
    public float StartedIntensity = 3f;
}

/// <summary>Утечка на машине: какие инструменты помогут.</summary>
[RegisterComponent]
public sealed partial class ImperialRadiationLeakComponent : Component
{
    public EntityUid Rule;
    public List<string> Qualities = new();
    public List<string> Methods = new();
    public bool AddedSource;
    public TimeSpan NextSmoke;

    [DataField]
    public float InteractUsingDoAfterDelay = 30f;
}

/// <summary>camera_failure: отключает случайные камеры (каждая следующая — в 2.5 раза реже).</summary>
[RegisterComponent]
public sealed partial class ImperialCameraFailureRuleComponent : Component;

/// <summary>brand_intelligence: торговый вирус расползается по торгоматам, пока не обезврежен «нулевой пациент».</summary>
[RegisterComponent]
public sealed partial class ImperialBrandIntelligenceRuleComponent : Component
{
    [DataField] public EntProtoId Mimic = "MobMimic";
    public EntityUid? Origin;
    public List<EntityUid> Clean = new();
    public List<EntityUid> Infected = new();
    public TimeSpan NextSpread;
    public TimeSpan NextSpeech;
    public TimeSpan NextShot;

    [DataField]
    public TimeSpan SpreadDelay = TimeSpan.FromSeconds(4);

    [DataField]
    public TimeSpan SpeechDelay = TimeSpan.FromSeconds(8);

    [DataField]
    public TimeSpan ShotDelay = TimeSpan.FromSeconds(3);

    [DataField]
    public float ActiveTickChance = 0.5f;

    [DataField]
    public float ActiveTickChance2 = 0.15f;
}

[RegisterComponent]
public sealed partial class ImperialBrandInfectedComponent : Component
{
    public bool DenyUse;
}

/// <summary>supermatter_surge: кристалл класса 1–4 сильнее излучает и чаще срывается.</summary>
[RegisterComponent]
public sealed partial class ImperialSupermatterSurgeRuleComponent : Component
{
    [DataField] public SoundSpecifier Alert = new SoundPathSpecifier("/Audio/Imperial/TgEvents/engine_alert3.ogg");
    public int Class;
    public List<EntityUid> Crystals = new();
}

/// <summary>gravity_generator_blackout: генераторы гравитации отключаются.</summary>
[RegisterComponent]
public sealed partial class ImperialGravityBlackoutRuleComponent : Component
{
    [DataField]
    public float StartedChance = 0.33f;
}

/// <summary>stray_cargo: бродячая грузовая капсула падает на станцию.</summary>
[RegisterComponent]
public sealed partial class ImperialStrayCargoRuleComponent : Component
{
    /// <summary>stray_cargo/syndicate: ящик с товарами аплинка на ~30 ТК.</summary>
    [DataField] public bool Syndicate;
    [DataField] public int SyndicateBudget = 30;
    [DataField] public EntProtoId SyndicateCrate = "CrateSyndicate";
    public EntityCoordinates? Target;
    public string? Area;

    [DataField]
    public float AddedChance = 0.75f;
}

/// <summary>aurora_caelus: зелёно-голубое сияние за иллюминаторами.</summary>
[RegisterComponent]
public sealed partial class ImperialAuroraRuleComponent : Component
{
    [DataField] public SoundSpecifier Music = new SoundPathSpecifier("/Audio/Imperial/TgEvents/aurora_caelus.ogg", AudioParams.Default.WithVolume(-6f));
    [DataField] public Color From = Color.FromHex("#A2FF80");
    [DataField] public Color To = Color.FromHex("#A2FFEE");
    /// <summary>Фиолетовые верхушки сияния — оттенок, в который временами уходит свет у окон.</summary>
    [DataField] public Color Tip = Color.FromHex("#9E6BFF");
    [DataField] public EntProtoId Light = "ImperialAuroraLight";
    [DataField] public int MaxLights = 400;
    public List<EntityUid> Lights = new();
    /// <summary>Фоны космоса от тусклого к яркому: сияние разгорается и угасает по ним ступенями.</summary>
    [DataField] public List<string> Stages = new() { "ImperialAurora25", "ImperialAurora50", "ImperialAurora75", "ImperialAurora" };
    public Dictionary<EntityUid, string> OriginalParallax = new();
    public int Stage = -1;
    public bool EndAnnounced;
    public TimeSpan StartedAt;
    public TimeSpan NextUpdate;

    [DataField]
    public TimeSpan UpdateDelay = TimeSpan.FromSeconds(0.25);
}

#endregion

/// <summary>Общие помощники событий TG: станции, игроки, объявления.</summary>
public sealed class ImperialTgEventsHelper : EntitySystem
{
    [Dependency] private readonly IPlayerManager _players = default!;
    [Dependency] private readonly ChatSystem _chat = default!;
    [Dependency] private readonly AudioSystem _audio = default!;
    [Dependency] private readonly ImperialStationPlacesSystem _places = default!;

    public void Announce(string loc, string senderLoc, SoundSpecifier? sound = null, params (string, object)[] args)
    {
        _chat.DispatchGlobalAnnouncement(Loc.GetString(loc, args), Loc.GetString(senderLoc), sound == null, sound, Color.Gold);
    }

    public bool OnStation(EntityUid uid) => _places.OnStation(uid);

    public string Place(EntityUid uid) => _places.NearestBeacon(uid) ?? Loc.GetString("imperial-tg-event-unknown-area");

    public IEnumerable<ICommonSession> StationPlayers()
    {
        foreach (var session in _players.Sessions)
        {
            if (session.Status == SessionStatus.InGame && session.AttachedEntity is { Valid: true } entity && OnStation(entity))
                yield return session;
        }
    }

    public void PlayToStation(SoundSpecifier sound)
    {
        foreach (var session in StationPlayers())
            _audio.PlayGlobal(sound, session);
    }
}

#region Землетрясение

public sealed class ImperialEarthquakeRule : StationEventSystem<ImperialEarthquakeRuleComponent>
{
    [Dependency] private readonly ImperialTgEventsHelper _helper = default!;
    [Dependency] private readonly SharedCameraRecoilSystem _recoil = default!;
    [Dependency] private readonly SharedStunSystem _stun = default!;
    [Dependency] private readonly ExplosionSystem _explosion = default!;
    [Dependency] private readonly MapSystem _map = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly AudioSystem _audio = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;

    private static readonly TimeSpan Duration = TimeSpan.FromSeconds(50);

    protected override void Started(EntityUid uid, ImperialEarthquakeRuleComponent comp, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        base.Started(uid, comp, gameRule, args);

        // EVENT_PLANETARY_ONLY: станция должна стоять на планете (у карты есть атмосфера).
        if (!TryFindRandomTile(out var tile, out _, out var grid, out _) ||
            Transform(grid).MapUid is not { } map || !HasComp<Content.Shared.Atmos.Components.MapAtmosphereComponent>(map) ||
            Comp<Content.Shared.Atmos.Components.MapAtmosphereComponent>(map).Space)
        {
            ForceEndSelf(uid, gameRule);
            return;
        }

        comp.Grid = grid;
        comp.Epicenter = tile;
        comp.StartedAt = Timing.CurTime;

        // Разлом: прямоугольник между двумя точками, оставляем клетки не дальше 2 от ломаной.
        var high = tile + new Vector2i(RobustRandom.Next(4, 11), RobustRandom.Next(4, 9));
        var low = tile - new Vector2i(RobustRandom.Next(4, 11), RobustRandom.Next(4, 9));
        var points = new List<Vector2> { high, low, Mid(high, tile), Mid(low, tile) };
        points.Add(Mid(points[0], points[2]));
        points.Add(Mid(points[1], points[3]));
        points.Add(Mid(points[2], tile));
        points.Add(Mid(points[3], tile));
        for (var x = low.X; x <= high.X; x++)
        for (var y = low.Y; y <= high.Y; y++)
        {
            var p = new Vector2(x, y);
            var nearest = Math.Max(Math.Abs(x - tile.X), Math.Abs(y - tile.Y));
            foreach (var point in points)
                nearest = Math.Min(nearest, (int) MathF.Max(MathF.Abs(p.X - point.X), MathF.Abs(p.Y - point.Y)));
            if (nearest <= 2)
                comp.Fault.Add(new Vector2i(x, y));
        }

        // announce_chance = 25.
        if (RobustRandom.Prob(comp.StartedChance))
            _helper.Announce("imperial-tg-earthquake-announce", "imperial-tg-earthquake-sender");
    }

    private static Vector2 Mid(Vector2 a, Vector2 b) => new(MathF.Round((a.X + b.X) / 2), MathF.Round((a.Y + b.Y) / 2));

    protected override void ActiveTick(EntityUid uid, ImperialEarthquakeRuleComponent comp, GameRuleComponent gameRule, float frameTime)
    {
        if (comp.Grid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return;

        var now = Timing.CurTime;
        var elapsed = now - comp.StartedAt;

        if (now >= comp.NextRumble)
        {
            comp.NextRumble = now + comp.RumbleDelay;
            foreach (var session in _helper.StationPlayers())
            {
                if (session.AttachedEntity is { } ent)
                    _recoil.KickCamera(ent, RobustRandom.NextVector2() * 0.6f);
                _audio.PlayGlobal(comp.Rumble, session);
            }
        }

        // end_when - 2: земля под разломом сбивает с ног.
        if (!comp.KnockedDown && elapsed >= Duration - comp.ActiveTickDelay)
        {
            comp.KnockedDown = true;
            foreach (var cell in comp.Fault)
            {
                foreach (var mob in _lookup.GetLocalEntitiesIntersecting(gridUid, cell))
                {
                    if (!HasComp<MobStateComponent>(mob))
                        continue;
                    _stun.TryKnockdown(mob, comp.ActiveTickTime);
                    _stun.TryUpdateParalyzeDuration(mob, comp.ActiveTickDuration);
                    _popup.PopupEntity(Loc.GetString("imperial-tg-earthquake-knockdown"), mob, mob, PopupType.LargeCaution);
                }
            }
            _audio.PlayPvs(comp.Creak, new EntityCoordinates(gridUid, comp.Epicenter));
        }

        if (elapsed < Duration)
            return;

        // end(): разлом «взрывается» — всё в зоне ведёт себя как при бомбёжке, вокруг безопасно.
        var center = _map.GridTileToWorld(gridUid, grid, comp.Epicenter);
        var size = Math.Max(comp.Fault.Count, 1);
        _explosion.QueueExplosion(center, "Default", size * 40f, comp.ActiveTickSlope, comp.ActiveTickMaxTileIntensity, null, canCreateVacuum: false);
        _audio.PlayPvs(comp.FinalRumble, new EntityCoordinates(gridUid, comp.Epicenter));
        foreach (var session in _helper.StationPlayers())
        {
            if (session.AttachedEntity is { } ent)
                _recoil.KickCamera(ent, RobustRandom.NextVector2() * 1.5f);
            _audio.PlayGlobal(comp.FarExplosion, session);
        }

        ForceEndSelf(uid, gameRule);
    }
}

#endregion

#region Фальшивый вирус

public sealed class ImperialFakeVirusRule : StationEventSystem<ImperialFakeVirusRuleComponent>
{
    [Dependency] private readonly ChatSystem _chat = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;

    private readonly List<(TimeSpan At, EntityUid Who)> _coughs = new();

    private const float UpdateChance = 0.25f;
    private const float UpdateChance2 = 0.5f;

    protected override void Started(EntityUid uid, ImperialFakeVirusRuleComponent comp, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        base.Started(uid, comp, gameRule, args);

        var victims = new List<EntityUid>();
        var query = EntityQueryEnumerator<HumanoidProfileComponent, MindContainerComponent>();
        while (query.MoveNext(out var ent, out _, out var mind))
        {
            if (mind.HasMind && _mobState.IsAlive(ent) && !HasComp<ImperialFakeVirusComponent>(ent))
                victims.Add(ent);
        }
        RobustRandom.Shuffle(victims);

        var now = Timing.CurTime;
        var sick = RobustRandom.Next(1, Math.Min(3, victims.Count) + 1);
        foreach (var victim in victims.Take(Math.Min(sick, victims.Count)).ToList())
        {
            var effect = EnsureComp<ImperialFakeVirusComponent>(victim);
            effect.StartedAt = now;
            effect.Until = now + comp.StartedDelay;
            victims.Remove(victim);
        }

        if (victims.Count == 0)
            return;
        var coughers = RobustRandom.Next(1, Math.Min(5, victims.Count) + 1);
        foreach (var victim in victims.Take(coughers))
            _coughs.Add((now + TimeSpan.FromSeconds(RobustRandom.NextFloat(3f, 15f)), victim));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = Timing.CurTime;

        for (var i = _coughs.Count - 1; i >= 0; i--)
        {
            var (at, who) = _coughs[i];
            if (now < at)
                continue;
            _coughs.RemoveAt(i);
            if (TerminatingOrDeleted(who) || !_mobState.IsAlive(who))
                continue;
            if (RobustRandom.Prob(UpdateChance))
                _popup.PopupEntity(Loc.GetString("imperial-tg-fake-virus-head"), who, who, PopupType.SmallCaution);
            else
                _chat.TryEmoteWithChat(who, RobustRandom.Prob(UpdateChance2) ? "Cough" : "Sniff", ignoreActionBlocker: true);
        }

        var sick = EntityQueryEnumerator<ImperialFakeVirusComponent>();
        while (sick.MoveNext(out var uid, out var virus))
        {
            if (now >= virus.Until || !_mobState.IsAlive(uid))
            {
                RemCompDeferred<ImperialFakeVirusComponent>(uid);
                continue;
            }
            if (now < virus.NextTick)
                continue;
            virus.NextTick = now + virus.TickDelay;

            // msg_stage: первая минута — 1%, вторая — 2%, дальше 3% и кашель с чиханием.
            var stage = (now - virus.StartedAt).TotalSeconds;
            if (stage < 60)
            {
                if (RobustRandom.Prob(virus.UpdateChance))
                    _popup.PopupEntity(Loc.GetString($"imperial-tg-fake-virus-mild-{RobustRandom.Next(1, 7)}"), uid, uid, PopupType.SmallCaution);
            }
            else if (stage < 120)
            {
                if (RobustRandom.Prob(virus.UpdateChance2))
                    _popup.PopupEntity(Loc.GetString($"imperial-tg-fake-virus-medium-{RobustRandom.Next(1, 6)}"), uid, uid, PopupType.MediumCaution);
            }
            else if (RobustRandom.Prob(virus.UpdateChance3))
            {
                if (RobustRandom.Prob(0.5f))
                    _popup.PopupEntity(Loc.GetString($"imperial-tg-fake-virus-severe-{RobustRandom.Next(1, 4)}"), uid, uid, PopupType.LargeCaution);
                else
                    _chat.TryEmoteWithChat(uid, RobustRandom.Prob(0.4f) ? "Cough" : "Sneeze", ignoreActionBlocker: true);
            }
        }
    }
}

#endregion

#region Обвал рынка

public sealed class ImperialMarketCrashRule : StationEventSystem<ImperialMarketCrashRuleComponent>
{
    [Dependency] private readonly ImperialTgEventsHelper _helper = default!;

    protected override void Started(EntityUid uid, ImperialMarketCrashRuleComponent comp, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        base.Started(uid, comp, gameRule, args);
        comp.StartedAt = Timing.CurTime;
        _helper.Announce("imperial-tg-market-crash-start", "imperial-tg-market-crash-sender", null,
            ("reason", Loc.GetString($"imperial-tg-market-crash-reason-{RobustRandom.Next(1, 10)}")));
    }

    protected override void ActiveTick(EntityUid uid, ImperialMarketCrashRuleComponent comp, GameRuleComponent gameRule, float frameTime)
    {
        if (Timing.CurTime < comp.NextUpdate)
            return;
        comp.NextUpdate = Timing.CurTime + comp.UpdateDelay;

        // inflation_value = 5.5 * log(activeFor + 1), activeFor — в двухсекундных тиках.
        var ticks = (Timing.CurTime - comp.StartedAt).TotalSeconds / 2;
        SetInflation((float) Math.Max(1, 5.5 * Math.Log(ticks + 1)));
    }

    protected override void Ended(EntityUid uid, ImperialMarketCrashRuleComponent comp, GameRuleComponent gameRule, GameRuleEndedEvent args)
    {
        base.Ended(uid, comp, gameRule, args);
        SetInflation(1f);
        _helper.Announce("imperial-tg-market-crash-end", "imperial-tg-market-crash-sender");
    }

    private void SetInflation(float value)
    {
        var query = EntityQueryEnumerator<ImperialVendingComponent>();
        while (query.MoveNext(out var vendor, out var comp))
        {
            if (Math.Abs(comp.Inflation - value) < 0.01f)
                continue;
            comp.Inflation = value;
            Dirty(vendor, comp);
        }
    }
}

#endregion

#region Ночная смена

public sealed class ImperialNightShiftRule : StationEventSystem<ImperialNightShiftRuleComponent>
{
    private static readonly HashSet<string> EmergencyLevels = new() { "red", "violet", "yellow", "gamma", "delta", "epsilon" };

    [Dependency] private readonly ImperialTgEventsHelper _helper = default!;
    [Dependency] private readonly SharedPointLightSystem _lights = default!;
    [Dependency] private readonly AlertLevelSystem _alert = default!;

    protected override void Started(EntityUid uid, ImperialNightShiftRuleComponent comp, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        base.Started(uid, comp, gameRule, args);
        _helper.Announce("imperial-tg-nightshift-start", "imperial-tg-nightshift-sender");
    }

    protected override void ActiveTick(EntityUid uid, ImperialNightShiftRuleComponent comp, GameRuleComponent gameRule, float frameTime)
    {
        if (Timing.CurTime < comp.NextUpdate)
            return;
        comp.NextUpdate = Timing.CurTime + comp.UpdateDelay;

        var emergency = Emergency();
        if (emergency != comp.Suspended)
        {
            comp.Suspended = emergency;
            _helper.Announce(emergency ? "imperial-tg-nightshift-suspended" : "imperial-tg-nightshift-resumed", "imperial-tg-nightshift-sender");
            if (emergency)
                Restore(comp);
        }

        if (comp.Suspended)
            return;

        // update_machines: свет, включённый после начала смены, тоже приглушается.
        var query = EntityQueryEnumerator<PoweredLightComponent, PointLightComponent>();
        while (query.MoveNext(out var light, out _, out var point))
        {
            if (!_helper.OnStation(light))
                continue;
            if (comp.Original.TryGetValue(light, out var original) && Math.Abs(point.Energy - original * comp.Dim) < 0.01f)
                continue;
            if (!comp.Original.ContainsKey(light) || point.Energy > original * comp.Dim + 0.01f)
                comp.Original[light] = point.Energy;
            _lights.SetEnergy(light, comp.Original[light] * comp.Dim, point);
        }
    }

    protected override void Ended(EntityUid uid, ImperialNightShiftRuleComponent comp, GameRuleComponent gameRule, GameRuleEndedEvent args)
    {
        base.Ended(uid, comp, gameRule, args);
        Restore(comp);
        _helper.Announce("imperial-tg-nightshift-end", "imperial-tg-nightshift-sender");
    }

    private void Restore(ImperialNightShiftRuleComponent comp)
    {
        foreach (var (light, energy) in comp.Original)
        {
            if (!TerminatingOrDeleted(light) && TryComp<PointLightComponent>(light, out var point))
                _lights.SetEnergy(light, energy, point);
        }
        comp.Original.Clear();
    }

    private bool Emergency()
    {
        var query = EntityQueryEnumerator<StationDataComponent>();
        while (query.MoveNext(out var station, out _))
        {
            if (EmergencyLevels.Contains(_alert.GetLevel(station)))
                return true;
        }
        return false;
    }
}

#endregion

#region Перегрузка процессоров

public sealed class ImperialProcessorOverloadRule : StationEventSystem<ImperialProcessorOverloadRuleComponent>
{
    [Dependency] private readonly ImperialTgEventsHelper _helper = default!;
    [Dependency] private readonly SharedEmpSystem _emp = default!;
    [Dependency] private readonly ExplosionSystem _explosion = default!;

    protected override void Started(EntityUid uid, ImperialProcessorOverloadRuleComponent comp, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        base.Started(uid, comp, gameRule, args);

        if (RobustRandom.Prob(comp.StartedChance))
            _helper.Announce($"imperial-tg-processor-overload-{RobustRandom.Next(1, 7)}", "imperial-tg-anomaly-sender");

        var servers = new List<EntityUid>();
        var query = EntityQueryEnumerator<TelecomServerComponent>();
        while (query.MoveNext(out var server, out _))
        {
            if (_helper.OnStation(server))
                servers.Add(server);
        }

        foreach (var server in servers)
        {
            if (RobustRandom.Prob(comp.StartedChance2))
            {
                _explosion.QueueExplosion(server, "Default", comp.StartedTotalIntensity, comp.StartedSlope, comp.StartedMaxTileIntensity, canCreateVacuum: false);
                continue;
            }
            _emp.EmpPulse(Transform(server).Coordinates, comp.StartedRange, comp.StartedEnergyConsumption, comp.StartedDuration);
        }
    }
}

#endregion

#region Утечка радиации

public sealed class ImperialRadiationLeakRule : StationEventSystem<ImperialRadiationLeakRuleComponent>
{
    private static readonly (string Quality, string Method)[] Fixes =
    {
        ("Anchoring", "imperial-tg-radleak-fix-valves"),
        ("Anchoring", "imperial-tg-radleak-fix-bolts"),
        ("Prying", "imperial-tg-radleak-fix-panel"),
        ("Screwing", "imperial-tg-radleak-fix-screws"),
        ("Pulsing", "imperial-tg-radleak-fix-wiring"),
        ("Welding", "imperial-tg-radleak-fix-weld"),
        ("Cutting", "imperial-tg-radleak-fix-cut"),
    };

    [Dependency] private readonly ImperialTgEventsHelper _helper = default!;
    [Dependency] private readonly SharedToolSystem _tool = default!;
    [Dependency] private readonly Content.Shared.Radiation.Systems.SharedRadiationSystem _radiation = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;

    private static readonly EntProtoId ImperialRadiationLeakSmoke = "ImperialRadiationLeakSmoke";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ImperialRadiationLeakComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<ImperialRadiationLeakComponent, ImperialRadiationLeakFixDoAfterEvent>(OnFixed);
        SubscribeLocalEvent<ImperialRadiationLeakComponent, ExaminedEvent>(OnExamined);
    }

    protected override void Started(EntityUid uid, ImperialRadiationLeakRuleComponent comp, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        base.Started(uid, comp, gameRule, args);

        // setup(): работающая плотная машина на станции.
        var candidates = new List<EntityUid>();
        var query = EntityQueryEnumerator<Content.Server.Power.Components.ApcPowerReceiverComponent, TransformComponent>();
        while (query.MoveNext(out var machine, out var power, out var xform))
        {
            if (!xform.Anchored || !power.Powered || HasComp<RadiationSourceComponent>(machine) || !_helper.OnStation(machine))
                continue;
            if (!TryComp<Robust.Shared.Physics.Components.PhysicsComponent>(machine, out var body) || !body.Hard)
                continue;
            candidates.Add(machine);
        }

        if (candidates.Count == 0)
        {
            ForceEndSelf(uid, gameRule);
            return;
        }

        var target = RobustRandom.Pick(candidates);
        comp.Machine = target;

        var leak = EnsureComp<ImperialRadiationLeakComponent>(target);
        leak.Rule = uid;
        var fixes = Fixes.ToList();
        RobustRandom.Shuffle(fixes);
        foreach (var (quality, method) in fixes.Take(RobustRandom.Next(1, 4)))
        {
            if (!leak.Qualities.Contains(quality))
                leak.Qualities.Add(quality);
            leak.Methods.Add(Loc.GetString(method));
        }

        if (!HasComp<RadiationSourceComponent>(target))
        {
            AddComp<RadiationSourceComponent>(target);
            _radiation.SetIntensity(target, comp.StartedIntensity);
            leak.AddedSource = true;
        }

        Smoke(target);
        _popup.PopupEntity(Loc.GetString("imperial-tg-radleak-start", ("machine", target)), target, PopupType.LargeCaution);
        _helper.Announce("imperial-tg-radleak-announce", "imperial-tg-engineering-sender", null, ("area", _helper.Place(target)));
    }

    protected override void ActiveTick(EntityUid uid, ImperialRadiationLeakRuleComponent comp, GameRuleComponent gameRule, float frameTime)
    {
        if (comp.Machine is not { } machine || !TryComp<ImperialRadiationLeakComponent>(machine, out var leak))
            return;
        if (Timing.CurTime < leak.NextSmoke)
            return;
        leak.NextSmoke = Timing.CurTime + comp.SmokeDelay;
        Smoke(machine);
    }

    protected override void Ended(EntityUid uid, ImperialRadiationLeakRuleComponent comp, GameRuleComponent gameRule, GameRuleEndedEvent args)
    {
        base.Ended(uid, comp, gameRule, args);
        if (comp.Machine is not { } machine || TerminatingOrDeleted(machine) || !TryComp<ImperialRadiationLeakComponent>(machine, out var leak))
            return;

        _popup.PopupEntity(Loc.GetString("imperial-tg-radleak-end", ("machine", machine)), machine, PopupType.Medium);
        if (leak.AddedSource)
            RemComp<RadiationSourceComponent>(machine);
        RemComp<ImperialRadiationLeakComponent>(machine);
    }

    private void Smoke(EntityUid machine)
    {
        Spawn(ImperialRadiationLeakSmoke, Transform(machine).Coordinates);
    }

    private void OnExamined(Entity<ImperialRadiationLeakComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("imperial-tg-radleak-examine", ("methods", string.Join(Loc.GetString("imperial-tg-radleak-or"), ent.Comp.Methods))));
    }

    private void OnInteractUsing(Entity<ImperialRadiationLeakComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        foreach (var quality in ent.Comp.Qualities)
        {
            if (!_tool.HasQuality(args.Used, quality))
                continue;

            args.Handled = true;
            _popup.PopupEntity(Loc.GetString("imperial-tg-radleak-fixing"), ent, args.User);
            _tool.UseTool(args.Used, args.User, ent, ent.Comp.InteractUsingDoAfterDelay, new[] { quality }, new ImperialRadiationLeakFixDoAfterEvent(),
                fuel: quality == "Welding" ? 2f : 0f);
            return;
        }
    }

    private void OnFixed(Entity<ImperialRadiationLeakComponent> ent, ref ImperialRadiationLeakFixDoAfterEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;

        if (args.Cancelled)
        {
            _popup.PopupEntity(Loc.GetString("imperial-tg-radleak-interrupted"), ent, args.User);
            return;
        }

        _popup.PopupEntity(Loc.GetString("imperial-tg-radleak-fixed"), ent, args.User);
        if (TryComp<GameRuleComponent>(ent.Comp.Rule, out var rule))
            ForceEndSelf(ent.Comp.Rule, rule);
    }
}

#endregion

#region Сбой камер

public sealed class ImperialCameraFailureRule : StationEventSystem<ImperialCameraFailureRuleComponent>
{
    [Dependency] private readonly ImperialTgEventsHelper _helper = default!;
    [Dependency] private readonly SurveillanceCameraSystem _camera = default!;

    protected override void Started(EntityUid uid, ImperialCameraFailureRuleComponent comp, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        base.Started(uid, comp, gameRule, args);

        var cameras = new List<EntityUid>();
        var query = EntityQueryEnumerator<SurveillanceCameraComponent>();
        while (query.MoveNext(out var camera, out var cameraComp))
        {
            if (cameraComp.Active && _helper.OnStation(camera))
                cameras.Add(camera);
        }

        // while(prob(100 / iterations)): первая камера всегда, каждая следующая в 2.5 раза реже.
        var iterations = 1f;
        while (cameras.Count > 0 && RobustRandom.Prob(Math.Min(1f, 1f / iterations)))
        {
            var camera = RobustRandom.PickAndTake(cameras);
            _camera.SetActive(camera, false);
            iterations *= 2.5f;
        }
    }
}

#endregion

#region Бренд-интеллект

public sealed class ImperialBrandIntelligenceRule : StationEventSystem<ImperialBrandIntelligenceRuleComponent>
{
    [Dependency] private readonly ImperialTgEventsHelper _helper = default!;
    [Dependency] private readonly VendingMachineSystem _vending = default!;
    [Dependency] private readonly ChatSystem _chat = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ImperialBrandInfectedComponent, ActivatableUIOpenAttemptEvent>(OnUseAttempt);
    }

    protected override void Started(EntityUid uid, ImperialBrandIntelligenceRuleComponent comp, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        base.Started(uid, comp, gameRule, args);

        var query = EntityQueryEnumerator<VendingMachineComponent>();
        while (query.MoveNext(out var vendor, out _))
        {
            if (_helper.OnStation(vendor) && Transform(vendor).Anchored)
                comp.Clean.Add(vendor);
        }

        if (comp.Clean.Count == 0)
        {
            ForceEndSelf(uid, gameRule);
            return;
        }

        var origin = RobustRandom.PickAndTake(comp.Clean);
        comp.Origin = origin;
        comp.Infected.Add(origin);
        EnsureComp<ImperialBrandInfectedComponent>(origin);
        _helper.Announce("imperial-tg-brand-announce", "imperial-tg-brand-sender", null, ("vendor", Name(origin)));
    }

    protected override void ActiveTick(EntityUid uid, ImperialBrandIntelligenceRuleComponent comp, GameRuleComponent gameRule, float frameTime)
    {
        var now = Timing.CurTime;

        // Нулевой пациент уничтожен или обесточен — вирус побеждён.
        if (comp.Origin is not { } origin || TerminatingOrDeleted(origin) ||
            TryComp<Content.Server.Power.Components.ApcPowerReceiverComponent>(origin, out var power) && !power.Powered)
        {
            if (comp.Origin is { } o && !TerminatingOrDeleted(o))
                _chat.TrySendInGameICMessage(o, Loc.GetString("imperial-tg-brand-vanquished"), InGameICChatType.Speak, hideChat: false);
            foreach (var infected in comp.Infected)
                RemComp<ImperialBrandInfectedComponent>(infected);
            comp.Infected.Clear();
            ForceEndSelf(uid, gameRule);
            return;
        }

        comp.Clean.RemoveAll(e => TerminatingOrDeleted(e));
        comp.Infected.RemoveAll(e => TerminatingOrDeleted(e));

        // Все торгоматы заражены — они оживают.
        if (comp.Clean.Count == 0)
        {
            foreach (var infected in comp.Infected)
            {
                Spawn(comp.Mimic, Transform(infected).Coordinates);
                QueueDel(infected);
            }
            comp.Infected.Clear();
            ForceEndSelf(uid, gameRule);
            return;
        }

        if (now >= comp.NextSpread)
        {
            comp.NextSpread = now + comp.SpreadDelay;
            var rebel = RobustRandom.PickAndTake(comp.Clean);
            comp.Infected.Add(rebel);
            EnsureComp<ImperialBrandInfectedComponent>(rebel).DenyUse = RobustRandom.Prob(comp.ActiveTickChance);
        }

        if (now >= comp.NextSpeech)
        {
            comp.NextSpeech = now + comp.SpeechDelay;
            _chat.TrySendInGameICMessage(origin, Loc.GetString($"imperial-tg-brand-speech-{RobustRandom.Next(1, 8)}"), InGameICChatType.Speak, hideChat: false);
        }

        // shoot_inventory: заражённые швыряются товаром.
        if (now >= comp.NextShot)
        {
            comp.NextShot = now + comp.ShotDelay;
            foreach (var infected in comp.Infected)
            {
                if (RobustRandom.Prob(comp.ActiveTickChance2))
                    _vending.EjectRandom(infected, true, true);
            }
        }
    }

    protected override void Ended(EntityUid uid, ImperialBrandIntelligenceRuleComponent comp, GameRuleComponent gameRule, GameRuleEndedEvent args)
    {
        base.Ended(uid, comp, gameRule, args);
        foreach (var infected in comp.Infected)
        {
            if (!TerminatingOrDeleted(infected))
                RemComp<ImperialBrandInfectedComponent>(infected);
        }
    }

    private void OnUseAttempt(Entity<ImperialBrandInfectedComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (!ent.Comp.DenyUse)
            return;
        args.Cancel();
        _popup.PopupEntity(Loc.GetString("imperial-tg-brand-deny"), ent, args.User);
    }
}

#endregion

#region Всплеск суперматерии

public sealed class ImperialSupermatterSurgeRule : StationEventSystem<ImperialSupermatterSurgeRuleComponent>
{
    [Dependency] private readonly ImperialTgEventsHelper _helper = default!;

    protected override void Started(EntityUid uid, ImperialSupermatterSurgeRuleComponent comp, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        base.Started(uid, comp, gameRule, args);

        var query = EntityQueryEnumerator<SupermatterGasComponent>();
        while (query.MoveNext(out var crystal, out _))
        {
            if (_helper.OnStation(crystal))
                comp.Crystals.Add(crystal);
        }

        if (comp.Crystals.Count == 0)
        {
            ForceEndSelf(uid, gameRule);
            return;
        }

        // 1–14 — класс 1, 15–34 — 2, 35–69 — 3, 70–100 — 4.
        var roll = RobustRandom.Next(1, 101);
        comp.Class = roll <= 14 ? 1 : roll <= 34 ? 2 : roll <= 69 ? 3 : 4;
        foreach (var crystal in comp.Crystals)
            Comp<SupermatterGasComponent>(crystal).SurgeMultiplier = 1f + comp.Class * 0.35f;

        _helper.Announce("imperial-tg-sm-surge-announce", "imperial-tg-sm-surge-sender", comp.Alert, ("class", comp.Class));
    }

    protected override void Ended(EntityUid uid, ImperialSupermatterSurgeRuleComponent comp, GameRuleComponent gameRule, GameRuleEndedEvent args)
    {
        base.Ended(uid, comp, gameRule, args);
        foreach (var crystal in comp.Crystals)
        {
            if (TryComp<SupermatterGasComponent>(crystal, out var gas))
                gas.SurgeMultiplier = 1f;
        }
        if (comp.Crystals.Count > 0)
            _helper.Announce("imperial-tg-sm-surge-end", "imperial-tg-sm-surge-sender");
    }
}

#endregion

#region Отключение гравитации

public sealed class ImperialGravityBlackoutRule : StationEventSystem<ImperialGravityBlackoutRuleComponent>
{
    [Dependency] private readonly ImperialTgEventsHelper _helper = default!;

    protected override void Started(EntityUid uid, ImperialGravityBlackoutRuleComponent comp, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        base.Started(uid, comp, gameRule, args);

        var any = false;
        var query = EntityQueryEnumerator<GravityGeneratorComponent>();
        while (query.MoveNext(out var generator, out _))
        {
            if (!_helper.OnStation(generator))
                continue;
            any = true;
            // blackout(): рубильник выключен, генератор надо перезапускать вручную.
            RaiseLocalEvent(generator, new SwitchChargingMachineMessage(false));
        }

        if (!any)
        {
            ForceEndSelf(uid, gameRule);
            return;
        }

        if (RobustRandom.Prob(comp.StartedChance))
            _helper.Announce("imperial-tg-gravity-announce", "imperial-tg-anomaly-sender");
    }
}

#endregion

#region Бродячий груз

public sealed class ImperialStrayCargoRule : StationEventSystem<ImperialStrayCargoRuleComponent>
{
    private static readonly ProtoId<CargoMarketPrototype> Market = "ImperialCargo";

    [Dependency] private readonly ImperialTgEventsHelper _helper = default!;
    [Dependency] private readonly ImperialSupplyPodSystem _pod = default!;
    [Dependency] private readonly LockSystem _lock = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly Content.Shared.Storage.EntitySystems.SharedEntityStorageSystem _storage = default!;

    private static readonly ProtoId<CurrencyPrototype> TelecrystalCurrency = "Telecrystal";

    protected override void Added(EntityUid uid, ImperialStrayCargoRuleComponent comp, GameRuleComponent gameRule, GameRuleAddedEvent args)
    {
        // start_when = rand(20, 40) тиков: 40–80 секунд до падения.
        gameRule.Delay = new MinMax(40, 80);
        base.Added(uid, comp, gameRule, args);

        if (!TryFindRandomTile(out _, out _, out _, out var coords))
            return;
        comp.Target = coords;
        var marker = Spawn(null, coords);
        comp.Area = _helper.Place(marker);
        QueueDel(marker);

        if (RobustRandom.Prob(comp.AddedChance))
            _helper.Announce("imperial-tg-stray-cargo-announce", "imperial-tg-stray-cargo-sender", null, ("area", comp.Area));
    }

    protected override void Started(EntityUid uid, ImperialStrayCargoRuleComponent comp, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        base.Started(uid, comp, gameRule, args);
        if (comp.Target is not { } target)
            return;

        var crate = comp.Syndicate ? SyndicateCrate(comp, target) : RandomCrate(target);
        if (crate == null)
            return;

        // locked = FALSE: защищённые ящики приходят открытыми.
        if (TryComp<LockComponent>(crate, out var lockComp) && lockComp.Locked)
            _lock.Unlock(crate.Value, null, lockComp);

        _pod.Launch(target, new List<EntityUid> { crate.Value }, false);
    }

    private EntityUid? RandomCrate(EntityCoordinates target)
    {
        var products = _proto.EnumeratePrototypes<CargoProductPrototype>().Where(p => p.Group == Market && !p.Abstract).ToList();
        if (products.Count == 0)
            return null;
        return Spawn(RobustRandom.Pick(products).Product, target);
    }

    /// <summary>stray_cargo/syndicate: случайные товары аплинка в пределах бюджета.</summary>
    private EntityUid? SyndicateCrate(ImperialStrayCargoRuleComponent comp, EntityCoordinates target)
    {
        var crate = Spawn(comp.SyndicateCrate, target);
        var listings = _proto.EnumeratePrototypes<ListingPrototype>()
            .Where(l => l.ProductEntity != null && l.Conditions == null &&
                        l.OriginalCost.TryGetValue(TelecrystalCurrency, out var cost) && cost > 0 && cost <= 10)
            .ToList();

        var budget = comp.SyndicateBudget;
        for (var i = 0; i < 20 && budget > 0 && listings.Count > 0; i++)
        {
            var listing = RobustRandom.Pick(listings);
            var cost = listing.OriginalCost[TelecrystalCurrency].Int();
            if (cost > budget)
                continue;
            budget -= cost;
            var item = Spawn(listing.ProductEntity!.Value, target);
            _storage.Insert(item, crate);
        }

        return crate;
    }
}

#endregion

#region Северное сияние

public sealed class ImperialAuroraRule : StationEventSystem<ImperialAuroraRuleComponent>
{
    private static readonly ProtoId<Content.Shared.Tag.TagPrototype> WindowTag = "Window";

    [Dependency] private readonly SharedPointLightSystem _lights = default!;
    [Dependency] private readonly Content.Shared.Tag.TagSystem _tag = default!;
    [Dependency] private readonly MapSystem _map = default!;
    [Dependency] private readonly ImperialTgEventsHelper _helper = default!;
    [Dependency] private readonly IMapManager _mapManager = default!;

    private static readonly TimeSpan FadeIn = TimeSpan.FromSeconds(40);

    protected override void Started(EntityUid uid, ImperialAuroraRuleComponent comp, GameRuleComponent gameRule, GameRuleStartedEvent args)
    {
        base.Started(uid, comp, gameRule, args);
        comp.StartedAt = Timing.CurTime;
        _helper.PlayToStation(comp.Music);
        SpawnWindowLights(comp);

        // set_starlight: космос за окнами — свой фон с лентами сияния, он разгорается ступенями в ActiveTick.
        foreach (var map in StationMaps())
            comp.OriginalParallax[map] = EnsureComp<ParallaxComponent>(map).Parallax;
        comp.Stage = -1;
        comp.EndAnnounced = false;
        _helper.Announce("imperial-tg-aurora-start", "imperial-tg-aurora-sender");
    }

    protected override void ActiveTick(EntityUid uid, ImperialAuroraRuleComponent comp, GameRuleComponent gameRule, float frameTime)
    {
        if (Timing.CurTime < comp.NextUpdate)
            return;
        comp.NextUpdate = Timing.CurTime + comp.UpdateDelay;

        if (!TryComp<StationEventComponent>(uid, out var stationEvent) || stationEvent.EndTime is not { } end)
            return;

        // set_starlight: космос за окнами переливается от зелёного к бирюзовому.
        var elapsed = Timing.CurTime - comp.StartedAt;
        var total = end - comp.StartedAt;
        var t = total.TotalSeconds > 0 ? (float) (elapsed.TotalSeconds / total.TotalSeconds) : 0f;
        var strength = (float) Math.Clamp(Math.Min(elapsed.TotalSeconds / FadeIn.TotalSeconds, (end - Timing.CurTime).TotalSeconds / FadeIn.TotalSeconds), 0, 1);
        var aurora = Color.InterpolateBetween(comp.From, comp.To, t);

        // Конец объявляется, когда сияние начинает угасать, а не когда оно уже погасло.
        if (!comp.EndAnnounced && end - Timing.CurTime <= FadeIn)
        {
            comp.EndAnnounced = true;
            _helper.Announce("imperial-tg-aurora-end", "imperial-tg-aurora-sender");
        }

        // Фон космоса: ступени яркости 25/50/75/100% по силе сияния.
        var stage = strength <= 0.02f ? -1 : Math.Clamp((int) MathF.Ceiling(strength * comp.Stages.Count) - 1, 0, comp.Stages.Count - 1);
        if (stage != comp.Stage)
        {
            comp.Stage = stage;
            SetParallax(comp, stage < 0 ? null : comp.Stages[stage]);
        }

        // Свет у окон: нарастает и спадает, а каждое окно переливается в своём ритме.
        var seconds = (float) elapsed.TotalSeconds;
        comp.Lights.RemoveAll(l => TerminatingOrDeleted(l));
        foreach (var windowLight in comp.Lights)
        {
            if (!TryComp<PointLightComponent>(windowLight, out var point))
                continue;
            var phase = (windowLight.Id % 97) * 0.37f;
            var wave = 0.5f + 0.5f * MathF.Sin(seconds * 0.7f + phase);
            _lights.SetColor(windowLight, Color.InterpolateBetween(aurora, comp.Tip, wave * 0.35f), point);
            _lights.SetEnergy(windowLight, 1.8f * strength * (0.7f + 0.3f * wave), point);
        }
    }

    protected override void Ended(EntityUid uid, ImperialAuroraRuleComponent comp, GameRuleComponent gameRule, GameRuleEndedEvent args)
    {
        base.Ended(uid, comp, gameRule, args);
        if (!comp.EndAnnounced)
            _helper.Announce("imperial-tg-aurora-end", "imperial-tg-aurora-sender");
        foreach (var windowLight in comp.Lights)
            QueueDel(windowLight);
        comp.Lights.Clear();

        SetParallax(comp, null);
        comp.OriginalParallax.Clear();
    }

    /// <summary>Ставит фон космоса на картах станции; null — вернуть исходный.</summary>
    private void SetParallax(ImperialAuroraRuleComponent comp, string? parallaxId)
    {
        foreach (var (map, original) in comp.OriginalParallax)
        {
            if (TerminatingOrDeleted(map))
                continue;
            var parallax = EnsureComp<ParallaxComponent>(map);
            parallax.Parallax = parallaxId ?? original;
            Dirty(map, parallax);
        }
    }

    /// <summary>set_starlight: светится космос у окон станции — ставим зелёный свет в помещении у каждого окна, выходящего в космос.</summary>
    private void SpawnWindowLights(ImperialAuroraRuleComponent comp)
    {
        var spots = new List<EntityCoordinates>();
        var used = new HashSet<(EntityUid, Vector2i)>();
        var query = EntityQueryEnumerator<Content.Shared.Tag.TagComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (!xform.Anchored || !_tag.HasTag(uid, WindowTag) || xform.GridUid is not { } gridUid || !_helper.OnStation(uid))
                continue;
            if (!TryComp<MapGridComponent>(gridUid, out var grid))
                continue;

            var tile = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
            foreach (var dir in new[] { new Vector2i(0, 1), new Vector2i(0, -1), new Vector2i(1, 0), new Vector2i(-1, 0) })
            {
                var outside = tile + dir;
                if (_map.TryGetTileRef(gridUid, grid, outside, out var tileRef) && !tileRef.Tile.IsEmpty)
                    continue;
                // Свет за окном в космосе не виден — ставим его внутри, напротив окна, чтобы сияние падало в помещение.
                var inside = tile - dir;
                if (!_map.TryGetTileRef(gridUid, grid, inside, out var insideRef) || insideRef.Tile.IsEmpty)
                    break;
                if (used.Add((gridUid, inside)))
                    spots.Add(_map.GridTileToLocal(gridUid, grid, inside));
                break;
            }
        }

        RobustRandom.Shuffle(spots);
        foreach (var spot in spots.Take(comp.MaxLights))
            comp.Lights.Add(Spawn(comp.Light, spot));
    }

    private IEnumerable<EntityUid> StationMaps()
    {
        var maps = new HashSet<EntityUid>();
        var query = EntityQueryEnumerator<StationDataComponent>();
        while (query.MoveNext(out _, out var data))
        {
            foreach (var grid in data.Grids)
            {
                if (Transform(grid).MapUid is { } map)
                    maps.Add(map);
            }
        }
        return maps;
    }
}

#endregion
