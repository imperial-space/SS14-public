using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Content.Server.Cargo.Systems;
using Content.Server.Imperial.Cargo;
using Content.Server.Station.Systems;
using Content.Shared.Cargo.Components;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Imperial.Art;
using Content.Shared.Imperial.Painting;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Mind;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Content.Shared.Tools;
using Content.Shared.Tools.Systems;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Content.Shared.Cargo.Prototypes;

namespace Content.Server.Imperial.Painting;

/// <summary>
/// Живопись TG (code/modules/art/paintings.dm): холсты, мольберт, палитра, рамки с меценатством
/// и архив картин между сменами (SSpersistent_paintings).
/// </summary>
public sealed partial class ImperialPaintingSystem : EntitySystem
{
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly CargoSystem _cargo = default!;
    [Dependency] private readonly ImperialBankSystem _bank = default!;
    [Dependency] private readonly ImperialPaintingToolsSystem _tools = default!;
    [Dependency] private readonly MetaDataSystem _meta = default!;
    [Dependency] private readonly SharedContainerSystem _container = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedInteractionSystem _interaction = default!;
    [Dependency] private readonly SharedMindSystem _mind = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedToolSystem _tool = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly StationSystem _station = default!;
    [Dependency] private readonly TagSystem _tag = default!;
    [Dependency] private readonly UserInterfaceSystem _ui = default!;

    private static readonly ProtoId<TagPrototype> WallTag = "Wall";
    private static readonly ProtoId<TagPrototype> WriteTag = "Write";
    private static readonly ProtoId<ToolQualityPrototype> CuttingQuality = "Cutting";
    private static readonly ProtoId<ToolQualityPrototype> ScrewingQuality = "Screwing";

    /// <summary>MAX_NAME_LEN.</summary>
    private const int MaxTitleLength = 42;

    /// <summary>CURATOR_PERCENTILE_CUT и SERVICE_PERCENTILE_CUT.</summary>
    private const float CuratorCut = 0.225f;
    private const float ServiceCut = 0.125f;

    private const string CuratorJob = "Librarian";

    private static readonly ProtoId<CargoAccountPrototype> ServiceCargoAccount = "Service";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ImperialCanvasComponent, MapInitEvent>(OnCanvasMapInit);
        SubscribeLocalEvent<ImperialCanvasComponent, UseInHandEvent>(OnCanvasUse);
        SubscribeLocalEvent<ImperialCanvasComponent, InteractUsingEvent>(OnCanvasInteract);
        SubscribeCanvasMessages<ImperialCanvasComponent>();

        SubscribeLocalEvent<ImperialPaintingFrameComponent, ComponentInit>(OnFrameInit);
        SubscribeLocalEvent<ImperialPaintingFrameComponent, MapInitEvent>(OnFrameMapInit);
        SubscribeLocalEvent<ImperialPaintingFrameComponent, InteractUsingEvent>(OnFrameInteract);
        SubscribeLocalEvent<ImperialPaintingFrameComponent, ActivateInWorldEvent>(OnFrameActivate);
        SubscribeLocalEvent<ImperialPaintingFrameComponent, EntRemovedFromContainerMessage>(OnFrameRemoved);
        SubscribeLocalEvent<ImperialPaintingFrameComponent, ExaminedEvent>(OnFrameExamined);
        SubscribeCanvasMessages<ImperialPaintingFrameComponent>();

        SubscribeLocalEvent<ImperialPaintingFrameItemComponent, AfterInteractEvent>(OnFrameItemAfterInteract);
        SubscribeLocalEvent<ImperialEaselComponent, InteractUsingEvent>(OnEaselInteract);

