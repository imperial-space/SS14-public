using System.Linq;
using System.Numerics;
using Content.Shared.Imperial.Painting;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Input;
using Robust.Shared.Timing;

namespace Content.Client.Imperial.Painting;

/// <summary>tgui Canvas: окно холста.</summary>
public sealed class ImperialCanvasBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private ImperialCanvasWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<ImperialCanvasWindow>();
        _window.Bui = this;
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is ImperialCanvasUiState s)
            _window?.SetCanvas(EntMan.GetEntity(s.Canvas), s.ShowPlaque);
    }

    public void Send(BoundUserInterfaceMessage message) => SendMessage(message);
}

public sealed class ImperialCanvasWindow : DefaultWindow
{
    [Dependency] private readonly IEntityManager _entities = default!;
    [Dependency] private readonly IPlayerManager _player = default!;

    private static readonly Robust.Shared.Prototypes.ProtoId<Content.Shared.Tag.TagPrototype> WriteTag = "Write";

    public ImperialCanvasBoundUserInterface? Bui;

    private readonly ImperialCanvasGrid _grid;
    private readonly Label _plaque;
    private readonly BoxContainer _tools;
    private readonly Button _pencil;
    private readonly Button _bucket;
    private readonly PanelContainer _swatch;
    private readonly BoxContainer _palette;
    private readonly ColorSelectorSliders _picker;
    private readonly Button _addColor;
    private readonly BoxContainer _finalize;
    private readonly LineEdit _title;
    private readonly BoxContainer _patronage;
    private readonly LineEdit _amount;
    private readonly OptionButton _frames;
    private readonly BoxContainer _rename;
    private readonly LineEdit _renameEdit;
    private readonly Label _hint;

    private EntityUid? _canvas;
    private bool _showPlaque;
    private float _refresh;
    private string _paletteSignature = string.Empty;
    private float _colorSendCooldown;
    private Color? _pendingColor;
    private int _framesCredit = -1;

    public ImperialCanvasWindow()
    {
        IoCManager.InjectDependencies(this);
        Title = Loc.GetString("imperial-canvas-window-title");
        MinSize = new Vector2(420, 360);

        _plaque = new Label { Visible = false, Margin = new Thickness(0, 0, 0, 4) };
        _grid = new ImperialCanvasGrid { HorizontalAlignment = HAlignment.Center };
        _grid.OnStroke += pixels =>
        {
            if (CurrentTool() is { } tool)
                Bui?.Send(new ImperialCanvasPaintMessage(pixels, tool.Color));
        };
        _grid.OnFill += pixel =>
        {
            if (CurrentTool() is { } tool)
                Bui?.Send(new ImperialCanvasFillMessage(pixel, tool.Color));
        };

        _pencil = new Button { Text = Loc.GetString("imperial-canvas-pencil"), ToggleMode = true, Pressed = true };
        _bucket = new Button { Text = Loc.GetString("imperial-canvas-bucket"), ToggleMode = true };
        _pencil.OnPressed += _ => SetBucket(false);
        _bucket.OnPressed += _ => SetBucket(true);
        _swatch = new PanelContainer { MinSize = new Vector2(24, 24), Margin = new Thickness(8, 0, 4, 0), VerticalAlignment = VAlignment.Center };
        _palette = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
        _addColor = new Button { Text = "+", ToolTip = Loc.GetString("imperial-canvas-add-color") };
        _addColor.OnPressed += _ =>
        {
            if (CurrentTool() is { } tool)
                Bui?.Send(new ImperialCanvasPaletteMessage(true, tool.Color, 0));
        };

        var toolRow = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal };
        toolRow.AddChild(_pencil);
        toolRow.AddChild(_bucket);
        toolRow.AddChild(_swatch);
        toolRow.AddChild(_palette);
        toolRow.AddChild(_addColor);

        _picker = new ColorSelectorSliders { Visible = false };
        _picker.OnColorChanged += color =>
        {
            _pendingColor = color;
        };

