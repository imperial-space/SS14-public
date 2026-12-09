using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared.Imperial.Painting;

/// <summary>/obj/item/canvas (code/modules/art/paintings.dm).</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class ImperialCanvasComponent : Component
{
    [DataField, AutoNetworkedField]
    public int Width = 11;

    [DataField, AutoNetworkedField]
    public int Height = 11;

    /// <summary>canvas_color: цвет чистого холста.</summary>
    [DataField, AutoNetworkedField]
    public Color CanvasColor = Color.White;

    /// <summary>Состояние спрайта холста: «11x11» и т.п.</summary>
    [DataField, AutoNetworkedField]
    public string SizeState = "11x11";

    /// <summary>Холст 64×64 (36x24, 45x27): нужна большая рамка.</summary>
    [DataField, AutoNetworkedField]
    public bool Large;

    /// <summary>Положение картины в спрайте холста: левый нижний угол в пикселях иконки.</summary>
    [DataField]
    public Vector2i PaintingOffset = new(1, 1);

    /// <summary>framed_offset_x/y: положение картины в рамке.</summary>
    [DataField, AutoNetworkedField]
    public Vector2i FramedOffset = new(11, 10);

    /// <summary>pixels_per_unit: размер клетки в окне.</summary>
    [DataField]
    public int PixelsPerUnit = 9;

    /// <summary>Пиксели построчно сверху вниз, RGBA.</summary>
    [DataField, AutoNetworkedField]
    public List<Color> Pixels = new();

    /// <summary>used: на холсте уже рисовали.</summary>
    [DataField, AutoNetworkedField]
    public bool Used;

    /// <summary>finalized: картина закончена, правки запрещены.</summary>
    [DataField, AutoNetworkedField]
    public bool Finalized;

    // datum/painting

    [DataField, AutoNetworkedField]
    public string Title = string.Empty;

    [DataField, AutoNetworkedField]
    public string Author = string.Empty;

    [DataField]
    public string AuthorKey = string.Empty;

    [DataField, AutoNetworkedField]
    public string Patron = string.Empty;

    [DataField]
    public string PatronKey = string.Empty;

    [DataField, AutoNetworkedField]
    public string Medium = string.Empty;

    [DataField, AutoNetworkedField]
    public string Date = string.Empty;

    [DataField, AutoNetworkedField]
    public string FrameType = "simple";

    /// <summary>credit_value: сколько заплатил последний меценат.</summary>
    [DataField, AutoNetworkedField]
    public int CreditValue;

    [DataField]
    public string Md5 = string.Empty;

    /// <summary>loaded_from_json: картина из архива прошлых смен.</summary>
    [DataField]
    public bool LoadedFromArchive;

    /// <summary>no_save: копия архивной картины, не сохраняется.</summary>
    [DataField]
    public bool NoSave;

    /// <summary>last_patron: разум последнего мецената, он может менять рамку.</summary>
    [ViewVariables]
    public EntityUid? LastPatron;
}

/// <summary>/obj/structure/sign/painting: рамка на стене.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ImperialPaintingFrameComponent : Component
{
    public const string ContainerId = "canvas";

    /// <summary>Большая рамка для холстов 36x24 и 45x27.</summary>
    [DataField]
    public bool Large;

    /// <summary>Во что разбирается рамка.</summary>
    [DataField]
    public string ItemPrototype = "ImperialPaintingFrameItem";

    /// <summary>persistence_id: картины из этой рамки уходят в архив и возвращаются в следующих сменах.</summary>
    [DataField]
    public string? PersistenceId;

    /// <summary>desc_with_canvas.</summary>
    [DataField]
    public LocId? DescriptionWithCanvas;
}

/// <summary>/obj/item/wallframe/painting: рамка в руке, вешается на стену.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ImperialPaintingFrameItemComponent : Component
{
    [DataField(required: true)]
    public string Frame = string.Empty;

    /// <summary>Большой рамке нужна вторая стена справа.</summary>
    [DataField]
    public bool Large;
}

/// <summary>/obj/structure/easel.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ImperialEaselComponent : Component
{
    [DataField]
    public Vector2 CanvasOffset = new(0f, 0.1f);
}

