using System.Linq;
using Content.Server.Stack;
using Content.Shared.Destructible;
using Content.Shared.DoAfter;
using Content.Shared.Imperial.Statues;
using Content.Shared.Interaction;
using Content.Shared.Materials;
using Content.Shared.Popups;
using Content.Shared.Tools.Systems;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server.Imperial.Statues;

/// <summary>
/// Скульптура TG (code/modules/art/statues.dm): блок из 5 листов материала, зубило, готовые статуи по материалу
/// и статуи по образцу.
/// </summary>
public sealed class ImperialStatuesSystem : EntitySystem
{
    [Dependency] private readonly IComponentFactory _factory = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly SharedContainerSystem _container = default!;
    [Dependency] private readonly SharedDoAfterSystem _doAfter = default!;
    [Dependency] private readonly MetaDataSystem _meta = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedToolSystem _tool = default!;
    [Dependency] private readonly StackSystem _stack = default!;

    private const string WeldingQuality = "Welding";
    private static readonly VerbCategory SculptCategory = new("imperial-statue-verb-category", "/Textures/Imperial/Statues/statue.rsi/block.png");
    private static readonly EntProtoId CustomStatue = "ImperialStatueCustom";

    /// <summary>usesound зубила и звук каждого 4-го шага (SCULPT_SOUND_INCREMENT).</summary>
    private static readonly SoundSpecifier ChiselSound = new SoundCollectionSpecifier("ImperialChisel");
    private static readonly SoundSpecifier BreakStone = new SoundPathSpecifier("/Audio/Imperial/Statues/break_stone.ogg");
    private const int SoundIncrement = 4;

