using Content.Shared.Imperial.Lavaland.LavalandShuttle;
using Robust.Shared.Audio;

namespace Content.Server.Imperial.Lavaland.LavalandShuttle;

/// <summary>
/// Консоль шаттла утилизаторов (computer/shuttle/mining из SS13): станция и аванпост лаваленда.
/// </summary>
[RegisterComponent]
public sealed partial class LavalandShuttleConsoleComponent : Component
{
    /// <summary>
    /// Грид аванпоста переработки на лаваленде. Выставляет LavalandPlanetRuleSystem.
    /// </summary>
    [DataField]
    public EntityUid? RecyclingOutpostGrid;

    /// <summary>
    /// Поверхность Ледяной луны: шаттл садится в центр карты. Выставляет IcemoonPlanetRuleSystem.
    /// </summary>
    [DataField]
    public EntityUid? IcemoonMap;

    /// <summary>Аванпост переработки на поверхности Ледяной луны: шаттл стыкуется с ним.</summary>
    [DataField]
    public EntityUid? IcemoonOutpostGrid;

    /// <summary>ignitionTime мобильного порта SS13.</summary>
    [DataField]
    public TimeSpan IgnitionTime = TimeSpan.FromSeconds(5.5f);

    /// <summary>callTime мобильного порта SS13.</summary>
    [DataField]
    public TimeSpan TravelTime = TimeSpan.FromSeconds(10f);

    /// <summary>Срочная отправка: прогрев.</summary>
    [DataField]
    public TimeSpan ExpressIgnitionTime = TimeSpan.FromSeconds(1f);

    /// <summary>Срочная отправка: перелёт.</summary>
    [DataField]
    public TimeSpan ExpressTravelTime = TimeSpan.FromSeconds(3f);

    /// <summary>Откат срочной отправки.</summary>
    [DataField]
    public TimeSpan ExpressCooldown = TimeSpan.FromMinutes(10);

    [DataField]
    public SoundSpecifier DenySound = new SoundPathSpecifier("/Audio/Effects/Cargo/buzz_sigh.ogg");

    [ViewVariables]
    public TimeSpan NextExpress;

    [ViewVariables]
    public LavalandShuttleDestination SelectedDestination = LavalandShuttleDestination.None;

    /// <summary>Куда летит шаттл (для «In transit to …»).</summary>
    [ViewVariables]
    public LavalandShuttleDestination TravelDestination = LavalandShuttleDestination.None;

    [ViewVariables]
    public TimeSpan NextUiUpdate;

    [DataField]
    public TimeSpan UiUpdateDelay = TimeSpan.FromSeconds(1);
}
