using System.Linq;
using Content.Server.GameTicking.Rules;
using Content.Server.Imperial.Cargo;
using Content.Server.MassMedia.Systems;
using Content.Shared.GameTicking.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server.Imperial.StationTraits.Traits;

/// <summary>gmm_spotlight: на каждой зарплате новости называют самого богатого члена экипажа.</summary>
[RegisterComponent]
public sealed partial class ImperialTraitGmmSpotlightComponent : Component
{
    /// <summary>spotlight_light: сколько горит прожектор над богачом.</summary>
    [DataField]
    public TimeSpan SpotlightTime = TimeSpan.FromMinutes(5);
}

/// <summary>/datum/status_effect/spotlight_light: свет над самым богатым.</summary>
[RegisterComponent]
public sealed partial class ImperialGmmSpotlightComponent : Component
{
    [ViewVariables]
    public TimeSpan Until;

    /// <summary>Свет был у сущности до прожектора — его не трогаем.</summary>
    [ViewVariables]
    public bool HadLight;
}

public sealed class ImperialTraitGmmSpotlightSystem : GameRuleSystem<ImperialTraitGmmSpotlightComponent>
{
    [Dependency] private readonly ImperialBankSystem _bank = default!;
    [Dependency] private readonly NewsSystem _news = default!;
    [Dependency] private readonly Content.Server.Imperial.Newscaster.ImperialNewsNetworkSystem _newscasters = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly SharedContainerSystem _container = default!;
    [Dependency] private readonly PointLightSystem _light = default!;
    [Dependency] private readonly ImperialStationPlacesSystem _places = default!;

    private const float SpotlightRadius = 3f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ImperialBankPaydayEvent>(OnPayday);
    }

    /// <summary>price_update: отчёт о доходах станции с богачом смены.</summary>
    private void OnPayday(ref ImperialBankPaydayEvent ev)
    {
        var rules = QueryActiveRules();
        if (!rules.MoveNext(out _, out _, out var trait, out _) || LivingPlayers() <= 1)
            return;

        var moneybags = _bank.Accounts.Values.OrderByDescending(a => a.Balance).FirstOrDefault();
        if (moneybags == null)
            return;

        var content = Loc.GetString("imperial-trait-gmm-report", ("name", moneybags.Holder), ("balance", moneybags.Balance));
        foreach (var grid in _places.StationGrids())
            _news.TryAddNews(grid, Loc.GetString("imperial-trait-gmm-title"), content, out _, Loc.GetString("imperial-trait-gmm-author"));
        _newscasters.SubmitArticle(Content.Server.Imperial.Newscaster.ImperialNewsNetworkSystem.AnnouncementsChannel, Loc.GetString("imperial-trait-gmm-author"), content);

        if (Holder(moneybags) is { } holder)
            Spotlight(holder, trait.SpotlightTime);
    }

    private int LivingPlayers()
    {
        var count = 0;
        var query = EntityQueryEnumerator<ActorComponent, MobStateComponent>();
        while (query.MoveNext(out var uid, out _, out var state))
        {
            if (_mobState.IsAlive(uid, state))
                count++;
        }
        return count;
    }

    /// <summary>Кто сейчас несёт карту счёта (recursive_loc_check до живого).</summary>
    private EntityUid? Holder(ImperialBankSystem.Account account)
    {
        foreach (var card in account.Cards)
        {
            if (TerminatingOrDeleted(card))
                continue;
            var current = card;
            while (_container.TryGetContainingContainer((current, null, null), out var container))
            {
                current = container.Owner;
                if (HasComp<MobStateComponent>(current))
                    return current;
            }
        }
        return null;
    }

    private void Spotlight(EntityUid holder, TimeSpan time)
    {
        var spot = EnsureComp<ImperialGmmSpotlightComponent>(holder);
        if (spot.Until == TimeSpan.Zero)
            spot.HadLight = HasComp<PointLightComponent>(holder);
        spot.Until = Timing.CurTime + time;
        if (!spot.HadLight)
        {
            var light = _light.EnsureLight(holder);
            _light.SetRadius(holder, SpotlightRadius, light);
            _light.SetEnergy(holder, 2f, light);
            _light.SetColor(holder, Color.FromHex("#fff4c8"), light);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<ImperialGmmSpotlightComponent>();
        while (query.MoveNext(out var uid, out var spot))
        {
            if (Timing.CurTime < spot.Until)
                continue;
            if (!spot.HadLight)
                RemComp<PointLightComponent>(uid);
            RemComp<ImperialGmmSpotlightComponent>(uid);
        }
    }
}
