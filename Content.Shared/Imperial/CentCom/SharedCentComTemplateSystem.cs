using System.Linq;
using System.Text.RegularExpressions;
using Content.Shared.Imperial.CentCom.Types;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;

namespace Content.Shared.Imperial.CentCom;

/// <summary>
/// Разбор полей автозаполнения в тексте шаблона: <c>{название}</c> заполняется само,
/// <c>{?подпись}</c> администратор вписывает перед отправкой. Прочие фигурные скобки остаются как есть.
/// </summary>
public abstract class SharedCentComTemplateSystem : EntitySystem
{
    [Dependency] protected readonly IPrototypeManager Prototypes = default!;
    [Dependency] protected readonly ISerializationManager Serialization = default!;

    /// <summary>С этого знака начинается поле, которое вписывают руками.</summary>
    public const string ManualPrefix = "?";

    /// <summary>Значения короче не ищутся в чужом тексте: слишком много случайных совпадений.</summary>
    private const int MinSearchLength = 4;

    private const string TokenPattern = @"\{([^{}\r\n]{1,64})\}";

    private static readonly Regex TokenRegex = new(TokenPattern);

    #region API

    public CentComTemplate CopyTemplate(CentComTemplate template)
    {
        return Serialization.CreateCopy(template, notNullableOverride: true);
    }

    /// <summary>Поля в порядке кнопок редактора.</summary>
    public IEnumerable<CentComFieldPrototype> GetFields()
    {
        return Prototypes.EnumeratePrototypes<CentComFieldPrototype>().OrderBy(f => f.Order);
    }

    public string GetToken(CentComFieldPrototype field)
    {
        return $"{{{Loc.GetString(field.Name)}}}";
    }

    public string GetManualToken(string label)
    {
        return $"{{{ManualPrefix}{label}}}";
    }

    /// <summary>Ключи всех полей текста без повторов: ID поля или «?подпись».</summary>
    public List<string> GetKeys(string text)
    {
        var fields = GetFieldKeys();
        var keys = new List<string>();
        foreach (Match match in TokenRegex.Matches(text))
        {
            if (GetKey(match, fields) is { } key && !keys.Contains(key))
                keys.Add(key);
        }

        return keys;
    }

    /// <summary>Подпись поля для сообщений и строк ввода.</summary>
    public string GetKeyName(string key)
    {
        return Prototypes.TryIndex<CentComFieldPrototype>(key, out var field)
            ? Loc.GetString(field.Name)
            : key.Substring(ManualPrefix.Length);
    }

    /// <summary>Заменить поля текста: <paramref name="replace"/> получает ключ и поле в скобках.</summary>
    public string Fill(string text, Func<string, string, string> replace)
    {
        var fields = GetFieldKeys();
        return TokenRegex.Replace(text, match => GetKey(match, fields) is { } key ? replace(key, match.Value) : match.Value);
    }

    /// <summary>
    /// Найти в готовом тексте места, похожие на поля, и заменить их полями: сначала известные значения
    /// (имя капитана, название станции), потом номера и даты по образцам. Уже вставленные поля не трогает.
    /// </summary>
    public string FindFields(string text, IReadOnlyDictionary<string, string> values)
    {
        var fields = GetFields().ToList();
        var known = new List<(string Value, string Token)>();
        foreach (var field in fields)
        {
            if (!values.TryGetValue(field.ID, out var value) || value.Length < MinSearchLength)
                continue;

            if (field.Fallback is { } fallback && value == Loc.GetString(fallback))
                continue;

            known.Add((value, GetToken(field)));
        }

        // Длинные значения раньше коротких: номер станции — часть её названия.
        foreach (var (value, token) in known.OrderByDescending(k => k.Value.Length))
        {
            text = ReplaceOutsideTokens(text, $@"(?<!\w){Regex.Escape(value)}(?!\w)", token);
        }

        foreach (var field in fields)
        {
            if (field.Pattern != null)
                text = ReplaceOutsideTokens(text, field.Pattern, GetToken(field));
        }

        return text;
    }

    #endregion

    private static string ReplaceOutsideTokens(string text, string pattern, string token)
    {
        var regex = new Regex($"{TokenPattern}|{pattern}");
        return regex.Replace(text, match => match.Groups[1].Success ? match.Value : token);
    }

    private Dictionary<string, string> GetFieldKeys()
    {
        var keys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in Prototypes.EnumeratePrototypes<CentComFieldPrototype>())
        {
            keys.TryAdd(field.ID, field.ID);
            keys.TryAdd(Loc.GetString(field.Name), field.ID);
        }

        return keys;
    }

    private static string? GetKey(Match match, Dictionary<string, string> fields)
    {
        var name = match.Groups[1].Value.Trim();
        if (name.Length > ManualPrefix.Length && name.StartsWith(ManualPrefix))
            return ManualPrefix + name.Substring(ManualPrefix.Length).Trim();

        return fields.GetValueOrDefault(name);
    }
}
