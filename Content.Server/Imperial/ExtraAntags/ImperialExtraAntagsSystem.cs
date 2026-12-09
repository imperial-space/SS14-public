using System.Linq;
using Content.Server.GameTicking;
using Content.Server.Imperial.Obsessed;
using Content.Server.Imperial.Spy;
using Content.Shared.GameTicking;
using Content.Shared.Imperial.ICCVar;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Random;

namespace Content.Server.Imperial.ExtraAntags;

/// <summary>
/// Динамика TG сама решает, будут ли шпионы (roundstart «Spies», min_pop 10) и одержимый (midround «Obsession», min_pop 5).
/// Ванильные таблицы событий не трогаем: в обычных режимах правила добавляются здесь по шансам из CVar.
/// </summary>
public sealed class ImperialExtraAntagsSystem : EntitySystem
{
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly IPlayerManager _players = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly GameTicker _ticker = default!;

    private const string SpyRule = "ImperialSpy";
    private const string ObsessedRule = "ImperialObsessed";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundStartedEvent>(OnRoundStarted);
    }

    private void OnRoundStarted(RoundStartedEvent ev)
    {
        if (_ticker.CurrentPreset is not { } preset)
            return;

        var presets = _cfg.GetCVar(ICCVars.ExtraAntagPresets).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (!presets.Contains(preset.ID))
            return;

        var players = _players.PlayerCount;
        if (players >= 10 && _ticker.GetAddedGameRules().All(r => !HasComp<ImperialSpyRuleComponent>(r))
            && _random.Prob(_cfg.GetCVar(ICCVars.SpyRoundChance)))
        {
            _ticker.StartGameRule(SpyRule);
        }

        if (players >= 5 && _ticker.GetAddedGameRules().All(r => !HasComp<ImperialObsessedRuleComponent>(r))
            && _random.Prob(_cfg.GetCVar(ICCVars.ObsessedRoundChance)))
        {
            _ticker.StartGameRule(ObsessedRule);
        }
    }
}
