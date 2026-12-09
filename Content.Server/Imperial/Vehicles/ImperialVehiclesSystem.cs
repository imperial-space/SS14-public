using System.Linq;
using Content.Server.Fluids.EntitySystems;
using Content.Shared.Audio;
using Content.Shared.Chemistry.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Imperial.ImperialVehicle.Components;
using Content.Shared.Imperial.MachineParts;
using Content.Shared.Imperial.Vehicles;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Throwing;
using Content.Shared.Tools;
using Content.Shared.Tools.Systems;
using Content.Shared.Verbs;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.Imperial.Vehicles;

/// <summary>
/// Транспорт TG (code/modules/vehicles): ключи, лодки по лаве и воде, моторизованная коляска с деталями и батареей,
/// дым повреждённого ATV, драконья лодка в бутылке.
/// </summary>
public sealed class ImperialVehiclesSystem : EntitySystem
{
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly AppearanceSystem _appearance = default!;
    [Dependency] private readonly DamageableSystem _damageable = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly ItemSlotsSystem _itemSlots = default!;
    [Dependency] private readonly MovementSpeedModifierSystem _speed = default!;
    [Dependency] private readonly SharedAmbientSoundSystem _ambient = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly SharedBatterySystem _battery = default!;
    [Dependency] private readonly SharedDoAfterSystem _doAfter = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedPhysicsSystem _physics = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedToolSystem _tool = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SmokeSystem _smoke = default!;

    private static readonly SoundSpecifier StartupSound = new SoundPathSpecifier("/Audio/Effects/Vehicle/vehiclestartup.ogg");
    private static readonly SoundSpecifier GlassBreak = new SoundCollectionSpecifier("GlassBreak");
    private static readonly ProtoId<ToolQualityPrototype> ScrewingQuality = "Screwing";
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(0.25);

    private static readonly EntProtoId Smoke = "Smoke";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ImperialVehicleRequirementsComponent, MapInitEvent>(OnRequirementsMapInit);
        SubscribeLocalEvent<ImperialVehicleRequirementsComponent, ComponentShutdown>(OnRequirementsShutdown);

        SubscribeLocalEvent<ImperialMotorizedChairComponent, MapInitEvent>(OnChairMapInit);
        SubscribeLocalEvent<ImperialMotorizedChairComponent, InteractUsingEvent>(OnChairInteract);
        SubscribeLocalEvent<ImperialMotorizedChairComponent, Content.Shared.Examine.ExaminedEvent>(OnChairExamined);

