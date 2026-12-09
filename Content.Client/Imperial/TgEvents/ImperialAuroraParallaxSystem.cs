using Content.Client.Parallax.Managers;
using Content.Shared.Parallax;

namespace Content.Client.Imperial.TgEvents;

/// <summary>
/// Северное сияние (aurora_caelus) меняет фон космоса ступенями яркости.
/// Как только карта получает первую ступень, грузим остальные заранее, чтобы при смене фон не пропадал на время загрузки.
/// </summary>
public sealed class ImperialAuroraParallaxSystem : EntitySystem
{
    private static readonly string[] Stages = { "ImperialAurora25", "ImperialAurora50", "ImperialAurora75", "ImperialAurora" };

    [Dependency] private readonly IParallaxManager _parallax = default!;

    private bool _preloaded;
    private float _accumulator;

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        if (_preloaded)
            return;

        _accumulator += frameTime;
        if (_accumulator < 0.5f)
            return;
        _accumulator = 0f;

        var query = EntityQueryEnumerator<ParallaxComponent>();
        while (query.MoveNext(out _, out var parallax))
        {
            if (!parallax.Parallax.StartsWith("ImperialAurora"))
                continue;

            _preloaded = true;
            foreach (var stage in Stages)
            {
                if (!_parallax.IsLoaded(stage))
                    _ = _parallax.LoadParallaxByName(stage);
            }
            return;
        }
    }
}
