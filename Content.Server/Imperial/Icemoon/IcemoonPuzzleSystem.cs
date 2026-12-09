using System.Text;
using Content.Server.Administration;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Examine;
using Content.Shared.Imperial.Lavaland;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Physics.Events;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.Imperial.Icemoon;

/// <summary>/obj/item/keycard: puzzle_id ключа.</summary>
[RegisterComponent]
public sealed partial class IcemoonKeycardComponent : Component
{
    [DataField(required: true)]
    public string Id = string.Empty;
}

/// <summary>/obj/machinery/door/puzzle/keycard: открывается подходящей ключ-картой и больше не закрывается.</summary>
[RegisterComponent]
public sealed partial class IcemoonPuzzleDoorComponent : Component
{
    [DataField(required: true)]
    public string Id = string.Empty;

    public bool Opened;
}

/// <summary>/obj/machinery/puzzle/keycardpad и password/pin: по решению срабатывают цели с тем же id в этом же гриде.</summary>
[RegisterComponent]
public sealed partial class IcemoonPuzzlePadComponent : Component
{
    [DataField(required: true)]
    public string Id = string.Empty;

    /// <summary>password/pin: 6 случайных цифр, у каждой цифры свой цвет.</summary>
    [DataField]
    public int PinLength;

    [DataField]
    public SoundSpecifier SwipeSound = new SoundPathSpecifier("/Audio/Imperial/Icemoon/card_slide.ogg");

    [DataField]
    public SoundSpecifier SuccessSound = new SoundPathSpecifier("/Audio/Effects/beep1.ogg");

    public bool Used;
    public string Password = string.Empty;
    public Dictionary<char, Color> DigitColors = new();

    [DataField]
    public float PadActivateRange = 2f;
}

public enum IcemoonPuzzleTargetMode : byte
{
    /// <summary>puzzle_blockade: исчезает.</summary>
    Delete,
    /// <summary>puzzle_poddoor_open: гермодверь открывается.</summary>
    Open,
}

[RegisterComponent]
public sealed partial class IcemoonPuzzleTargetComponent : Component
{
    [DataField(required: true)]
    public string Id = string.Empty;

    [DataField]
    public IcemoonPuzzleTargetMode Mode = IcemoonPuzzleTargetMode.Open;
}

/// <summary>/obj/effect/decal/puzzle_dots: доска с цветными точками — порядок цветов PIN-кода.</summary>
[RegisterComponent]
public sealed partial class IcemoonPuzzleDotsComponent : Component
{
    [DataField(required: true)]
    public string Id = string.Empty;

    public string? Colors;
}

/// <summary>/obj/effect/decal/cleanable/crayon/puzzle/pin: цифра PIN-кода, нарисованная её цветом.</summary>
[RegisterComponent]
public sealed partial class IcemoonPuzzleDigitComponent : Component
{
    [DataField(required: true)]
    public string Id = string.Empty;

    public bool Linked;
}

/// <summary>/obj/item/pressure_plate/hologrid: голобокс на сетке открывает тайник с наградой.</summary>
[RegisterComponent]
public sealed partial class IcemoonHologridComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Reward;

    public bool Claimed;

    [DataField]
    public TimeSpan HologridCollideDelay = TimeSpan.FromSeconds(1.5);
}

[RegisterComponent]
public sealed partial class IcemoonHoloboxComponent : Component;