/// <summary>/obj/item/paint_palette и /datum/component/palette.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ImperialPaintPaletteComponent : Component
{
    [DataField, AutoNetworkedField]
    public Color Color = Color.Black;

    [DataField, AutoNetworkedField]
    public List<Color> Colors = new();

    /// <summary>AVAILABLE_PALETTE_SPACE.</summary>
    [DataField]
    public int MaxColors = 14;
}

[Serializable, NetSerializable]
public enum ImperialCanvasUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum ImperialPaintingVisualLayers : byte
{
    Painting,
    Frame,
    Empty,
    Wip,
}

[Serializable, NetSerializable]
public sealed class ImperialCanvasUiState(NetEntity? canvas, bool showPlaque) : BoundUserInterfaceState
{
    /// <summary>Холст: сам объект или холст в рамке. Данные клиент берёт из его компонента.</summary>
    public readonly NetEntity? Canvas = canvas;
    public readonly bool ShowPlaque = showPlaque;
}

/// <summary>spriteEditorCommand transaction: карандашом закрасить клетки.</summary>
[Serializable, NetSerializable]
public sealed class ImperialCanvasPaintMessage(List<int> pixels, Color color) : BoundUserInterfaceMessage
{
    public readonly List<int> Pixels = pixels;
    public readonly Color Color = color;
}

/// <summary>Заливка (SPRITE_EDITOR_TOOL_BUCKET).</summary>
[Serializable, NetSerializable]
public sealed class ImperialCanvasFillMessage(int pixel, Color color) : BoundUserInterfaceMessage
{
    public readonly int Pixel = pixel;
    public readonly Color Color = color;
}

/// <summary>onSelectColor.</summary>
[Serializable, NetSerializable]
public sealed class ImperialCanvasSelectColorMessage(Color color) : BoundUserInterfaceMessage
{
    public readonly Color Color = color;
}

/// <summary>onAddPaletteColor / onRemovePaletteColor.</summary>
[Serializable, NetSerializable]
public sealed class ImperialCanvasPaletteMessage(bool add, Color color, int index) : BoundUserInterfaceMessage
{
    public readonly bool Add = add;
    public readonly Color Color = color;
    public readonly int Index = index;
}

/// <summary>finalize: название и подпись (try_rename).</summary>
[Serializable, NetSerializable]
public sealed class ImperialCanvasFinalizeMessage(string title, bool sign) : BoundUserInterfaceMessage
{
    public readonly string Title = title;
    public readonly bool Sign = sign;
}

/// <summary>Переименовать безымянную картину в рамке ручкой.</summary>
[Serializable, NetSerializable]
public sealed class ImperialCanvasRenameMessage(string title) : BoundUserInterfaceMessage
{
    public readonly string Title = title;
}

/// <summary>select_new_frame: меценат выбирает рамку.</summary>
[Serializable, NetSerializable]
public sealed class ImperialCanvasFrameMessage(string frame) : BoundUserInterfaceMessage
{
    public readonly string Frame = frame;
}

/// <summary>patronage: стать меценатом картины в рамке.</summary>
[Serializable, NetSerializable]
public sealed class ImperialCanvasPatronMessage(int amount) : BoundUserInterfaceMessage
{
    public readonly int Amount = amount;
}

public static class ImperialPainting
{
    /// <summary>PAYCHECK_CREW * 3: от него считаются уровни рамок.</summary>
    public const int OkFrame = 150;

    /// <summary>frame_types_by_patronage_tier.</summary>
    public static readonly (string Type, int Cost)[] FrameTypes =
    {
        ("simple", 0),
        ("iron", OkFrame),
        ("bamboo", OkFrame),
        ("bones", OkFrame),
        ("bronze", (int) (OkFrame * 2.5f)),
        ("clown", (int) (OkFrame * 2.5f)),
        ("frog", (int) (OkFrame * 2.5f)),
        ("silver", OkFrame * 5),
        ("necropolis", OkFrame * 5),
        ("gold", OkFrame * 10),
        ("diamond", OkFrame * 20),
        ("rainbow", OkFrame * 40),
        ("supermatter", OkFrame * 80),
    };

    /// <summary>get_art_value(): impressiveness картины в рамке по вкладу мецената.</summary>
    public static int ArtValue(int patronage)
    {
        if (patronage >= OkFrame * 40)
            return 50;
        if (patronage >= OkFrame * 10)
            return 25;
        if (patronage >= (int) (OkFrame * 2.5f))
            return 20;
        return 0;
    }
}
