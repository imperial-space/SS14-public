using Content.Shared.Body;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Humanoid;
using Content.Shared.Imperial.Vision;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Mobs;
using Content.Shared.Popups;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.Imperial.Icemoon;

/// <summary>
/// species/shadow после кристалла воскрешения: тёмная кожа и ночное зрение, в темноте раны затягиваются,
/// на свету тело горит (nyxosynthesis, порог SHADOW_SPECIES_LIGHT_THRESHOLD), ожоги ×1.5.
/// </summary>
[RegisterComponent]
public sealed partial class IcemoonShadowCursedComponent : Component
{
    [DataField]
    public float LightDamage = 1f;

    [DataField]
    public float DarkHeal = 0.5f;

    [DataField]
    public float BurnModifier = 1.5f;

    [DataField]
    public Color SkinColor = Color.FromHex("#1C1C24");

    public TimeSpan NextTick;

    [DataField]
    public TimeSpan TickDelay = TimeSpan.FromSeconds(1);
}

/// <summary>cloak/godslayer: раз в 10 минут поднимает носителя из крита, вылечив 500 урона (ушибы, ожоги, удушье).</summary>
[RegisterComponent]
public sealed partial class IcemoonGodslayerComponent : Component
{
    [DataField]
    public float HealAmount = 500f;

    [DataField]
    public TimeSpan Cooldown = TimeSpan.FromMinutes(10);

    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Imperial/Icemoon/ratvar_attack.ogg");

    public TimeSpan NextUse;
}

[RegisterComponent]
public sealed partial class IcemoonGodslayerWearerComponent : Component
{
    public EntityUid Armor;
}

public sealed class IcemoonCurseSystem : EntitySystem
{
    private static readonly ProtoId<DamageGroupPrototype>[] HealOrder = { "Brute", "Burn", "Airloss" };

    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly DamageableSystem _damageable = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly AudioSystem _audio = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly SharedContainerSystem _container = default!;
    [Dependency] private readonly ExamineSystemShared _examine = default!;
    [Dependency] private readonly SharedVisualBodySystem _visualBody = default!;

    private static readonly ProtoId<DamageTypePrototype> BluntDamageType = "Blunt";
    private static readonly ProtoId<DamageTypePrototype> HeatDamageType = "Heat";

    private const float InDarknessRange = 10f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<IcemoonShadowCursedComponent, MapInitEvent>(OnCursedInit);
        SubscribeLocalEvent<IcemoonShadowCursedComponent, ComponentStartup>(OnCursedStartup);
        SubscribeLocalEvent<IcemoonShadowCursedComponent, DamageModifyEvent>(OnCursedDamage);

