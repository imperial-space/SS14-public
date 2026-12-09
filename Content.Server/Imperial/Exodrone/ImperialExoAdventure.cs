using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Content.Shared.Imperial.Exodrone;

namespace Content.Server.Imperial.Exodrone;

/// <summary>/datum/adventure_db_entry: приключение из JSON (strings/exoadventures).</summary>
public sealed class ImperialExoAdventureEntry
{
    public const int CurrentVersion = 1;

    public string Filename = string.Empty;
    public string RawJson = string.Empty;
    public string Name = string.Empty;
    public int Version;
    public List<string> RequiredTraits = new();

    /// <summary>placed: в этом раунде уже размещено на каком-то месте.</summary>
    public bool Placed;

    public bool ValidFor(IReadOnlyCollection<string> traits)
    {
        return Version == CurrentVersion && !Placed && RequiredTraits.All(traits.Contains);
    }

    public ImperialExoAdventure? Create()
    {
        return JsonNode.Parse(RawJson) is JsonObject json ? new ImperialExoAdventure(json) : null;
    }
}

/// <summary>Событие-обёртка над приключением (/datum/exploration_event/adventure).</summary>
public sealed class ImperialExoEventInstance
{
    public string Id = string.Empty;
    public ImperialExoEventPrototype? Proto;
    public ImperialExoAdventure? Adventure;
    public bool Visited;
    public int Amount;

    public string? Wanted;
    public string? Given;
    public string? Material;
    public string Description = string.Empty;
    public string Name = string.Empty;
    public string? DiscoveryLog;
    public string? SuccessLog;
    public string? AvoidLog;
    public Dictionary<string, int> Bands = new();
}

/// <summary>
/// /datum/adventure: текстовое приключение — узлы с описанием и выборами, качества (переменные), триггеры.
/// Особые узлы: WIN (добыча), FAIL (повреждение), FAIL_DEATH (гибель дрона), GO BACK (назад).
/// </summary>
public sealed class ImperialExoAdventure
{
    public const string WinNode = "WIN";
    public const string FailNode = "FAIL";
    public const string FailDeathNode = "FAIL_DEATH";
    public const string GoBackNode = "GO BACK";

    public enum Result : byte
    {
        Success,
        Damage,
        Death,
    }

    public readonly string Name;
    public readonly string StartingNode;
    public readonly List<string> LootCategories = new();
    public readonly Dictionary<string, int> BandModifiers = new();
    public readonly string? DeepScanDescription;

    private readonly Dictionary<string, JsonObject> _nodes = new();
    private readonly JsonArray _triggers;
    private readonly JsonObject? _startingQualities;
    private readonly HashSet<string> _triggerLoopSafety = new();

    public JsonObject? CurrentNode { get; private set; }
    public string? PreviousNodeId { get; private set; }
    public Dictionary<string, JsonNode?> Qualities { get; private set; } = new();

    /// <summary>Конец приключения: передаётся системе дрона.</summary>
    public Action<Result>? Finished;

    /// <summary>Задержка выбора: (секунды, сообщение, узел выхода).</summary>
    public Action<float, string, string>? DelayStarted;

    public ImperialExoAdventure(JsonObject json)
    {
        Name = json["adventure_name"]?.GetValue<string>() ?? string.Empty;
        StartingNode = json["starting_node"]?.GetValue<string>() ?? string.Empty;
        DeepScanDescription = json["deep_scan_description"]?.GetValue<string>();
        _triggers = json["triggers"] as JsonArray ?? new JsonArray();
        _startingQualities = json["starting_qualities"] as JsonObject;

        if (json["loot_categories"] is JsonArray loot)
            LootCategories.AddRange(loot.Select(l => l?.GetValue<string>()).OfType<string>());
        if (json["scan_band_mods"] is JsonObject bands)
        {
            foreach (var (band, value) in bands)
            {
                if (value != null)
                    BandModifiers[band] = (int) value.GetValue<double>();
            }
        }

        if (json["nodes"] is JsonArray nodes)
        {
            foreach (var node in nodes.OfType<JsonObject>())
            {
                var id = node["name"]?.GetValue<string>();
                if (id != null)
                    _nodes[id] = node;
            }
        }
    }

