using Content.Server.Chat.Managers;
using Content.Server.Imperial.Lavaland.Storm;
using Content.Server.Temperature.Systems;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Parallax.Biomes;
using Content.Shared.Temperature.Components;
using Content.Shared.Weather;
using Robust.Server.Audio;
using Robust.Server.Player;
using Robust.Shared.Audio;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Server.Imperial.Icemoon;

/// <summary>
/// Метель TG: предупреждение лёгким снегом 30 с, затем 1–2.5 мин сильной метели, 10 с затихания.
/// Укрыться можно в любом гриде, кроме самой планеты (руины, шаттл), как и от пепельной бури лаваленда.
/// </summary>
public sealed class IcemoonSnowstormSystem : EntitySystem
{
    private const string WeatherLight = "WeatherSnowfallLight";
    private const string WeatherHeavy = "WeatherSnowfallHeavy";

    // BODYTEMP_COLD_DIVISOR и BODYTEMP_COOLING_MAX.
    private const float ColdDivisor = 6f;
    private const float CoolingMax = 30f;

    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly IPlayerManager _player = default!;
    [Dependency] private readonly IChatManager _chat = default!;
    [Dependency] private readonly AudioSystem _audio = default!;
    [Dependency] private readonly InventorySystem _inventory = default!;
    [Dependency] private readonly SharedWeatherSystem _weather = default!;
    [Dependency] private readonly TemperatureSystem _temperature = default!;
    [Dependency] private readonly Robust.Shared.Timing.IGameTiming _timing = default!;
    [Dependency] private readonly IcemoonSnowprintsSystem _snowprints = default!;
    [Dependency] private readonly Robust.Shared.Map.ITileDefinitionManager _tileDefs = default!;
    [Dependency] private readonly Robust.Shared.GameObjects.SharedMapSystem _maps = default!;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<IcemoonSnowstormComponent>();
        while (query.MoveNext(out var map, out var comp))
        {
            if (!comp.Initialized)
            {
                comp.Initialized = true;
                if (comp.Endless)
                {
                    comp.WeatherTemperature -= 40f;
                    StartStorm(map, comp);
                }
                else
                    comp.Timer = _random.NextFloat((float) comp.MinInterval.TotalSeconds, (float) comp.MaxInterval.TotalSeconds);
            }

            comp.Timer -= frameTime;

            if (comp.State == IcemoonSnowstormState.Active)
            {
                PlayAmbience(map);
                comp.TickTimer -= frameTime;
                if (comp.TickTimer <= 0f)
                {
                    comp.TickTimer = (float) comp.TickInterval.TotalSeconds;
                    Chill(map, comp);
                }
            }

            if (comp.Timer > 0f || comp.Endless)
                continue;

            switch (comp.State)
            {
                case IcemoonSnowstormState.Idle:
                    StartWarning(map, comp);
                    break;
                case IcemoonSnowstormState.Warning:
                    StartStorm(map, comp);
                    break;
                case IcemoonSnowstormState.Active:
                    StartEnding(map, comp);
                    break;
                case IcemoonSnowstormState.Ending:
                    Reset(map, comp);
                    break;
            }
        }
    }

    private readonly Dictionary<ICommonSession, TimeSpan> _nextAmbience = new();

    /// <summary>looping_sound/snowstorm: вой ветра snow1–9 подряд, пока идёт метель.</summary>
    private void PlayAmbience(EntityUid map)
    {
        var now = _timing.CurTime;
        foreach (var session in _player.Sessions)
        {
            if (session.Status != SessionStatus.InGame || session.AttachedEntity is not { Valid: true } entity || Transform(entity).MapUid != map)
                continue;
            if (_nextAmbience.TryGetValue(session, out var next) && now < next)
                continue;

            var sound = new SoundPathSpecifier($"/Audio/Imperial/Icemoon/Snowstorm/snow{_random.Next(1, 10)}.ogg", AudioParams.Default.WithVolume(-4f));
            _audio.PlayGlobal(sound, session);
            _nextAmbience[session] = now + _audio.GetAudioLength(_audio.ResolveSound(sound));
        }
    }

    /// <summary>Метель прямо сейчас (для посоха бурь и отладки).</summary>
    public void ForceStorm(EntityUid map, IcemoonSnowstormComponent comp)
    {
        _weather.TryRemoveWeather(map, WeatherLight);
        StartStorm(map, comp);
    }

    public bool TryWindDown(EntityUid map, IcemoonSnowstormComponent comp)
    {
        if (comp.State is not (IcemoonSnowstormState.Warning or IcemoonSnowstormState.Active))
            return false;

        StartEnding(map, comp);
        return true;
    }

    private void StartWarning(EntityUid map, IcemoonSnowstormComponent comp)
    {
        comp.State = IcemoonSnowstormState.Warning;
        comp.Timer = (float) comp.WarningDuration.TotalSeconds;
        _weather.TryAddWeather(map, WeatherLight, out _);
        Broadcast(map, "icemoon-snowstorm-warning", comp.StartSound);
    }

    private void StartStorm(EntityUid map, IcemoonSnowstormComponent comp)
    {
        _snowprints.ClearMap(map);
        comp.State = IcemoonSnowstormState.Active;
        comp.Timer = _random.NextFloat((float) comp.MinDuration.TotalSeconds, (float) comp.MaxDuration.TotalSeconds);
        comp.TickTimer = 0f;
        _weather.TryRemoveWeather(map, WeatherLight);
        _weather.TryAddWeather(map, WeatherHeavy, out _);
        Broadcast(map, "icemoon-snowstorm-started", null);
    }

    private void StartEnding(EntityUid map, IcemoonSnowstormComponent comp)
    {
        comp.State = IcemoonSnowstormState.Ending;
        comp.Timer = (float) comp.EndDuration.TotalSeconds;
        _weather.TryRemoveWeather(map, WeatherHeavy);
        _weather.TryAddWeather(map, WeatherLight, out _);
        Broadcast(map, "icemoon-snowstorm-ended", comp.EndSound);
    }

    private void Reset(EntityUid map, IcemoonSnowstormComponent comp)
    {
        comp.State = IcemoonSnowstormState.Idle;
        comp.Timer = _random.NextFloat((float) comp.MinInterval.TotalSeconds, (float) comp.MaxInterval.TotalSeconds);
        _weather.TryRemoveWeather(map, WeatherLight);
        _weather.TryRemoveWeather(map, WeatherHeavy);
    }

    /// <summary>weather_act_mob с WEATHER_TEMPERATURE_BYPASS_CLOTHING: шаг (T_погоды - T_тела)/6, не больше 30 K.</summary>
    private void Chill(EntityUid map, IcemoonSnowstormComponent comp)
    {
        var query = EntityQueryEnumerator<MobStateComponent, TemperatureComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var mob, out var temp, out var xform))
        {
            if (mob.CurrentState == MobState.Dead || xform.MapUid != map)
                continue;
            if (xform.GridUid is not { } grid || !HasComp<BiomeComponent>(grid))
                continue;
            if (IsImmune(uid))
                continue;
            if (!IsOutdoors(comp, grid, xform))
                continue;

            var delta = comp.WeatherTemperature - temp.CurrentTemperature;
            if (delta >= 0f)
                continue;

            delta = MathF.Max(delta / ColdDivisor, -CoolingMax) * comp.ChillScale;
            _temperature.ChangeHeat(uid, delta * _temperature.GetHeatCapacity(uid, temp), true, temp);
        }
    }

    /// <summary>Imperial: открытое место — тайл под мобом из списка OutdoorTiles (пустой список — везде).</summary>
    private bool IsOutdoors(IcemoonSnowstormComponent comp, EntityUid grid, TransformComponent xform)
    {
        if (string.IsNullOrWhiteSpace(comp.OutdoorTiles))
            return true;
        comp.OutdoorSet ??= new HashSet<string>(comp.OutdoorTiles.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        if (!TryComp<Robust.Shared.Map.Components.MapGridComponent>(grid, out var gridComp))
            return true;
        var tile = _maps.GetTileRef(grid, gridComp, xform.Coordinates);
        return comp.OutdoorSet.Contains(_tileDefs[tile.Tile.TypeId].ID);
    }

    /// <summary>TRAIT_SNOWSTORM_IMMUNE: те же метки, что и от пепельной бури.</summary>
    private bool IsImmune(EntityUid uid)
    {
        if (HasComp<LavalandStormImmuneComponent>(uid))
            return true;

        return _inventory.TryGetSlotEntity(uid, "outerClothing", out var outer)
               && HasComp<LavalandStormImmuneComponent>(outer);
    }

    private void Broadcast(EntityUid map, string loc, SoundSpecifier? sound)
    {
        var message = Loc.GetString(loc);
        foreach (var session in _player.Sessions)
        {
            if (session.Status != SessionStatus.InGame || session.AttachedEntity is not { Valid: true } entity)
                continue;
            if (Transform(entity).MapUid != map)
                continue;

            _chat.DispatchServerMessage(session, message);
            if (sound != null)
                _audio.PlayGlobal(sound, session);
        }
    }
}