        _hint = new Label { FontColorOverride = Color.FromHex("#aaaaaa") };
        _tools = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, Margin = new Thickness(0, 6, 0, 0) };
        _tools.AddChild(toolRow);
        _tools.AddChild(_picker);

        // finalize: название и подпись.
        _title = new LineEdit { HorizontalExpand = true, PlaceHolder = Loc.GetString("imperial-canvas-title-placeholder") };
        var signed = new Button { Text = Loc.GetString("imperial-canvas-finalize-signed") };
        var anonymous = new Button { Text = Loc.GetString("imperial-canvas-finalize-anonymous") };
        signed.OnPressed += _ => Bui?.Send(new ImperialCanvasFinalizeMessage(_title.Text, true));
        anonymous.OnPressed += _ => Bui?.Send(new ImperialCanvasFinalizeMessage(_title.Text, false));
        _finalize = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        _finalize.AddChild(_title);
        _finalize.AddChild(signed);
        _finalize.AddChild(anonymous);

        // patronage и выбор рамки.
        _amount = new LineEdit { MinWidth = 80, PlaceHolder = Loc.GetString("imperial-canvas-amount") };
        var patron = new Button { Text = Loc.GetString("imperial-canvas-patron") };
        patron.OnPressed += _ =>
        {
            if (int.TryParse(_amount.Text, out var amount))
                Bui?.Send(new ImperialCanvasPatronMessage(amount));
        };
        _frames = new OptionButton();
        _frames.OnItemSelected += args =>
        {
            _frames.SelectId(args.Id);
            if (_frames.GetItemMetadata(args.Id) is string frame)
                Bui?.Send(new ImperialCanvasFrameMessage(frame));
        };
        _patronage = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        _patronage.AddChild(_amount);
        _patronage.AddChild(patron);
        _patronage.AddChild(new Label { Text = Loc.GetString("imperial-canvas-frame"), Margin = new Thickness(8, 0, 4, 0) });
        _patronage.AddChild(_frames);

        // Переименовать безымянную картину ручкой.
        _renameEdit = new LineEdit { HorizontalExpand = true, PlaceHolder = Loc.GetString("imperial-canvas-title-placeholder") };
        var rename = new Button { Text = Loc.GetString("imperial-canvas-rename") };
        rename.OnPressed += _ => Bui?.Send(new ImperialCanvasRenameMessage(_renameEdit.Text));
        _rename = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        _rename.AddChild(_renameEdit);
        _rename.AddChild(rename);

        var root = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical };
        root.AddChild(_plaque);
        root.AddChild(_grid);
        root.AddChild(_hint);
        root.AddChild(_tools);
        root.AddChild(_finalize);
        root.AddChild(_rename);
        root.AddChild(_patronage);
        Contents.AddChild(root);
    }

    private void SetBucket(bool bucket)
    {
        _grid.Bucket = bucket;
        _pencil.Pressed = !bucket;
        _bucket.Pressed = bucket;
    }

    public void SetCanvas(EntityUid? canvas, bool showPlaque)
    {
        _canvas = canvas;
        _showPlaque = showPlaque;
        Refresh();
    }

    private ImperialCanvasComponent? Canvas()
    {
        return _canvas is { } uid && _entities.TryGetComponent<ImperialCanvasComponent>(uid, out var comp) ? comp : null;
    }

    private ImperialPaintTool? CurrentTool()
    {
        if (Canvas() is not { } canvas || _player.LocalEntity is not { } user)
            return null;
        return _entities.System<ImperialPaintingToolsSystem>().GetHeldTool(user, canvas);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);

        _colorSendCooldown -= args.DeltaSeconds;
        if (_pendingColor is { } color && _colorSendCooldown <= 0)
        {
            Bui?.Send(new ImperialCanvasSelectColorMessage(color));
            _pendingColor = null;
            _colorSendCooldown = 0.2f;
        }

        _refresh -= args.DeltaSeconds;
        if (_refresh > 0)
            return;
        _refresh = 0.25f;
        Refresh();
    }

    private void Refresh()
    {
        if (Canvas() is not { } canvas)
            return;

        _grid.Canvas = canvas;
        _grid.PixelsPerUnit = Math.Max(4, canvas.PixelsPerUnit * 2 - 2);

        var tool = CurrentTool();
        var editable = !canvas.Finalized && tool != null;
        _grid.Editable = editable;
        _tools.Visible = editable;
        _finalize.Visible = !canvas.Finalized && !canvas.LoadedFromArchive;
        _hint.Visible = !canvas.Finalized && tool == null;
        _hint.Text = Loc.GetString("imperial-canvas-no-tool");

        if (tool is { } t)
        {
            _grid.PaintColor = t.Color;
            _swatch.PanelOverride = new StyleBoxFlat { BackgroundColor = t.Color, BorderColor = Color.Black, BorderThickness = new Thickness(1) };
            _picker.Visible = t.CanChangeColor;
            if (t.CanChangeColor && _pendingColor == null && !ImperialPaintingToolsSystem.SameColor(_picker.Color, t.Color))
                _picker.Color = t.Color;
            _addColor.Visible = t.CanChangeColor && t.Palette.Count < t.MaxColors;
            UpdatePalette(t);
        }

        // Табличка: название, автор, дата, техника, меценат.
        _plaque.Visible = canvas.Finalized;
        if (canvas.Finalized)
        {
            var text = Loc.GetString("imperial-canvas-plaque", ("title", canvas.Title), ("author", canvas.Author),
                ("date", canvas.Date), ("medium", canvas.Medium == string.Empty ? Loc.GetString("imperial-painting-medium-unknown") : canvas.Medium));
            if (canvas.Patron != string.Empty)
                text += "\n" + Loc.GetString("imperial-canvas-plaque-patron", ("patron", canvas.Patron), ("value", canvas.CreditValue));
            _plaque.Text = text;
        }

        _patronage.Visible = canvas.Finalized && _showPlaque;
        if (_patronage.Visible && _framesCredit != canvas.CreditValue)
        {
            _framesCredit = canvas.CreditValue;
            _frames.Clear();
            var id = 0;
            foreach (var (type, cost) in ImperialPainting.FrameTypes)
            {
                if (cost > canvas.CreditValue)
                    continue;
                _frames.AddItem(Loc.GetString($"imperial-painting-frame-{type}"), id);
                _frames.SetItemMetadata(id, type);
                if (type == canvas.FrameType)
                    _frames.SelectId(id);
                id++;
            }
        }

        var holdingPen = _player.LocalEntity is { } user
                         && _entities.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>().GetActiveItem(user) is { } held
                         && _entities.System<Content.Shared.Tag.TagSystem>().HasTag(held, WriteTag);
        _rename.Visible = canvas.Finalized && _showPlaque && !canvas.LoadedFromArchive && holdingPen
                          && canvas.Title == Loc.GetString(ImperialPaintingToolsSystem.DefaultTitle);
    }

    private void UpdatePalette(ImperialPaintTool tool)
    {
        var signature = string.Join(",", tool.Palette.Select(c => c.ToHex())) + tool.CanChangeColor;
        if (signature == _paletteSignature)
            return;
        _paletteSignature = signature;

        _palette.RemoveAllChildren();
        if (!tool.CanChangeColor)
            return;

        for (var i = 0; i < tool.Palette.Count; i++)
        {
            var index = i;
            var color = tool.Palette[i];
            var button = new Button
            {
                MinSize = new Vector2(20, 20),
                ToolTip = Loc.GetString("imperial-canvas-palette-tip"),
                StyleBoxOverride = new StyleBoxFlat { BackgroundColor = color, BorderColor = Color.Black, BorderThickness = new Thickness(1) },
                Margin = new Thickness(1, 0),
            };
            button.OnPressed += _ => Bui?.Send(new ImperialCanvasSelectColorMessage(color));
            button.OnKeyBindDown += args =>
            {
                if (args.Function == EngineKeyFunctions.UIRightClick)
                    Bui?.Send(new ImperialCanvasPaletteMessage(false, color, index));
            };
            _palette.AddChild(button);
        }
    }
}