        SubscribeLocalEvent<ImperialDragonBoatComponent, GetVerbsEvent<AlternativeVerb>>(OnDragonBoatVerbs);
        SubscribeLocalEvent<ImperialDragonBoatComponent, ImperialDragonBoatBottleDoAfterEvent>(OnDragonBoatBottled);
        SubscribeLocalEvent<ImperialShipInABottleComponent, UseInHandEvent>(OnBottleUse);
        SubscribeLocalEvent<ImperialShipInABottleComponent, LandEvent>(OnBottleLand);
    }

    #region Условия езды

    private void OnRequirementsMapInit(Entity<ImperialVehicleRequirementsComponent> ent, ref MapInitEvent args)
    {
        // Лодка сама не касается лавы под собой.
        if (ent.Comp.Floating && TryComp<PhysicsComponent>(ent, out var body))
            _physics.SetBodyStatus(ent, body, BodyStatus.InAir);
        UpdateBlocked(ent);
    }

    private void OnRequirementsShutdown(Entity<ImperialVehicleRequirementsComponent> ent, ref ComponentShutdown args)
    {
        SetFloatingRider(ent, null);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;

        var query = EntityQueryEnumerator<ImperialVehicleRequirementsComponent, ImperialVehicleComponent>();
        while (query.MoveNext(out var uid, out var req, out var vehicle))
        {
            if (now < req.NextCheck)
                continue;
            var elapsed = (float) (now - req.NextCheck + CheckInterval).TotalSeconds;
            req.NextCheck = now + CheckInterval;
            var ent = new Entity<ImperialVehicleRequirementsComponent>(uid, req);

            var reason = UpdateBlocked(ent);
            var rider = vehicle.Rider;

            if (req.Floating)
                SetFloatingRider(ent, rider);

            var moving = rider != null && TryComp<InputMoverComponent>(uid, out var mover) && (mover.HeldMoveButtons & MoveButtons.AnyDirection) != 0;

            // Транспорт стоит: седку раз в пару секунд объясняем почему.
            if (moving && reason != null && now >= req.NextMessage && rider is { } who)
            {
                req.NextMessage = now + req.MessageDelay;
                _popup.PopupEntity(Loc.GetString(reason, ("vehicle", uid)), uid, who, PopupType.SmallCaution);
            }

            // Батарея тратится, пока едем.
            if (moving && !req.Blocked && req.CellSlot != null && _itemSlots.GetItemOrNull(uid, req.CellSlot) is { } cell
                && TryComp<BatteryComponent>(cell, out var battery))
            {
                var efficiency = Math.Max(CompOrNull<ImperialMotorizedChairComponent>(uid)?.CapacitorTier ?? 1, 1);
                _battery.UseCharge((cell, battery), battery.MaxCharge * req.CellDrain * elapsed / efficiency);
            }

            // Мотор заводится, когда седок на месте и ехать можно.
            if (req.Engine)
            {
                var running = rider != null && !req.Blocked;
                if (running != req.EngineRunning)
                {
                    req.EngineRunning = running;
                    _ambient.SetAmbience(uid, running);
                    if (running)
                        _audio.PlayPvs(StartupSound, uid, AudioParams.Default.WithVolume(-4f));
                }
            }

            // atom_break(): повреждённый транспорт дымит (90% каждую секунду).
            if (req.SmokeAtDamage is { } threshold && TryComp<DamageableComponent>(uid, out var damageable)
                && _damageable.GetTotalDamage((uid, damageable)) >= threshold && _random.Prob(0.9f * (float) CheckInterval.TotalSeconds))
            {
                var smoke = Spawn(Smoke, Transform(uid).Coordinates);
                _smoke.StartSmoke(smoke, new Solution(), 1f, 0);
            }
        }
    }

    /// <summary>keycheck(), allowed_turf_typecache и заряд батареи. Возвращает причину остановки.</summary>
    private string? UpdateBlocked(Entity<ImperialVehicleRequirementsComponent> ent)
    {
        string? reason = null;
        if (ent.Comp.KeySlot != null && _itemSlots.GetItemOrNull(ent, ent.Comp.KeySlot) == null)
            reason = "imperial-vehicle-no-key";
        else if (ent.Comp.AllowedTiles.Count > 0 && !OnAllowedTile(ent))
            reason = "imperial-vehicle-wrong-tile";
        else if (ent.Comp.CellSlot != null && !HasCharge(ent))
            reason = "imperial-vehicle-no-power";

        var blocked = reason != null;
        if (blocked != ent.Comp.Blocked)
        {
            ent.Comp.Blocked = blocked;
            Dirty(ent);
            _speed.RefreshMovementSpeedModifiers(ent);
        }
        return reason;
    }

    private bool OnAllowedTile(Entity<ImperialVehicleRequirementsComponent> ent)
    {
        foreach (var tile in _lookup.GetEntitiesIntersecting(_transform.GetMapCoordinates(ent), LookupFlags.Static | LookupFlags.Sundries))
        {
            if (MetaData(tile).EntityPrototype is { } proto && ent.Comp.AllowedTiles.Contains(proto.ID))
                return true;
        }
        return false;
    }

    private bool HasCharge(Entity<ImperialVehicleRequirementsComponent> ent)
    {
        return _itemSlots.GetItemOrNull(ent, ent.Comp.CellSlot!) is { } cell
               && TryComp<BatteryComponent>(cell, out var battery)
               && _battery.GetCharge((cell, battery)) > battery.MaxCharge * ent.Comp.CellDrain * 0.25f;
    }

    /// <summary>Седок лодки тоже не касается лавы.</summary>
    private void SetFloatingRider(Entity<ImperialVehicleRequirementsComponent> ent, EntityUid? rider)
    {
        if (ent.Comp.FloatingRider == rider)
            return;

        if (ent.Comp.FloatingRider is { } old && !TerminatingOrDeleted(old) && TryComp<PhysicsComponent>(old, out var oldBody))
            _physics.SetBodyStatus(old, oldBody, BodyStatus.OnGround);
        if (rider is { } now && TryComp<PhysicsComponent>(now, out var body))
            _physics.SetBodyStatus(now, body, BodyStatus.InAir);
        ent.Comp.FloatingRider = rider;
    }

    #endregion

    #region Моторизованная коляска

    private void OnChairMapInit(Entity<ImperialMotorizedChairComponent> ent, ref MapInitEvent args)
    {
        RefreshParts(ent);
    }

    /// <summary>refresh_parts(): скорость = 1 + сумма уровней сервоприводов.</summary>
    private void RefreshParts(Entity<ImperialMotorizedChairComponent> ent)
    {
        var speed = 1 + ent.Comp.ServoTiers.Sum();
        if (TryComp<ImperialVehicleRequirementsComponent>(ent, out var req))
        {
            // Две детали первого уровня — обычная скорость, четвёртого — почти вдвое быстрее.
            req.SpeedMultiplier = 1f + (speed - 3) / 7.5f;
            Dirty(ent, req);
            _speed.RefreshMovementSpeedModifiers(ent);
        }
        _appearance.SetData(ent, ImperialMotorizedChairVisuals.Fast, speed >= 5);

        if (TryComp<ImperialVehicleRequirementsComponent>(ent, out var cellReq) && cellReq.CellSlot != null)
            _itemSlots.SetLock(ent, cellReq.CellSlot, !ent.Comp.PanelOpen);
        Dirty(ent);
    }

    /// <summary>item_interaction(): отвёртка открывает панель, детали меняются только на лучшие.</summary>
    private void OnChairInteract(Entity<ImperialMotorizedChairComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (_tool.HasQuality(args.Used, ScrewingQuality))
        {
            args.Handled = true;
            ent.Comp.PanelOpen = !ent.Comp.PanelOpen;
            Dirty(ent);
            _popup.PopupEntity(Loc.GetString(ent.Comp.PanelOpen ? "imperial-chair-panel-open" : "imperial-chair-panel-closed"), ent, args.User);
            RefreshParts(ent);
            return;
        }

        if (!ent.Comp.PanelOpen || !TryComp<ImperialStockPartComponent>(args.Used, out var part))
            return;
        args.Handled = true;

        string? oldProto = null;
        if (part.Type == ImperialStockPartType.Servo)
        {
            var worst = ent.Comp.ServoTiers.IndexOf(ent.Comp.ServoTiers.Min());
            if (ent.Comp.ServoTiers[worst] >= part.Tier)
            {
                _popup.PopupEntity(Loc.GetString("imperial-chair-part-not-better"), ent, args.User);
                return;
            }
            oldProto = $"ImperialStockPartServo{ent.Comp.ServoTiers[worst]}";
            ent.Comp.ServoTiers[worst] = part.Tier;
            Dirty(ent);
        }
        else if (part.Type == ImperialStockPartType.Capacitor)
        {
            if (ent.Comp.CapacitorTier >= part.Tier)
            {
                _popup.PopupEntity(Loc.GetString("imperial-chair-part-not-better"), ent, args.User);
                return;
            }
            oldProto = $"ImperialStockPartCapacitor{ent.Comp.CapacitorTier}";
            ent.Comp.CapacitorTier = part.Tier;
            Dirty(ent);
        }
        else
        {
            return;
        }

        QueueDel(args.Used);
        var old = Spawn(oldProto, Transform(args.User).Coordinates);
        _hands.PickupOrDrop(args.User, old);
        _popup.PopupEntity(Loc.GetString("imperial-chair-part-replaced", ("old", old), ("new", args.Used)), ent, args.User);
        RefreshParts(ent);
    }

    private void OnChairExamined(Entity<ImperialMotorizedChairComponent> ent, ref Content.Shared.Examine.ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString("imperial-chair-examine", ("servo1", ent.Comp.ServoTiers.ElementAtOrDefault(0)),
            ("servo2", ent.Comp.ServoTiers.ElementAtOrDefault(1)), ("capacitor", ent.Comp.CapacitorTier)));
        args.PushMarkup(Loc.GetString(ent.Comp.PanelOpen ? "imperial-chair-examine-open" : "imperial-chair-examine-closed"));
    }

    #endregion

    #region Драконья лодка

    /// <summary>click_alt(): потереть нос дракона — лодка уходит в бутылку.</summary>
    private void OnDragonBoatVerbs(Entity<ImperialDragonBoatComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || CompOrNull<ImperialVehicleComponent>(ent)?.Rider != null)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("imperial-dragon-boat-verb"),
            Act = () =>
            {
                _popup.PopupEntity(Loc.GetString("imperial-dragon-boat-bottling"), ent, user);
                _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, ent.Comp.DragonBoatVerbsDelay, new ImperialDragonBoatBottleDoAfterEvent(), ent, ent)
                {
                    BreakOnMove = true,
                    NeedHand = true,
                });
            },
        });
    }

    private void OnDragonBoatBottled(Entity<ImperialDragonBoatComponent> ent, ref ImperialDragonBoatBottleDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || CompOrNull<ImperialVehicleComponent>(ent)?.Rider != null)
            return;
        args.Handled = true;

        var bottle = Spawn(ent.Comp.Bottle, Transform(args.User).Coordinates);
        _hands.PickupOrDrop(args.User, bottle);
        _popup.PopupEntity(Loc.GetString("imperial-dragon-boat-bottled"), args.User, args.User);
        QueueDel(ent);
    }

    /// <summary>attack_self(): лодка выбирается из бутылки.</summary>
    private void OnBottleUse(Entity<ImperialShipInABottleComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("imperial-ship-bottle-open"), args.User, args.User);
        ReleaseBoat(ent, Transform(args.User).Coordinates);
    }

    /// <summary>throw_impact(): бутылка разбивается, если её не поймали.</summary>
    private void OnBottleLand(Entity<ImperialShipInABottleComponent> ent, ref LandEvent args)
    {
        ReleaseBoat(ent, Transform(ent).Coordinates);
    }

    private void ReleaseBoat(Entity<ImperialShipInABottleComponent> ent, Robust.Shared.Map.EntityCoordinates coords)
    {
        if (TerminatingOrDeleted(ent))
            return;
        _audio.PlayPvs(GlassBreak, coords);
        Spawn(ent.Comp.Boat, coords);
        QueueDel(ent);
    }

    #endregion
}
