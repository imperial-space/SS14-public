using Content.Shared.Crayon;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Shared.Imperial.Painting;

/// <summary>Чем рисуют: get_paint_tool_color / _palette / _medium из paintings.dm.</summary>
public readonly record struct ImperialPaintTool(Color Color, List<Color> Palette, int MaxColors, bool CanChangeColor, string? Medium);

public sealed class ImperialPaintingToolsSystem : EntitySystem
{
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly TagSystem _tag = default!;

    private static readonly ProtoId<TagPrototype> WriteTag = "Write";
    private static readonly ProtoId<TagPrototype> SoapTag = "Soap";
    private static readonly EntProtoId Rag = "RagItem";

    public const string DefaultTitle = "imperial-painting-untitled";

    /// <summary>Инструмент в активной руке.</summary>
    public ImperialPaintTool? GetHeldTool(EntityUid user, ImperialCanvasComponent canvas)
    {
        return _hands.GetActiveItem(user) is { } item ? GetTool(item, canvas) : null;
    }

    public ImperialPaintTool? GetTool(EntityUid item, ImperialCanvasComponent canvas)
    {
        if (TryComp<ImperialPaintPaletteComponent>(item, out var palette))
        {
            var colors = new List<Color>(palette.Colors);
            return new ImperialPaintTool(palette.Color, colors, palette.MaxColors, true, "imperial-painting-medium-oil");
        }

        if (TryComp<CrayonComponent>(item, out var crayon))
        {
            // Цвет радужного мелка меняется его собственным окном.
            return new ImperialPaintTool(crayon.Color, new List<Color> { crayon.Color }, 1, false, "imperial-painting-medium-crayon");
        }

        if (_tag.HasTag(item, WriteTag))
            return new ImperialPaintTool(Color.Black, new List<Color> { Color.Black }, 1, false, "imperial-painting-medium-ink");

        // Мыло и тряпка только стирают — цвет чистого холста, без техники.
        if (_tag.HasTag(item, SoapTag) || MetaData(item).EntityPrototype?.ID == Rag.Id)
            return new ImperialPaintTool(canvas.CanvasColor, new List<Color> { canvas.CanvasColor }, 1, false, null);

        return null;
    }

    /// <summary>validate_color().</summary>
    public static bool ColorAllowed(ImperialPaintTool tool, Color color)
    {
        return SameColor(tool.Color, color) || tool.Palette.Exists(c => SameColor(c, color));
    }

    public static bool SameColor(Color a, Color b)
    {
        return a.ToHex().Substring(0, 7).Equals(b.ToHex().Substring(0, 7), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>set_painting_tool_color().</summary>
    public void SetToolColor(EntityUid item, Color color)
    {
        color = color.WithAlpha(1f);
        if (TryComp<ImperialPaintPaletteComponent>(item, out var palette))
        {
            palette.Color = color;
            Dirty(item, palette);
        }
    }
}