/// <summary>Сетка пикселей холста: карандаш тянется мышью, заливка — щелчком.</summary>
public sealed class ImperialCanvasGrid : Control
{
    public ImperialCanvasComponent? Canvas;
    public int PixelsPerUnit = 16;
    public bool Editable;
    public bool Bucket;
    public Color PaintColor = Color.Black;

    public event Action<List<int>>? OnStroke;
    public event Action<int>? OnFill;

    /// <summary>Мазок, ещё не отправленный на сервер, рисуется поверх.</summary>
    private readonly List<int> _stroke = new();
    private bool _drawing;

    public ImperialCanvasGrid()
    {
        MouseFilter = MouseFilterMode.Stop;
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        return Canvas == null ? Vector2.Zero : new Vector2(Canvas.Width * PixelsPerUnit, Canvas.Height * PixelsPerUnit);
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        InvalidateMeasure();
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);
        if (Canvas is not { } canvas || canvas.Pixels.Count != canvas.Width * canvas.Height)
            return;

        var unit = PixelsPerUnit * UIScale;
        for (var i = 0; i < canvas.Pixels.Count; i++)
        {
            var x = i % canvas.Width;
            var y = i / canvas.Width;
            var color = _stroke.Contains(i) ? PaintColor : canvas.Pixels[i];
            handle.DrawRect(UIBox2.FromDimensions(new Vector2(x * unit, y * unit), new Vector2(unit, unit)), color.WithAlpha(1f));
        }