    /// <summary>validate(): у всех узлов есть выборы.</summary>
    public bool Validate()
    {
        return _nodes.Count > 0 && _nodes.Values.All(n => n["choices"] is JsonArray { Count: > 0 });
    }

    /// <summary>start_adventure(): качества (плюс инструменты дрона) и стартовый узел.</summary>
    public void Start(IEnumerable<string> tools)
    {
        Qualities = new Dictionary<string, JsonNode?>();
        if (_startingQualities != null)
        {
            foreach (var (key, value) in _startingQualities)
                Qualities[key] = value?.DeepClone();
        }
        foreach (var tool in tools)
            Qualities[tool] = JsonValue.Create(1);

        PreviousNodeId = StartingNode;
        NavigateTo(StartingNode);
    }

    public void NavigateTo(string nodeId)
    {
        if (CurrentNode != null)
        {
            if (CurrentNode["on_exit_effects"] is JsonArray exit && ApplyEffects(exit))
                return;
            var currentId = CurrentNode["name"]?.GetValue<string>();
            if (currentId != PreviousNodeId)
                PreviousNodeId = currentId;
        }

        switch (nodeId)
        {
            case FailNode:
                Finished?.Invoke(Result.Damage);
                return;
            case FailDeathNode:
                Finished?.Invoke(Result.Death);
                return;
            case WinNode:
                Finished?.Invoke(Result.Success);
                return;
            case GoBackNode when PreviousNodeId != null:
                NavigateTo(PreviousNodeId);
                return;
        }

        if (!_nodes.TryGetValue(nodeId, out var node))
        {
            Finished?.Invoke(Result.Damage);
            return;
        }

        CurrentNode = node;
        if (node["on_enter_effects"] is JsonArray enter)
            ApplyEffects(enter);
    }

    public void SelectChoice(string key)
    {
        if (CurrentNode?["choices"] is not JsonArray choices)
            return;

        var choice = choices.OfType<JsonObject>().FirstOrDefault(c => c["key"]?.GetValue<string>() == key);
        if (choice == null || !CheckRequirements(choice["requirements"]))
            return;

        if (choice["on_selection_effects"] is JsonArray effects && ApplyEffects(effects))
            return;

        var exit = choice["exit_node"]?.GetValue<string>();
        if (exit == null)
            return;

        if (choice["delay"] is JsonValue delay && delay.TryGetValue<double>(out var ds) && ds > 0)
        {
            // Задержки в JSON — в децисекундах BYOND.
            DelayStarted?.Invoke((float) ds / 10f, choice["delay_message"]?.GetValue<string>() ?? string.Empty, exit);
            return;
        }

        NavigateTo(exit);
    }

    public ImperialExoAdventureData UiData(Func<string, string> keywords)
    {
        var data = new ImperialExoAdventureData
        {
            Description = keywords(CurrentNode?["description"]?.GetValue<string>() ?? string.Empty),
            Image = CurrentNode?["image_path"]?.GetValue<string>(),
        };

        if (CurrentNode?["choices"] is JsonArray choices)
        {
            foreach (var choice in choices.OfType<JsonObject>())
            {
                if (!CheckRequirements(choice["requirements"]))
                    continue;
                data.Choices.Add(new ImperialExoNamed
                {
                    Id = choice["key"]?.GetValue<string>() ?? string.Empty,
                    Name = keywords(choice["name"]?.GetValue<string>() ?? string.Empty),
                });
            }
        }

        return data;
    }