        InitializeArchive();
    }

    private void SubscribeCanvasMessages<T>() where T : IComponent
    {
        SubscribeLocalEvent<T, ImperialCanvasPaintMessage>((uid, _, args) => OnPaint(uid, args));
        SubscribeLocalEvent<T, ImperialCanvasFillMessage>((uid, _, args) => OnFill(uid, args));
        SubscribeLocalEvent<T, ImperialCanvasSelectColorMessage>((uid, _, args) => OnSelectColor(uid, args));
        SubscribeLocalEvent<T, ImperialCanvasPaletteMessage>((uid, _, args) => OnPalette(uid, args));
        SubscribeLocalEvent<T, ImperialCanvasFinalizeMessage>((uid, _, args) => OnFinalize(uid, args));
        SubscribeLocalEvent<T, ImperialCanvasRenameMessage>((uid, _, args) => OnRename(uid, args));
        SubscribeLocalEvent<T, ImperialCanvasPatronMessage>((uid, _, args) => OnPatron(uid, args));
        SubscribeLocalEvent<T, ImperialCanvasFrameMessage>((uid, _, args) => OnFrameChoice(uid, args));
    }

    #region Холст

    private void OnCanvasMapInit(Entity<ImperialCanvasComponent> ent, ref MapInitEvent args)
    {
        var size = ent.Comp.Width * ent.Comp.Height;
        if (ent.Comp.Pixels.Count != size)
            ent.Comp.Pixels = Enumerable.Repeat(ent.Comp.CanvasColor, size).ToList();
        if (ent.Comp.Title == string.Empty)
            ent.Comp.Title = Loc.GetString(ImperialPaintingToolsSystem.DefaultTitle);
        Dirty(ent);
    }

    /// <summary>attack_self(): открыть холст.</summary>
    private void OnCanvasUse(Entity<ImperialCanvasComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        OpenUi(ent, args.User);
    }

    /// <summary>item_interaction(): любым предметом по холсту — открыть его.</summary>
    private void OnCanvasInteract(Entity<ImperialCanvasComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || HasComp<ImperialEaselComponent>(args.Used))
            return;
        args.Handled = true;
        OpenUi(ent, args.User);
    }

    private void OpenUi(EntityUid host, EntityUid user)
    {
        _ui.OpenUi(host, ImperialCanvasUiKey.Key, user);
        UpdateUi(host);
    }

    private void UpdateUi(EntityUid host)
    {
        var canvas = CanvasOf(host);
        _ui.SetUiState(host, ImperialCanvasUiKey.Key,
            new ImperialCanvasUiState(canvas == null ? null : GetNetEntity(canvas.Value), HasComp<ImperialPaintingFrameComponent>(host)));
    }

    /// <summary>ui_host(): холст сам или холст в рамке.</summary>
    private Entity<ImperialCanvasComponent>? CanvasOf(EntityUid host)
    {
        if (TryComp<ImperialCanvasComponent>(host, out var canvas))
            return (host, canvas);

        if (_container.TryGetContainer(host, ImperialPaintingFrameComponent.ContainerId, out var container)
            && container.ContainedEntities.Count > 0
            && TryComp<ImperialCanvasComponent>(container.ContainedEntities[0], out var framed))
            return (container.ContainedEntities[0], framed);

        return null;
    }

    private bool CanEdit(EntityUid host, EntityUid user, out Entity<ImperialCanvasComponent> canvas, out ImperialPaintTool tool)
    {
        tool = default;
        canvas = default;
        if (CanvasOf(host) is not { } found || found.Comp.Finalized)
            return false;
        canvas = found;

        if (!_interaction.InRangeUnobstructed(user, host) || _tools.GetHeldTool(user, found.Comp) is not { } held)
            return false;
        tool = held;
        return true;
    }

    /// <summary>spriteEditorCommand transaction.</summary>
    private void OnPaint(EntityUid host, ImperialCanvasPaintMessage args)
    {
        if (!CanEdit(host, args.Actor, out var canvas, out var tool) || !ImperialPaintingToolsSystem.ColorAllowed(tool, args.Color))
            return;

        var color = args.Color.WithAlpha(1f);
        var changed = false;
        foreach (var index in args.Pixels.Take(canvas.Comp.Pixels.Count))
        {
            if (index < 0 || index >= canvas.Comp.Pixels.Count)
                continue;
            canvas.Comp.Pixels[index] = color;
            changed = true;
        }

        if (changed)
            AfterPainted(canvas, tool);
    }

    /// <summary>SPRITE_EDITOR_TOOL_BUCKET: заливка смежных клеток того же цвета.</summary>
    private void OnFill(EntityUid host, ImperialCanvasFillMessage args)
    {
        if (!CanEdit(host, args.Actor, out var canvas, out var tool) || !ImperialPaintingToolsSystem.ColorAllowed(tool, args.Color))
            return;

        var pixels = canvas.Comp.Pixels;
        if (args.Pixel < 0 || args.Pixel >= pixels.Count)
            return;

        var color = args.Color.WithAlpha(1f);
        var target = pixels[args.Pixel];
        if (target == color)
            return;

        var width = canvas.Comp.Width;
        var queue = new Queue<int>();
        queue.Enqueue(args.Pixel);
        pixels[args.Pixel] = color;
        Span<int> neighbors = stackalloc int[4];
        while (queue.TryDequeue(out var index))
        {
            var x = index % width;
            neighbors[0] = x > 0 ? index - 1 : -1;
            neighbors[1] = x < width - 1 ? index + 1 : -1;
            neighbors[2] = index - width;
            neighbors[3] = index + width;
            foreach (var next in neighbors)
            {
                if (next < 0 || next >= pixels.Count || pixels[next] != target)
                    continue;
                pixels[next] = color;
                queue.Enqueue(next);
            }
        }

        AfterPainted(canvas, tool);
    }

    private void AfterPainted(Entity<ImperialCanvasComponent> canvas, ImperialPaintTool tool)
    {
        // Смешанная техника, если рисовали разным.
        if (tool.Medium is { } medium)
        {
            var name = Loc.GetString(medium);
            canvas.Comp.Medium = canvas.Comp.Medium != string.Empty && canvas.Comp.Medium != name
                ? Loc.GetString("imperial-painting-medium-mixed")
                : name;
        }

        canvas.Comp.Used = true;
        Dirty(canvas);
    }

    private void OnSelectColor(EntityUid host, ImperialCanvasSelectColorMessage args)
    {
        if (CanvasOf(host) is not { } canvas || _hands.GetActiveItem(args.Actor) is not { } item)
            return;
        if (_tools.GetTool(item, canvas.Comp) is not { CanChangeColor: true })
            return;
        _tools.SetToolColor(item, args.Color);
    }

    private void OnPalette(EntityUid host, ImperialCanvasPaletteMessage args)
    {
        if (_hands.GetActiveItem(args.Actor) is not { } item || !TryComp<ImperialPaintPaletteComponent>(item, out var palette))
            return;

        if (args.Add)
        {
            if (palette.Colors.Count >= palette.MaxColors)
                return;
            palette.Colors.Add(args.Color.WithAlpha(1f));
        }
        else
        {
            if (args.Index < 0 || args.Index >= palette.Colors.Count)
                return;
            palette.Colors.RemoveAt(args.Index);
        }
        Dirty(item, palette);
    }

    /// <summary>finalize() и try_rename().</summary>
    private void OnFinalize(EntityUid host, ImperialCanvasFinalizeMessage args)
    {
        if (CanvasOf(host) is not { } canvas || canvas.Comp.Finalized || canvas.Comp.LoadedFromArchive)
            return;
        if (!_interaction.InRangeUnobstructed(args.Actor, host))
        {
            _popup.PopupEntity(Loc.GetString("imperial-painting-too-far"), args.Actor, args.Actor);
            return;
        }

        var title = SanitizeTitle(args.Title);
        Finalize(canvas, args.Actor, title, args.Sign);
        UpdateUi(host);
    }

    private void Finalize(Entity<ImperialCanvasComponent> canvas, EntityUid user, string? title, bool sign)
    {
        if (title != null)
            canvas.Comp.Title = title;

        canvas.Comp.Author = sign ? Name(user) : Loc.GetString("imperial-painting-anonymous");
        canvas.Comp.AuthorKey = TryComp<ActorComponent>(user, out var actor) ? actor.PlayerSession.Name : string.Empty;
        canvas.Comp.Date = DateTime.UtcNow.AddYears(ImperialPaintingYearOffset).ToString("dd.MM.yyyy HH:mm");
        canvas.Comp.Md5 = Hash(canvas.Comp);
        canvas.Comp.Finalized = true;
        Dirty(canvas);
        UpdateName(canvas);
    }

    /// <summary>STATION_YEAR_OFFSET.</summary>
    private const int ImperialPaintingYearOffset = 540;

    private string? SanitizeTitle(string title)
    {
        title = title.Trim();
        if (title.Length > MaxTitleLength)
            title = title.Substring(0, MaxTitleLength);
        return title == string.Empty ? null : title;
    }

    /// <summary>Переименовать безымянную картину в рамке ручкой (painting item_interaction с pen).</summary>
    private void OnRename(EntityUid host, ImperialCanvasRenameMessage args)
    {
        if (CanvasOf(host) is not { } canvas || canvas.Comp.LoadedFromArchive || !HasComp<ImperialPaintingFrameComponent>(host))
            return;
        if (canvas.Comp.Title != Loc.GetString(ImperialPaintingToolsSystem.DefaultTitle))
            return;
        if (_hands.GetActiveItem(args.Actor) is not { } pen || !_tag.HasTag(pen, WriteTag) || !_interaction.InRangeUnobstructed(args.Actor, host))
            return;
        if (SanitizeTitle(args.Title) is not { } title)
            return;

        canvas.Comp.Title = title;
        Dirty(canvas);
        UpdateName(canvas);
    }

    private void UpdateName(Entity<ImperialCanvasComponent> canvas)
    {
        if (canvas.Comp.Finalized)
            _meta.SetEntityName(canvas, Loc.GetString("imperial-painting-name", ("title", canvas.Comp.Title)));

        if (_container.TryGetContainingContainer(canvas.Owner, out var container) && HasComp<ImperialPaintingFrameComponent>(container.Owner))
            UpdateFrame(container.Owner);
    }

    /// <summary>get_data_string(): md5 по пикселям.</summary>
    private static string Hash(ImperialCanvasComponent canvas)
    {
        var data = new StringBuilder(canvas.Pixels.Count * 8);
        foreach (var pixel in canvas.Pixels)
            data.Append(pixel.ToHex().Substring(1).ToLowerInvariant());
        return Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(data.ToString()))).ToLowerInvariant();
    }

    #endregion

    #region Меценатство

    /// <summary>patron(): заплатить за картину в рамке.</summary>
    private void OnPatron(EntityUid host, ImperialCanvasPatronMessage args)
    {
        var user = args.Actor;
        if (!HasComp<ImperialPaintingFrameComponent>(host) || CanvasOf(host) is not { } canvas || !canvas.Comp.Finalized)
            return;
        if (!_interaction.InRangeUnobstructed(user, host))
            return;

        if (_bank.AccountOf(user) is not { } account)
        {
            _popup.PopupEntity(Loc.GetString("imperial-painting-patron-no-id"), user, user);
            return;
        }

        var amount = args.Amount;
        if (amount <= canvas.Comp.CreditValue)
        {
            _popup.PopupEntity(Loc.GetString("imperial-painting-patron-too-low", ("value", canvas.Comp.CreditValue)), user, user);
            return;
        }

        if (!_bank.Adjust(account, -amount, Loc.GetString("imperial-painting-patron-reason", ("title", canvas.Comp.Title))))
        {
            _popup.PopupEntity(Loc.GetString("imperial-painting-patron-poor"), user, user);
            return;
        }

        // Доля бюджету обслуживания.
        if (_station.GetOwningStation(host) is { } station && TryComp<StationBankAccountComponent>(station, out var bank))
            _cargo.UpdateBankAccount((station, bank), (int) (amount * ServiceCut), ServiceCargoAccount);

        // Доля библиотекарям (кураторам), если меценат не один из них.
        var curators = _bank.Accounts.Values.Where(a => a.Job == CuratorJob && a != account).ToList();
        if (curators.Count > 0)
        {
            var cut = (int) MathF.Round(amount * CuratorCut / curators.Count);
            if (cut > 0)
            {
                foreach (var curator in curators)
                {
                    _bank.Adjust(curator, cut, Loc.GetString("imperial-painting-patron-cut-reason"));
                    _bank.CardTalk(curator, Loc.GetString("imperial-painting-patron-cut", ("balance", curator.Balance)));
                }
            }
        }

        canvas.Comp.Patron = Name(user);
        canvas.Comp.PatronKey = TryComp<ActorComponent>(user, out var actor) ? actor.PlayerSession.Name : string.Empty;
        canvas.Comp.CreditValue = amount;
        canvas.Comp.LastPatron = _mind.GetMind(user);
        Dirty(canvas);
        UpdateFrame(host);
        _popup.PopupEntity(Loc.GetString("imperial-painting-patron-thanks"), user, user);
    }

    /// <summary>select_new_frame(): только последний меценат и только доступные по вкладу рамки.</summary>
    private void OnFrameChoice(EntityUid host, ImperialCanvasFrameMessage args)
    {
        if (!HasComp<ImperialPaintingFrameComponent>(host) || CanvasOf(host) is not { } canvas)
            return;
        if (canvas.Comp.LastPatron == null || _mind.GetMind(args.Actor) != canvas.Comp.LastPatron || !_interaction.InRangeUnobstructed(args.Actor, host))
            return;
        if (!ImperialPainting.FrameTypes.Any(f => f.Type == args.Frame && f.Cost <= canvas.Comp.CreditValue))
            return;

        canvas.Comp.FrameType = args.Frame;
        Dirty(canvas);
        _popup.PopupEntity(Loc.GetString("imperial-painting-frame-set", ("frame", Loc.GetString($"imperial-painting-frame-{args.Frame}"))), host, args.Actor);
    }

    #endregion

    #region Рамка

    private void OnFrameInit(Entity<ImperialPaintingFrameComponent> ent, ref ComponentInit args)
    {
        _container.EnsureContainer<ContainerSlot>(ent, ImperialPaintingFrameComponent.ContainerId);
    }

    private void OnFrameActivate(Entity<ImperialPaintingFrameComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex || CanvasOf(ent) == null)
            return;
        args.Handled = true;
        OpenUi(ent, args.User);
    }

    private void OnFrameInteract(Entity<ImperialPaintingFrameComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        var canvas = CanvasOf(ent);
        if (canvas == null && TryComp<ImperialCanvasComponent>(args.Used, out var newCanvas))
        {
            args.Handled = true;
            FrameCanvas(ent, args.User, (args.Used, newCanvas));
            return;
        }

        // wirecutter_act: снять картину.
        if (canvas != null && _tool.HasQuality(args.Used, CuttingQuality))
        {
            args.Handled = true;
            _container.RemoveEntity(ent, canvas.Value);
            _hands.PickupOrDrop(args.User, canvas.Value);
            _popup.PopupEntity(Loc.GetString("imperial-painting-unframed"), ent, args.User);
            return;
        }

        // Снять рамку со стены отвёрткой.
        if (_tool.HasQuality(args.Used, ScrewingQuality))
        {
            args.Handled = true;
            var coords = Transform(args.User).Coordinates;
            if (canvas != null)
            {
                _container.RemoveEntity(ent, canvas.Value);
                _transform.SetCoordinates(canvas.Value, coords);
            }
            var item = Spawn(ent.Comp.ItemPrototype, coords);
            _hands.PickupOrDrop(args.User, item);
            QueueDel(ent);
            return;
        }

        if (canvas != null)
        {
            args.Handled = true;
            OpenUi(ent, args.User);
        }
    }

    /// <summary>frame_canvas().</summary>
    private void FrameCanvas(Entity<ImperialPaintingFrameComponent> frame, EntityUid user, Entity<ImperialCanvasComponent> canvas)
    {
        if (canvas.Comp.Large != frame.Comp.Large)
        {
            _popup.PopupEntity(Loc.GetString("imperial-painting-wont-fit", ("canvas", canvas.Owner)), frame, user);
            return;
        }

        if (!_container.TryGetContainer(frame, ImperialPaintingFrameComponent.ContainerId, out var container)
            || !_container.Insert(canvas.Owner, container))
            return;

        if (!canvas.Comp.Finalized)
            Finalize(canvas, user, null, true);

        _popup.PopupEntity(Loc.GetString("imperial-painting-framed", ("canvas", canvas.Owner)), frame, user);
        UpdateFrame(frame);
    }

    private void OnFrameRemoved(Entity<ImperialPaintingFrameComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == ImperialPaintingFrameComponent.ContainerId)
            UpdateFrame(ent);
    }

    /// <summary>update_name/update_desc и элемент art по вкладу мецената.</summary>
    private void UpdateFrame(EntityUid frame)
    {
        if (!TryComp<ImperialPaintingFrameComponent>(frame, out var comp) || TerminatingOrDeleted(frame))
            return;

        var proto = MetaData(frame).EntityPrototype;
        var canvas = CanvasOf(frame);
        if (canvas != null)
        {
            _meta.SetEntityName(frame, Loc.GetString("imperial-painting-name", ("title", canvas.Value.Comp.Title)));
            if (comp.DescriptionWithCanvas is { } desc)
                _meta.SetEntityDescription(frame, Loc.GetString(desc));
        }
        else if (proto != null)
        {
            _meta.SetEntityName(frame, proto.Name);
            _meta.SetEntityDescription(frame, proto.Description);
        }

        var value = canvas == null ? 0 : ImperialPainting.ArtValue(canvas.Value.Comp.CreditValue);
        if (value > 0)
            EnsureComp<ImperialArtComponent>(frame).Impressiveness = value;
        else
            RemComp<ImperialArtComponent>(frame);

        UpdateUi(frame);
    }

    private void OnFrameExamined(Entity<ImperialPaintingFrameComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.PersistenceId != null)
            args.PushMarkup(Loc.GetString("imperial-painting-examine-archived"));

        if (CanvasOf(ent) is not { } canvas)
            return;
        args.PushMarkup(Loc.GetString("imperial-painting-examine-cut"));
        if (canvas.Comp.LastPatron != null && _mind.GetMind(args.Examiner) == canvas.Comp.LastPatron)
            args.PushMarkup(Loc.GetString("imperial-painting-examine-patron"));
    }

    /// <summary>/obj/item/wallframe: повесить рамку на стену.</summary>
    private void OnFrameItemAfterInteract(Entity<ImperialPaintingFrameItemComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } wall || !_tag.HasTag(wall, WallTag))
            return;
        args.Handled = true;

        var coords = Transform(wall).Coordinates;
        if (ent.Comp.Large)
        {
            // Большой рамке нужна стена справа.
            var right = coords.Offset(new Vector2(1, 0));
            if (!HasWall(right))
            {
                _popup.PopupEntity(Loc.GetString("imperial-painting-large-needs-wall"), args.User, args.User);
                return;
            }
        }

        if (HasFrame(coords))
        {
            _popup.PopupEntity(Loc.GetString("imperial-painting-occupied"), args.User, args.User);
            return;
        }

        var frame = Spawn(ent.Comp.Frame, coords);
        _transform.AnchorEntity(frame);
        QueueDel(ent);
    }

    private bool HasWall(EntityCoordinates coords)
    {
        foreach (var uid in _lookup.GetEntitiesIntersecting(_transform.ToMapCoordinates(coords), LookupFlags.Static))
        {
            if (_tag.HasTag(uid, WallTag))
                return true;
        }
        return false;
    }

    private bool HasFrame(EntityCoordinates coords)
    {
        foreach (var uid in _lookup.GetEntitiesIntersecting(_transform.ToMapCoordinates(coords), LookupFlags.Static))
        {
            if (HasComp<ImperialPaintingFrameComponent>(uid))
                return true;
        }
        return false;
    }

    [Dependency] private readonly EntityLookupSystem _lookup = default!;

    #endregion

    #region Мольберт

    /// <summary>easel item_interaction: холст ставится на мольберт и ездит вместе с ним.</summary>
    private void OnEaselInteract(Entity<ImperialEaselComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<ImperialCanvasComponent>(args.Used))
            return;
        if (!_hands.TryDrop(args.User, args.Used))
            return;

        args.Handled = true;
        _transform.SetCoordinates(args.Used, new EntityCoordinates(ent, ent.Comp.CanvasOffset));
        _transform.SetLocalRotation(args.Used, Angle.Zero);
        _popup.PopupEntity(Loc.GetString("imperial-painting-easel-placed", ("user", args.User), ("canvas", args.Used), ("easel", ent.Owner)), ent);
    }

    #endregion
}