public sealed class IcemoonPuzzleSystem : EntitySystem
{
    private static readonly Color[] PinColors =
    {
        Color.White, Color.Black, Color.Red, Color.Green, Color.Blue, Color.Yellow,
        Color.FromHex("#FF8000"), Color.FromHex("#8B4513"), Color.Gray, Color.Purple,
    };

    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly AudioSystem _audio = default!;
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;
    [Dependency] private readonly SharedDoorSystem _door = default!;
    [Dependency] private readonly QuickDialogSystem _dialog = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    private readonly List<(TimeSpan At, EntityUid Box)> _burning = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<IcemoonPuzzleDoorComponent, InteractUsingEvent>(OnDoorInteract);
        SubscribeLocalEvent<IcemoonPuzzlePadComponent, MapInitEvent>(OnPadInit);
        SubscribeLocalEvent<IcemoonPuzzlePadComponent, InteractUsingEvent>(OnPadInteract);
        SubscribeLocalEvent<IcemoonPuzzlePadComponent, ActivateInWorldEvent>(OnPadActivate);
        SubscribeLocalEvent<IcemoonPuzzleDotsComponent, ExaminedEvent>(OnDotsExamined);
        SubscribeLocalEvent<IcemoonHologridComponent, StartCollideEvent>(OnHologridCollide);
        SubscribeLocalEvent<IcemoonHologridComponent, ExaminedEvent>(OnHologridExamined);
    }

    #region Ключ-карты

    private void OnDoorInteract(Entity<IcemoonPuzzleDoorComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<IcemoonKeycardComponent>(args.Used, out var key))
            return;
        args.Handled = true;

        if (ent.Comp.Opened)
            return;

        if (key.Id != ent.Comp.Id)
        {
            _popup.PopupEntity(Loc.GetString("icemoon-puzzle-wrong-key", ("door", ent.Owner)), ent, args.User);
            return;
        }

        ent.Comp.Opened = true;
        OpenDoor(ent);
    }

    private void OpenDoor(EntityUid uid)
    {
        if (TryComp<DoorComponent>(uid, out var door) && door.State == DoorState.Closed)
            _door.StartOpening(uid, door);
    }

    #endregion

    #region Панели

    private void OnPadInit(Entity<IcemoonPuzzlePadComponent> ent, ref MapInitEvent args)
    {
        _appearance.SetData(ent, MegafaunaVisuals.State, ent.Comp.PinLength > 0 ? "passpad0" : "keycardpad0");
        if (ent.Comp.PinLength <= 0)
            return;

        var password = new StringBuilder();
        for (var i = 0; i < ent.Comp.PinLength; i++)
            password.Append((char) ('0' + _random.Next(1, 10)));
        ent.Comp.Password = password.ToString();

        var colors = new List<Color>(PinColors);
        for (var digit = '0'; digit <= '9'; digit++)
        {
            var color = _random.Pick(colors);
            colors.Remove(color);
            ent.Comp.DigitColors[digit] = color;
        }
    }

    private void OnPadInteract(Entity<IcemoonPuzzlePadComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || ent.Comp.PinLength > 0 || ent.Comp.Used || !TryComp<IcemoonKeycardComponent>(args.Used, out var key))
            return;
        args.Handled = true;

        var correct = key.Id == ent.Comp.Id;
        _popup.PopupEntity(Loc.GetString(correct ? "icemoon-puzzle-card-correct" : "icemoon-puzzle-card-incorrect"), ent);
        _audio.PlayPvs(ent.Comp.SwipeSound, ent);
        if (correct)
            Complete(ent);
    }

    /// <summary>password/interact: окно ввода PIN-кода.</summary>
    private void OnPadActivate(Entity<IcemoonPuzzlePadComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || ent.Comp.PinLength <= 0 || ent.Comp.Used || !TryComp<ActorComponent>(args.User, out var actor))
            return;
        args.Handled = true;

        var user = args.User;
        _dialog.OpenDialog<string>(actor.PlayerSession, Loc.GetString("icemoon-puzzle-pin-title"), Loc.GetString("icemoon-puzzle-pin-prompt"),
            input =>
            {
                if (TerminatingOrDeleted(ent) || ent.Comp.Used)
                    return;
                if (!_transform.InRange(Transform(user).Coordinates, Transform(ent).Coordinates, ent.Comp.PadActivateRange))
                    return;

                var correct = input.Trim() == ent.Comp.Password;
                _popup.PopupEntity(Loc.GetString(correct ? "icemoon-puzzle-pin-correct" : "icemoon-puzzle-pin-incorrect"), ent);
                if (correct)
                    Complete(ent);
            });
    }

    /// <summary>on_puzzle_complete: цели с тем же id в гриде срабатывают.</summary>
    private void Complete(Entity<IcemoonPuzzlePadComponent> ent)
    {
        ent.Comp.Used = true;
        _appearance.SetData(ent, MegafaunaVisuals.State, ent.Comp.PinLength > 0 ? "passpad1" : "keycardpad1");
        _audio.PlayPvs(ent.Comp.SuccessSound, ent);

        var grid = Transform(ent).GridUid;
        var query = EntityQueryEnumerator<IcemoonPuzzleTargetComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var target, out var xform))
        {
            if (xform.GridUid != grid || target.Id != ent.Comp.Id)
                continue;

            if (target.Mode == IcemoonPuzzleTargetMode.Delete)
                QueueDel(uid);
            else
                OpenDoor(uid);
        }
    }

    private Entity<IcemoonPuzzlePadComponent>? FindPad(EntityUid near, string id)
    {
        var grid = Transform(near).GridUid;
        var query = EntityQueryEnumerator<IcemoonPuzzlePadComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var pad, out var xform))
        {
            if (xform.GridUid == grid && pad.Id == id && pad.Password.Length > 0)
                return (uid, pad);
        }
        return null;
    }

    private void OnDotsExamined(Entity<IcemoonPuzzleDotsComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Colors == null && FindPad(ent, ent.Comp.Id) is { } pad)
        {
            var dots = new StringBuilder();
            foreach (var digit in pad.Comp.Password)
                dots.Append($"[color={pad.Comp.DigitColors[digit].ToHex()}]●[/color] ");
            ent.Comp.Colors = dots.ToString().TrimEnd();
        }

        if (ent.Comp.Colors != null)
            args.PushMarkup(Loc.GetString("icemoon-puzzle-dots", ("dots", ent.Comp.Colors)));
    }

    #endregion

    #region Голосетка

    private void OnHologridCollide(Entity<IcemoonHologridComponent> ent, ref StartCollideEvent args)
    {
        if (ent.Comp.Claimed || !HasComp<IcemoonHoloboxComponent>(args.OtherEntity))
            return;

        ent.Comp.Claimed = true;
        var box = args.OtherEntity;
        _transform.AnchorEntity(box);
        _appearance.SetData(box, MegafaunaVisuals.State, "laserbox_burn");
        _appearance.SetData(ent, MegafaunaVisuals.State, "lasergrid_full");
        Spawn(ent.Comp.Reward, Transform(ent).Coordinates);
        _burning.Add((_timing.CurTime + ent.Comp.HologridCollideDelay, box));
    }

    private void OnHologridExamined(Entity<IcemoonHologridComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Claimed)
            args.PushMarkup(Loc.GetString("icemoon-puzzle-hologrid-spent"));
    }

    #endregion

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_burning.Count > 0)
        {
            var now = _timing.CurTime;
            _burning.RemoveAll(b =>
            {
                if (now < b.At)
                    return false;
                QueueDel(b.Box);
                return true;
            });
        }

        // crayon/puzzle/pin/MatchedLinks: цифра берётся из PIN-кода и красится его цветом.
        var digits = EntityQueryEnumerator<IcemoonPuzzleDigitComponent>();
        while (digits.MoveNext(out var uid, out var digit))
        {
            if (digit.Linked)
                continue;
            digit.Linked = true;
            if (FindPad(uid, digit.Id) is not { } pad)
                continue;

            var c = _random.Pick(pad.Comp.Password.ToCharArray());
            _appearance.SetData(uid, MegafaunaVisuals.State, c.ToString());
            _appearance.SetData(uid, MegafaunaVisuals.Color, pad.Comp.DigitColors[c]);
        }
    }
}