    /// <summary>apply_adventure_effect(): Add / Set / Remove, затем триггеры. true — триггер сменил узел.</summary>
    private bool ApplyEffects(JsonArray effects, bool processTriggers = true)
    {
        foreach (var effect in effects.OfType<JsonObject>())
        {
            var quality = effect["quality"]?.GetValue<string>();
            if (quality == null)
                continue;
            var value = ProcessValue(effect["value"]);
            switch (effect["effect_type"]?.GetValue<string>())
            {
                case "Remove":
                    Qualities.Remove(quality);
                    break;
                case "Add":
                    Qualities[quality] = JsonValue.Create(ToNumber(Qualities.GetValueOrDefault(quality)) + ToNumber(value));
                    break;
                case "Set":
                    Qualities[quality] = value?.DeepClone();
                    break;
            }
        }

        if (!processTriggers)
            return false;

        foreach (var trigger in _triggers.OfType<JsonObject>())
        {
            if (!CheckRequirements(trigger["requirements"]))
                continue;
            var name = trigger["name"]?.GetValue<string>() ?? string.Empty;
            if (!_triggerLoopSafety.Add(name))
                continue;
            if (trigger["on_trigger_effects"] is JsonArray triggerEffects)
                ApplyEffects(triggerEffects, false);
            if (trigger["target_node"]?.GetValue<string>() is { } target)
            {
                NavigateTo(target);
                return true;
            }
        }

        _triggerLoopSafety.Clear();
        return false;
    }

    /// <summary>process_adventure_value(): {value_type: random, low, high}.</summary>
    private static JsonNode? ProcessValue(JsonNode? raw)
    {
        if (raw is JsonObject obj && obj["value_type"]?.GetValue<string>() == "random")
        {
            var low = (int) ToNumber(obj["low"]);
            var high = (int) ToNumber(obj["high"]);
            return JsonValue.Create(Random.Shared.Next(Math.Min(low, high), Math.Max(low, high) + 1));
        }
        return raw;
    }

    private static double ToNumber(JsonNode? node)
    {
        if (node is JsonValue value)
        {
            if (value.TryGetValue<double>(out var d))
                return d;
            if (value.TryGetValue<bool>(out var b))
                return b ? 1 : 0;
            if (value.TryGetValue<string>(out var s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d))
                return d;
        }
        return 0;
    }

    public bool CheckRequirements(JsonNode? raw)
    {
        if (raw is not JsonArray groups)
            return true;

        foreach (var group in groups.OfType<JsonObject>())
        {
            if (group["requirements"] != null ? !CheckGroup(group) : !CheckSingle(group))
                return false;
        }
        return true;
    }

    private bool CheckGroup(JsonObject group)
    {
        var elements = (group["requirements"] as JsonArray)?.OfType<JsonObject>().ToList() ?? new();
        bool Check(JsonObject element) => element["requirements"] != null ? CheckGroup(element) : CheckSingle(element);
        return group["group_type"]?.GetValue<string>() == "OR" ? elements.Any(Check) : elements.All(Check);
    }

    /// <summary>check_single_requirement(): {quality, operator, value}.</summary>
    private bool CheckSingle(JsonObject requirement)
    {
        var key = requirement["quality"]?.GetValue<string>() ?? string.Empty;
        var op = requirement["operator"]?.GetValue<string>();
        if (op == "exists")
            return Qualities.ContainsKey(key);

        var has = Qualities.TryGetValue(key, out var current);
        var target = requirement["value"];
        if (op is "==" or "!=")
        {
            var equal = has && current != null && target != null
                ? (IsNumber(current) && IsNumber(target) ? ToNumber(current) == ToNumber(target) : current.ToJsonString() == target.ToJsonString())
                : !has && target == null;
            return op == "==" ? equal : !equal;
        }

        var a = ToNumber(current);
        var b = ToNumber(target);
        return op switch
        {
            ">" => a > b,
            ">=" => a >= b,
            "<" => a < b,
            "<=" => a <= b,
            _ => false,
        };
    }

    private static bool IsNumber(JsonNode node) => node is JsonValue v && v.TryGetValue<double>(out _);
}