        if (Editable)
        {
            var grid = Color.Black.WithAlpha(0.08f);
            for (var x = 1; x < canvas.Width; x++)
                handle.DrawLine(new Vector2(x * unit, 0), new Vector2(x * unit, canvas.Height * unit), grid);
            for (var y = 1; y < canvas.Height; y++)
                handle.DrawLine(new Vector2(0, y * unit), new Vector2(canvas.Width * unit, y * unit), grid);
        }
    }

    private int CellAt(Vector2 relative)
    {
        if (Canvas is not { } canvas)
            return -1;
        var unit = PixelsPerUnit * UIScale;
        var x = (int) (relative.X / unit);
        var y = (int) (relative.Y / unit);
        if (x < 0 || y < 0 || x >= canvas.Width || y >= canvas.Height)
            return -1;
        return y * canvas.Width + x;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        if (!Editable || args.Function != EngineKeyFunctions.UIClick)
            return;

        var cell = CellAt(args.RelativePixelPosition);
        if (cell < 0)
            return;

        args.Handle();
        if (Bucket)
        {
            OnFill?.Invoke(cell);
            return;
        }

        _drawing = true;
        _stroke.Clear();
        _stroke.Add(cell);
    }

    protected override void MouseMove(GUIMouseMoveEventArgs args)
    {
        base.MouseMove(args);
        if (!_drawing)
            return;
        var cell = CellAt(args.RelativePixelPosition);
        if (cell >= 0 && !_stroke.Contains(cell))
            _stroke.Add(cell);
    }

    protected override void KeyBindUp(GUIBoundKeyEventArgs args)
    {
        base.KeyBindUp(args);
        if (args.Function != EngineKeyFunctions.UIClick || !_drawing)
            return;

        _drawing = false;
        if (_stroke.Count > 0)
            OnStroke?.Invoke(new List<int>(_stroke));
        _stroke.Clear();
    }

    protected override void MouseExited()
    {
        base.MouseExited();
        if (!_drawing)
            return;
        _drawing = false;
        if (_stroke.Count > 0)
            OnStroke?.Invoke(new List<int>(_stroke));
        _stroke.Clear();
    }
}
