using Robust.Shared.Audio;

namespace Content.Server.Imperial.Icemoon;

/// <summary>
/// /datum/weather/snow_storm: метель на поверхности Ледяной луны. Студит открытых мобов до 140 K, одежда не спасает.
/// </summary>
[RegisterComponent]
public sealed partial class IcemoonSnowstormComponent : Component
{
    [DataField]
    public TimeSpan MinInterval = TimeSpan.FromSeconds(300f);

    [DataField]
    public TimeSpan MaxInterval = TimeSpan.FromSeconds(600f);

    /// <summary>telegraph_duration.</summary>
    [DataField]
    public TimeSpan WarningDuration = TimeSpan.FromSeconds(30f);

    /// <summary>weather_duration_lower / upper.</summary>
    [DataField]
    public TimeSpan MinDuration = TimeSpan.FromSeconds(60f);

    [DataField]
    public TimeSpan MaxDuration = TimeSpan.FromSeconds(150f);

    /// <summary>end_duration.</summary>
    [DataField]
    public TimeSpan EndDuration = TimeSpan.FromSeconds(10f);

    /// <summary>ICEBOX_MIN_TEMPERATURE - 40.</summary>
    [DataField]
    public float WeatherTemperature = 140f;

    [DataField]
    public TimeSpan TickInterval = TimeSpan.FromSeconds(2f);

    [DataField]
    public SoundSpecifier StartSound = new SoundPathSpecifier("/Audio/Imperial/Icemoon/Snowstorm/snow_start.ogg");

    [DataField]
    public SoundSpecifier EndSound = new SoundPathSpecifier("/Audio/Imperial/Icemoon/Snowstorm/snow_end.ogg");

    /// <summary>forever_storm: telegraph_duration = 0, WEATHER_ENDLESS, weather_temperature на 40 K ниже.</summary>
    [DataField]
    public bool Endless;

    /// <summary>
    /// Imperial (Зона-19): студить только на этих тайлах (через запятую: снег, расчищенная дорога) — внутри построек тепло.
    /// Пусто — везде на планете, как на Ледяной луне.
    /// </summary>
    [DataField]
    public string OutdoorTiles = string.Empty;

    /// <summary>Imperial: множитель шага охлаждения (1 — как в TG).</summary>
    [DataField]
    public float ChillScale = 1f;

    public HashSet<string>? OutdoorSet;

    public IcemoonSnowstormState State = IcemoonSnowstormState.Idle;
    public float Timer;
    public float TickTimer;
    public bool Initialized;
}

public enum IcemoonSnowstormState : byte
{
    Idle,
    Warning,
    Active,
    Ending,
}
