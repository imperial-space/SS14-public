using Content.Server.Mind;
using Content.Shared.Revolutionary.Components;
using Content.Server.Roles.Jobs;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Imperial.Art;
using Content.Shared.Imperial.Mood;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Content.Server.Imperial.Mood;

namespace Content.Server.Imperial.Art;

/// <summary>/datum/element/art: осмотр предмета искусства — 2 секунды оценки и настроение.</summary>
public sealed class ImperialArtSystem : EntitySystem
{
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly JobSystem _jobs = default!;
    [Dependency] private readonly MindSystem _mind = default!;
    [Dependency] private readonly SharedDoAfterSystem _doAfter = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;

    /// <summary>BAD_ART, GOOD_ART, GREAT_ART.</summary>
    private const float BadArt = 12f;
    private const float GoodArt = 25f;
    private const float GreatArt = 50f;

    /// <summary>Хейтеры народного искусства: СБ, командование и квартирмейстер.</summary>
    private static readonly ProtoId<DepartmentPrototype>[] CommonerHaters = { "Security", "Command" };
    private static readonly ProtoId<JobPrototype> Quartermaster = "Quartermaster";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ImperialArtComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<ImperialArtComponent, ImperialArtAppraiseDoAfterEvent>(OnAppraised);
    }

    private void OnExamined(Entity<ImperialArtComponent> ent, ref ExaminedEvent args)
    {
        if (!HasComp<MobStateComponent>(args.Examiner) || !args.IsInDetailsRange)
            return;

        // DOING_INTERACTION_WITH_TARGET: не начинать повторно.
        var doAfter = new DoAfterArgs(EntityManager, args.Examiner, ent.Comp.ExaminedDelay, new ImperialArtAppraiseDoAfterEvent(), ent, target: ent)
        {
            BreakOnMove = true,
            BlockDuplicate = true,
            DuplicateCondition = DuplicateConditions.SameEvent | DuplicateConditions.SameTarget,
        };
        if (_doAfter.TryStartDoAfter(doAfter))
            _popup.PopupEntity(Loc.GetString("imperial-art-appraise-start", ("art", ent.Owner)), args.Examiner, args.Examiner);
    }

    private void OnAppraised(Entity<ImperialArtComponent> ent, ref ImperialArtAppraiseDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;
        args.Handled = true;

        var user = args.User;
        string mood;
        string message;
        switch (ent.Comp.Kind)
        {
            case ImperialArtKind.Revolutionary:
                var rev = HasComp<RevolutionaryComponent>(user);
                mood = rev ? "artgreat" : "artbad";
                message = rev
                    ? Loc.GetString("imperial-art-rev-great", ("art", ent.Owner), ("word", _random.Next(1, 5)))
                    : Loc.GetString("imperial-art-bad", ("art", ent.Owner));
                break;
            case ImperialArtKind.Commoner:
                var hater = IsHater(user);
                mood = hater ? "artbad" : "artgreat";
                message = hater
                    ? Loc.GetString("imperial-art-bad", ("art", ent.Owner))
                    : Loc.GetString("imperial-art-commoner-great", ("art", ent.Owner), ("word", _random.Next(1, 5)));
                break;
            default:
                var impress = ent.Comp.Impressiveness;
                if (impress >= GreatArt)
                {
                    mood = "artgreat";
                    message = Loc.GetString("imperial-art-great", ("art", ent.Owner), ("word", _random.Next(1, 5)));
                }
                else if (impress >= GoodArt)
                {
                    mood = "artgood";
                    message = Loc.GetString("imperial-art-good", ("art", ent.Owner), ("word", _random.Next(1, 4)));
                }
                else if (impress >= BadArt)
                {
                    mood = "artok";
                    message = Loc.GetString("imperial-art-ok", ("art", ent.Owner));
                }
                else
                {
                    mood = "artbad";
                    message = Loc.GetString("imperial-art-bad", ("art", ent.Owner));
                }
                break;
        }

        var ev = new ImperialMoodAddEvent(mood, mood, ent);
        RaiseLocalEvent(user, ref ev);
        _popup.PopupEntity(Loc.GetString("imperial-art-appraise-others", ("user", user), ("art", ent.Owner)), user, Robust.Shared.Player.Filter.PvsExcept(user), true);
        _popup.PopupEntity(message, user, user);
    }

    private bool IsHater(EntityUid user)
    {
        if (!_mind.TryGetMind(user, out var mindId, out _) || !_jobs.MindTryGetJob(mindId, out var job))
            return false;
        if (job.ID == Quartermaster)
            return true;
        foreach (var department in CommonerHaters)
        {
            if (_jobs.TryGetDepartment(job.ID, out var dept) && dept.ID == department)
                return true;
        }
        return false;
    }
}