    /// <summary>ICON_SIZE_Y: число шагов резьбы — статуя проявляется по строкам.</summary>
    private const int Steps = 32;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ImperialChiselComponent, AfterInteractEvent>(OnChiselInteract);
        SubscribeLocalEvent<ImperialChiselComponent, ImperialSculptDoAfterEvent>(OnSculptStep);
        SubscribeLocalEvent<ImperialCarvingBlockComponent, GetVerbsEvent<Verb>>(OnBlockVerbs);
        SubscribeLocalEvent<ImperialStatueComponent, InteractUsingEvent>(OnStatueInteract);
        SubscribeLocalEvent<ImperialStatueComponent, ImperialStatueSliceDoAfterEvent>(OnSliced);
        SubscribeLocalEvent<ImperialStatueComponent, DestructionEventArgs>(OnDestroyed);
    }

    #region Зубило

    /// <summary>
    /// interact_with_atom(): удар по блоку выбирает его, удар по чему угодно ещё — выбирает образец,
    /// повторный удар по блоку начинает резьбу.
    /// </summary>
    private void OnChiselInteract(Entity<ImperialChiselComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || args.Target is not { } target)
            return;

        var chisel = ent.Comp;
        if (chisel.Sculpting)
        {
            args.Handled = true;
            return;
        }

        if (TryComp<ImperialCarvingBlockComponent>(target, out var block))
        {
            if (!args.CanReach)
                return;
            args.Handled = true;

            if (block.Completion > 0)
            {
                // Кто-то уже начал — просто заканчиваем.
                SetBlock(ent, target, args.User, true);
                StartSculpting(ent, args.User);
            }
            else if (chisel.PreparedBlock == target && (block.Target != null || block.Preset != null))
            {
                StartSculpting(ent, args.User);
            }
            else if (chisel.PreparedBlock == null)
            {
                SetBlock(ent, target, args.User, false);
            }
            else if (chisel.PreparedBlock == target)
            {
                _popup.PopupEntity(Loc.GetString("imperial-statue-pick-preset"), args.User, args.User);
            }
            return;
        }

        // ranged_interact_with_atom: выбрать образец можно и издалека.
        if (chisel.PreparedBlock is not { } prepared || !TryComp<ImperialCarvingBlockComponent>(prepared, out var preparedBlock) || preparedBlock.Completion > 0)
            return;
        args.Handled = true;
        SetTarget((prepared, preparedBlock), target, args.User);
    }

    private void SetBlock(Entity<ImperialChiselComponent> chisel, EntityUid block, EntityUid user, bool silent)
    {
        chisel.Comp.PreparedBlock = block;
        chisel.Comp.TrackedUser = user;
        if (!silent)
            _popup.PopupEntity(Loc.GetString("imperial-statue-select-target"), user, user);
    }

    /// <summary>is_viable_target() и set_target().</summary>
    private void SetTarget(Entity<ImperialCarvingBlockComponent> block, EntityUid target, EntityUid user)
    {
        if (_container.IsEntityInContainer(target) || MetaData(target).EntityPrototype is not { } proto)
        {
            _popup.PopupEntity(Loc.GetString("imperial-statue-no-target"), user, user);
            return;
        }

        if (HasComp<ImperialCustomStatueComponent>(target) && TryComp<ImperialCustomStatueComponent>(target, out var original))
        {
            // Копия статуи — по её образцу.
            block.Comp.Target = original.Source is { } source ? GetEntity(source) : null;
            block.Comp.TargetPrototype = original.Model;
        }
        else
        {
            block.Comp.Target = target;
            block.Comp.TargetPrototype = proto.ID;
        }

        block.Comp.TargetName = Name(target);
        block.Comp.Preset = null;
        _popup.PopupEntity(Loc.GetString("imperial-statue-target-set", ("target", block.Comp.TargetName)), user, user);
    }

    /// <summary>show_generic_statues_prompt(): готовые статуи из материала блока — пунктами меню.</summary>
    private void OnBlockVerbs(Entity<ImperialCarvingBlockComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || ent.Comp.Completion > 0)
            return;
        if (args.Using is not { } used || !TryComp<ImperialChiselComponent>(used, out var chisel) || chisel.Sculpting)
            return;

        var user = args.User;
        var block = ent;
        var presets = PossibleStatues(ent.Comp.Material).ToList();
        if (presets.Count == 0)
            return;

        foreach (var preset in presets)
        {
            var id = preset.ID;
            args.Verbs.Add(new Verb
            {
                Text = preset.Name,
                Category = SculptCategory,
                Act = () =>
                {
                    SetBlock((used, chisel), block, user, true);
                    block.Comp.Preset = id;
                    block.Comp.Target = null;
                    block.Comp.TargetPrototype = null;
                    _popup.PopupEntity(Loc.GetString("imperial-statue-preset-set", ("statue", preset.Name)), user, user);
                },
            });
        }
    }

    /// <summary>get_possible_statues(): статуи из того же материала.</summary>
    private IEnumerable<EntityPrototype> PossibleStatues(ProtoId<MaterialPrototype> material)
    {
        foreach (var proto in _proto.EnumeratePrototypes<EntityPrototype>())
        {
            if (proto.Abstract || proto.HideSpawnMenu)
                continue;
            if (!proto.TryGetComponent<ImperialStatueComponent>(out var statue, _factory) || statue.Uncarveable || statue.Material != material)
                continue;
            if (proto.TryGetComponent<ImperialCarvingBlockComponent>(out _, _factory) || proto.TryGetComponent<ImperialCustomStatueComponent>(out _, _factory))
                continue;
            yield return proto;
        }
    }

    private void StartSculpting(Entity<ImperialChiselComponent> chisel, EntityUid user)
    {
        if (chisel.Comp.PreparedBlock is not { } block)
            return;

        _popup.PopupEntity(Loc.GetString("imperial-statue-sculpting"), user, user);
        _audio.PlayPvs(ChiselSound, chisel);
        chisel.Comp.Sculpting = true;
        chisel.Comp.Step = 0;
        NextStep(chisel, user, block);
    }

    /// <summary>sculpting_period: шаг ≈ 1/32 полного времени.</summary>
    private void NextStep(Entity<ImperialChiselComponent> chisel, EntityUid user, EntityUid block)
    {
        var period = chisel.Comp.SculptingTime / Steps;
        var doAfter = new DoAfterArgs(EntityManager, user, period, new ImperialSculptDoAfterEvent(), chisel, target: block, used: chisel)
        {
            BreakOnMove = true,
            BreakOnDropItem = true,
            NeedHand = true,
            BreakOnHandChange = true,
        };
        if (!_doAfter.TryStartDoAfter(doAfter))
            StopSculpting(chisel, false);
    }

    private void OnSculptStep(Entity<ImperialChiselComponent> ent, ref ImperialSculptDoAfterEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;

        if (args.Cancelled || args.Target is not { } target || !TryComp<ImperialCarvingBlockComponent>(target, out var block))
        {
            StopSculpting(ent, false);
            return;
        }

        ent.Comp.Step++;
        if (ent.Comp.Step % SoundIncrement == 0)
            _audio.PlayPvs(BreakStone, target, AudioParams.Default.WithVolume(-3f));

        block.Completion = Math.Min(1f, block.Completion + 1f / Steps);
        Dirty(target, block);

        if (block.Completion < 1f - 0.0001f)
        {
            NextStep(ent, args.User, target);
            return;
        }

        CreateStatue((target, block));
        _popup.PopupEntity(Loc.GetString("imperial-statue-finished"), args.User, args.User);
        StopSculpting(ent, true);
    }

    /// <summary>stop_sculpting().</summary>
    private void StopSculpting(Entity<ImperialChiselComponent> chisel, bool silent)
    {
        chisel.Comp.Sculpting = false;
        if (chisel.Comp.PreparedBlock is { } block && TryComp<ImperialCarvingBlockComponent>(block, out var comp) && comp.Completion == 0)
        {
            comp.Target = null;
            comp.TargetPrototype = null;
            comp.Preset = null;
        }

        if (!silent && chisel.Comp.TrackedUser is { } user)
            _popup.PopupEntity(Loc.GetString("imperial-statue-cancelled"), user, user);

        chisel.Comp.PreparedBlock = null;
        chisel.Comp.TrackedUser = null;
    }

    /// <summary>create_statue().</summary>
    private void CreateStatue(Entity<ImperialCarvingBlockComponent> block)
    {
        var coords = Transform(block).Coordinates;
        if (block.Comp.Preset is { } preset)
        {
            Spawn(preset, coords);
        }
        else if (block.Comp.TargetPrototype is { } model)
        {
            var statue = Spawn(CustomStatue, coords);
            var custom = EnsureComp<ImperialCustomStatueComponent>(statue);
            custom.Source = block.Comp.Target is { } source && !TerminatingOrDeleted(source) ? GetNetEntity(source) : null;
            custom.Model = model;
            custom.Color = _proto.Index(block.Comp.Material).Color;
            Dirty(statue, custom);

            EnsureComp<ImperialStatueComponent>(statue).Material = block.Comp.Material;
            _meta.SetEntityName(statue, Loc.GetString("imperial-statue-custom-name", ("target", block.Comp.TargetName)));
            _meta.SetEntityDescription(statue, Loc.GetString("imperial-statue-custom-desc", ("target", block.Comp.TargetName)));
        }
        else
        {
            return;
        }

        QueueDel(block);
    }

    #endregion

    #region Статуи

    /// <summary>attackby(): сваркой статуя разрезается на листы.</summary>
    private void OnStatueInteract(Entity<ImperialStatueComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || ent.Comp.Material == null || !_tool.HasQuality(args.Used, WeldingQuality))
            return;

        _popup.PopupEntity(Loc.GetString("imperial-statue-slicing"), args.User, args.User);
        args.Handled = _tool.UseTool(args.Used, args.User, ent, ent.Comp.StatueInteractDoAfterDelay, WeldingQuality, new ImperialStatueSliceDoAfterEvent(), fuel: 1);
    }

    private void OnSliced(Entity<ImperialStatueComponent> ent, ref ImperialStatueSliceDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;
        args.Handled = true;
        DropSheets(ent, 0);
        QueueDel(ent);
    }

    /// <summary>atom_deconstruct(disassembled = FALSE): разбитая статуя теряет 2 листа.</summary>
    private void OnDestroyed(Entity<ImperialStatueComponent> ent, ref DestructionEventArgs args)
    {
        DropSheets(ent, -2);
    }

    private void DropSheets(Entity<ImperialStatueComponent> ent, int modifier)
    {
        if (ent.Comp.Material is not { } material || !_proto.TryIndex(material, out var proto) || proto.StackEntity is not { } stack)
            return;

        var amount = ent.Comp.Sheets + modifier;
        if (amount > 0)
            _stack.SpawnMultipleAtPosition(stack, amount, Transform(ent).Coordinates);
    }

    #endregion
}
