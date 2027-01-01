using Content.Shared.Dataset;
using Content.Shared.Imperial.CentCom;
using Content.Shared.Imperial.CentCom.Types;
using Content.Shared.Paper;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Client.Imperial.CentCom.Systems;

/// <summary>Предпросмотр шаблонов ЦК и случайное имя оператора.</summary>
public sealed class CentComTemplateSystem : SharedCentComTemplateSystem
{
    [Dependency] private readonly IRobustRandom _random = default!;

    private static readonly ProtoId<LocalizedDatasetPrototype> FirstNames = "CentComOperatorFirstNames";
    private static readonly ProtoId<LocalizedDatasetPrototype> Surnames = "CentComOperatorSurnames";

    /// <summary>Подставленное значение в предпросмотре документа и оповещения.</summary>
    private static readonly Color FilledPaperColor = Color.FromHex("#1D5FA8");
    private static readonly Color FilledAnnounceColor = Color.FromHex("#7FC8FF");

    /// <summary>Поле, для которого значения ещё нет.</summary>
    private static readonly Color MissingColor = Color.FromHex("#D93030");

    private static readonly Color HeadingColor = Color.FromHex("#E3BE7A");

    public (string Name, string Surname) GetRandomOperator()
    {
        return (Loc.GetString(_random.Pick(Prototypes.Index(FirstNames).Values)), Loc.GetString(_random.Pick(Prototypes.Index(Surnames).Values)));
    }

    /// <summary>Текст так, как его увидит станция; подставленное выделено, пустые поля — красные.</summary>
    public FormattedMessage GetPreview(CentComTemplate template, IReadOnlyDictionary<string, string> values)
    {
        var paper = template.Kind == CentComTemplateKind.Paper;
        var text = paper ? template.Text : FormattedMessage.EscapeText(template.Text);
        var filled = paper ? FilledPaperColor : FilledAnnounceColor;

        return FormattedMessage.FromMarkupPermissive(Fill(text,
            (key, token) => values.GetValueOrDefault(paper ? key : Unescape(key)) is { } value && !string.IsNullOrWhiteSpace(value)
                ? Colorize(value, filled)
                : Colorize(paper ? token : Unescape(token), MissingColor)));
    }

    /// <summary>Крупный заголовок, который переносится на новую строку, а не обрезается.</summary>
    public FormattedMessage GetHeading(string text)
    {
        return FormattedMessage.FromMarkupPermissive($"[head=2][color={HeadingColor.ToHexNoAlpha()}]{FormattedMessage.EscapeText(text)}[/color][/head]");
    }

    /// <summary>Строка «Объявление …» над текстом оповещения, как в чате.</summary>
    public FormattedMessage GetAnnouncementHeading(string sender)
    {
        if (sender.Length == 0)
            sender = Loc.GetString("chat-manager-sender-announcement");

        var heading = Loc.GetString("centcom-templates-announcement-heading", ("sender", sender));
        return FormattedMessage.FromMarkupPermissive($"[head=3]{FormattedMessage.EscapeText(heading)}[/head]");
    }

    /// <summary>Печать в том виде, в каком её увидят на листе.</summary>
    public StampDisplayInfo GetStamp(string sender, Color color)
    {
        return new StampDisplayInfo
        {
            StampedName = sender.Length > 0 ? sender : Loc.GetString("stamp-component-stamped-name-centcom"),
            StampedColor = color,
        };
    }

    /// <summary>Вернуть подпись поля к виду до <see cref="FormattedMessage.EscapeText"/>.</summary>
    private static string Unescape(string text)
    {
        return text.Replace("\\[", "[").Replace("\\\\", "\\");
    }

    private static string Colorize(string text, Color color)
    {
        return $"[color={color.ToHexNoAlpha()}]{FormattedMessage.EscapeText(text)}[/color]";
    }
}