        SubscribeLocalEvent<IcemoonGodslayerComponent, GotEquippedEvent>(OnEquipped);
        SubscribeLocalEvent<IcemoonGodslayerComponent, GotUnequippedEvent>(OnUnequipped);
        SubscribeLocalEvent<IcemoonGodslayerComponent, ExaminedEvent>(OnGodslayerExamined);
        SubscribeLocalEvent<IcemoonGodslayerWearerComponent, MobStateChangedEvent>(OnWearerState);
    }

    #region Тень

    /// <summary>Превратить в тень (кристалл воскрешения).</summary>
    public void Curse(EntityUid uid)
    {
        EnsureComp<IcemoonShadowCursedComponent>(uid);
    }

    private void OnCursedInit(Entity<IcemoonShadowCursedComponent> ent, ref MapInitEvent args) => ApplyLook(ent);

    private void OnCursedStartup(Entity<IcemoonShadowCursedComponent> ent, ref ComponentStartup args) => ApplyLook(ent);

    private void ApplyLook(Entity<IcemoonShadowCursedComponent> ent)
    {
        EnsureComp<ImperialNightVisionComponent>(ent);
        if (!TryComp<HumanoidProfileComponent>(ent, out var profile))
            return;

        _visualBody.ApplyProfile(ent, new OrganProfileData
        {
            Sex = profile.Sex,
            SkinColor = ent.Comp.SkinColor,
            EyeColor = Color.Black,
        });
    }

    private void OnCursedDamage(Entity<IcemoonShadowCursedComponent> ent, ref DamageModifyEvent args)
    {
        if (!args.Damage.DamageDict.ContainsKey(HeatDamageType))
            return;

        var modifier = new DamageModifierSet { Coefficients = { ["Heat"] = ent.Comp.BurnModifier } };
        args.Damage = DamageSpecifier.ApplyModifierSet(args.Damage, modifier);
    }

    /// <summary>get_lumcount: клетка тёмная, если рядом нет включённого света в его радиусе (как у никтофобии).</summary>
    private bool InDarkness(EntityUid mob)
    {
        var coords = Transform(mob).Coordinates;
        foreach (var light in _lookup.GetEntitiesInRange<PointLightComponent>(coords, InDarknessRange, LookupFlags.Uncontained | LookupFlags.Contained))
        {
            if (!light.Comp.Enabled || light.Comp.Energy <= 0.1f)
                continue;

            var lightCoords = Transform(light).Coordinates;
            if (!lightCoords.TryDistance(EntityManager, coords, out var distance) || distance > light.Comp.Radius * 0.6f)
                continue;

            if (_container.IsEntityOrParentInContainer(light) || _examine.InRangeUnOccluded(light, mob, light.Comp.Radius))
                return false;
        }

        return true;
    }

    #endregion

    #region Godslayer

    private void OnEquipped(Entity<IcemoonGodslayerComponent> ent, ref GotEquippedEvent args)
    {
        if ((args.SlotFlags & SlotFlags.OUTERCLOTHING) == 0)
            return;
        EnsureComp<IcemoonGodslayerWearerComponent>(args.EquipTarget).Armor = ent;
    }

    private void OnUnequipped(Entity<IcemoonGodslayerComponent> ent, ref GotUnequippedEvent args)
    {
        if (TryComp<IcemoonGodslayerWearerComponent>(args.EquipTarget, out var wearer) && wearer.Armor == ent.Owner)
            RemComp<IcemoonGodslayerWearerComponent>(args.EquipTarget);
    }

    private void OnGodslayerExamined(Entity<IcemoonGodslayerComponent> ent, ref ExaminedEvent args)
    {
        var left = ent.Comp.NextUse - _timing.CurTime;
        if (left > TimeSpan.Zero && Transform(ent).ParentUid == args.Examiner)
            args.PushMarkup(Loc.GetString("icemoon-godslayer-cooldown", ("seconds", (int) left.TotalSeconds)));
    }

    /// <summary>resurrect(): переход в крит (не в смерть) при готовом эффекте.</summary>
    private void OnWearerState(Entity<IcemoonGodslayerWearerComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Critical || !TryComp<IcemoonGodslayerComponent>(ent.Comp.Armor, out var armor))
            return;

        var now = _timing.CurTime;
        if (now < armor.NextUse)
            return;
        armor.NextUse = now + armor.Cooldown;

        // heal_ordered_damage: сначала ушибы, потом ожоги, потом удушье.
        var remaining = armor.HealAmount;
        foreach (var groupId in HealOrder)
        {
            if (remaining <= 0)
                break;
            var group = _proto.Index(groupId);
            var current = 0f;
            var damage = _damageable.GetAllDamage(ent.Owner);
            foreach (var type in group.DamageTypes)
                current += damage.DamageDict.GetValueOrDefault(type).Float();

            var heal = MathF.Min(current, remaining);
            if (heal <= 0)
                continue;
            _damageable.HealEvenly(ent.Owner, FixedPoint2.New(heal), groupId);
            remaining -= heal;
        }

        _popup.PopupEntity(Loc.GetString("icemoon-godslayer-revive", ("user", ent.Owner)), ent, PopupType.Large);
        _audio.PlayPvs(armor.Sound, ent);
    }

    #endregion

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;

        var query = EntityQueryEnumerator<IcemoonShadowCursedComponent>();
        while (query.MoveNext(out var uid, out var curse))
        {
            if (now < curse.NextTick)
                continue;
            curse.NextTick = now + curse.TickDelay;

            if (_container.IsEntityOrParentInContainer(uid))
                continue;

            if (!InDarkness(uid))
            {
                var burn = new DamageSpecifier();
                burn.DamageDict[BluntDamageType] = curse.LightDamage;
                burn.DamageDict[HeatDamageType] = curse.LightDamage;
                _damageable.TryChangeDamage(uid, burn, true);
                continue;
            }

            _damageable.HealEvenly(uid, FixedPoint2.New(curse.DarkHeal), "Brute");
            _damageable.HealEvenly(uid, FixedPoint2.New(curse.DarkHeal), "Burn");
        }
    }
}
