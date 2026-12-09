using System.Linq;
using Content.Server.Atmos.EntitySystems;
using Content.Server.CartridgeLoader;
using Content.Server.Imperial.Cargo;
using Content.Server.Imperial.Newscaster;
using Content.Server.Station.Systems;
using Content.Shared.Access.Systems;
using Content.Shared.Atmos;
using Content.Shared.CartridgeLoader;
using Content.Shared.Imperial.Ntos;
using Content.Shared.PDA;
using Content.Shared.Roles;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server.Imperial.Ntos;

/// <summary>
/// Программы NtOS TG картриджами КПК: загрузчик NTNet, газета, доска заказов, анализ атмосферы,
/// управление должностями.
/// </summary>
public sealed class ImperialNtosSystem : EntitySystem
{
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly CartridgeLoaderSystem _loader = default!;
    [Dependency] private readonly AccessReaderSystem _access = default!;
    [Dependency] private readonly SharedContainerSystem _container = default!;
    [Dependency] private readonly ImperialNewsNetworkSystem _news = default!;
    [Dependency] private readonly ImperialNewscasterSystem _newscaster = default!;
    [Dependency] private readonly ImperialBankSystem _bank = default!;
    [Dependency] private readonly AtmosphereSystem _atmos = default!;
    [Dependency] private readonly StationSystem _station = default!;
    [Dependency] private readonly StationJobsSystem _jobs = default!;
    [Dependency] private readonly Content.Shared.Inventory.InventorySystem _inventory = default!;

    private const string DownloaderProgram = "ImperialNtosDownloaderCartridge";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ImperialNtosDownloaderComponent, CartridgeUiReadyEvent>((u, c, a) => UpdateDownloader(u, a.Loader));
        SubscribeLocalEvent<ImperialNtosDownloaderComponent, CartridgeMessageEvent>(OnDownloaderMessage);

        SubscribeLocalEvent<ImperialNtosNewsComponent, CartridgeUiReadyEvent>((u, c, a) => UpdateNews((u, c), a.Loader));
        SubscribeLocalEvent<ImperialNtosNewsComponent, CartridgeMessageEvent>(OnNewsMessage);

        SubscribeLocalEvent<ImperialNtosBountyComponent, CartridgeUiReadyEvent>((u, c, a) => UpdateBounty(a.Loader));
        SubscribeLocalEvent<ImperialNtosBountyComponent, CartridgeMessageEvent>(OnBountyMessage);

        SubscribeLocalEvent<ImperialNtosAtmosScanComponent, CartridgeUiReadyEvent>((u, c, a) => UpdateAtmos(a.Loader));
        SubscribeLocalEvent<ImperialNtosAtmosScanComponent, CartridgeMessageEvent>((u, c, a) =>
        {
            if (a is ImperialNtosAtmosRefreshMessage)
                UpdateAtmos(GetEntity(a.LoaderUid));
        });

        SubscribeLocalEvent<ImperialNtosJobsComponent, CartridgeUiReadyEvent>((u, c, a) => UpdateJobs((u, c), a.Loader));
        SubscribeLocalEvent<ImperialNtosJobsComponent, CartridgeMessageEvent>(OnJobsMessage);

        SubscribeLocalEvent<ImperialNewsChangedEvent>(OnNewsChanged);
        SubscribeLocalEvent<Content.Shared.GameTicking.PlayerSpawnCompleteEvent>(OnSpawned);
    }

    /// <summary>Загрузчик NTNet ставится в КПК каждого, кто появился: через него скачиваются остальные программы.</summary>
    private void OnSpawned(Content.Shared.GameTicking.PlayerSpawnCompleteEvent ev)
    {
        foreach (var item in _inventory.GetHandOrInventoryEntities(ev.Mob))
        {
            if (HasComp<CartridgeLoaderComponent>(item))
                _loader.InstallProgram(item, DownloaderProgram, deinstallable: false);
        }
    }

    /// <summary>Владелец устройства: кто держит КПК (для доступа и имени).</summary>
    private EntityUid? Holder(EntityUid loader)
    {
        return _container.TryGetOuterContainer(loader, Transform(loader), out var container) ? container.Owner : null;
    }

    private string OwnerName(EntityUid loader)
    {
        if (TryComp<PdaComponent>(loader, out var pda) && pda.OwnerName != null)
            return pda.OwnerName;
        return Holder(loader) is { } holder ? Name(holder) : Loc.GetString("imperial-newscaster-unknown");
    }

    private string OwnerJob(EntityUid loader)
    {
        if (TryComp<PdaComponent>(loader, out var pda) && pda.ContainedId is { } id &&
            TryComp<Content.Shared.Access.Components.IdCardComponent>(id, out var card))
            return card.LocalizedJobTitle ?? string.Empty;
        return string.Empty;
    }

    // ───────────── Загрузчик NTNet ─────────────

    private void UpdateDownloader(EntityUid program, EntityUid loader)
    {
        if (!TryComp<CartridgeLoaderComponent>(loader, out var loaderComp))
            return;
        var installed = _loader.GetInstalled(loader)
            .Select(p => MetaData(p).EntityPrototype?.ID)
            .ToHashSet();
        var used = _loader.GetInstalled(loader).Count;
        var holder = Holder(loader);
        var access = holder != null ? _access.FindAccessTags(holder.Value).Select(a => a.Id).ToHashSet() : new HashSet<string>();
        var entries = new List<ImperialNtosProgramEntry>();
        foreach (var proto in _proto.EnumeratePrototypes<EntityPrototype>())
        {
            if (proto.Abstract || !proto.TryGetComponent<ImperialNtosProgramComponent>(out var info, EntityManager.ComponentFactory) ||
                !proto.TryGetComponent<CartridgeComponent>(out var cartridge, EntityManager.ComponentFactory))
                continue;
            entries.Add(new ImperialNtosProgramEntry
            {
                Id = proto.ID,
                Name = Loc.GetString(cartridge.ProgramName),
                Description = info.Description is { } desc ? Loc.GetString(desc) : proto.Description,
                Category = info.Category,
                Size = info.Size,
                Installed = installed.Contains(proto.ID),
                // Ноутбук на столе: доступ проверится при скачивании по тому, кто нажал.
                Allowed = info.Access.Count == 0 || holder == null || info.Access.Any(access.Contains),
            });
        }
        entries.Sort((a, b) => string.Compare(a.Category + a.Name, b.Category + b.Name, StringComparison.Ordinal));
        _loader.UpdateCartridgeUiState(loader, new ImperialNtosDownloaderUiState(entries, loaderComp.DiskSpace - used, loaderComp.DiskSpace));
    }

    private void OnDownloaderMessage(Entity<ImperialNtosDownloaderComponent> ent, ref CartridgeMessageEvent args)
    {
        if (args is not ImperialNtosDownloadMessage download)
            return;
        var loader = GetEntity(args.LoaderUid);
        if (!_proto.TryIndex<EntityPrototype>(download.Program, out var proto) ||
            !proto.TryGetComponent<ImperialNtosProgramComponent>(out var info, EntityManager.ComponentFactory))
            return;
        var access = _access.FindAccessTags(args.Actor).Select(a => a.Id).ToHashSet();
        if (info.Access.Count > 0 && !info.Access.Any(access.Contains))
            return;
        _loader.InstallProgram(loader, download.Program);
        UpdateDownloader(ent, loader);
    }

    // ───────────── Газета ─────────────

    private void UpdateNews(Entity<ImperialNtosNewsComponent> ent, EntityUid loader)
    {
        var channels = _news.Channels.Select(c => _news.ToData(c, c.Id == ent.Comp.Viewing)).ToList();
        _loader.UpdateCartridgeUiState(loader, new ImperialNtosNewsUiState(OwnerName(loader), channels, ent.Comp.Viewing,
            _news.Wanted.Active ? _news.ToData(_news.Wanted) : null));
    }

    private void OnNewsMessage(Entity<ImperialNtosNewsComponent> ent, ref CartridgeMessageEvent args)
    {
        var loader = GetEntity(args.LoaderUid);
        switch (args)
        {
            case ImperialNtosNewsViewMessage view when _news.Channel(view.Channel) != null:
                ent.Comp.Viewing = view.Channel;
                break;
            case ImperialNtosNewsPostMessage post when _news.Channel(post.Channel) is { } channel:
            {
                var author = OwnerName(loader);
                var text = post.Text.Trim();
                if (channel.Censored || channel.Locked && channel.Author != author || text.Length <= 1)
                    return;
                _news.SubmitArticle(channel.Name, author, text.Length > 2048 ? text[..2048] : text);
                return;
            }
        }
        UpdateNews(ent, loader);
    }

    // ───────────── Доска заказов ─────────────

    private void UpdateBounty(EntityUid loader)
    {
        var account = Holder(loader) is { } holder ? _bank.AccountOf(holder) : null;
        var requests = _news.Requests.Select(r => new Content.Shared.Imperial.Newscaster.ImperialNewsRequestData
        {
            Owner = r.Owner,
            Value = r.Value,
            Description = r.Description,
            AccountId = r.AccountId,
            Applicants = r.Applicants.Select(a => new Content.Shared.Imperial.Newscaster.ImperialNewsApplicantData { AccountId = a, Name = _bank.Get(a)?.Holder ?? "?" }).ToList(),
        }).ToList();
        _loader.UpdateCartridgeUiState(loader, new ImperialNtosBountyUiState(OwnerName(loader), account?.Id ?? 0, account != null, requests));
    }

    private void OnBountyMessage(Entity<ImperialNtosBountyComponent> ent, ref CartridgeMessageEvent args)
    {
        if (args is not ImperialNtosBountyMessage bounty)
            return;
        _newscaster.Bounty(GetEntity(args.LoaderUid), args.Actor, bounty.Action, bounty.Request, bounty.Applicant, bounty.Value, bounty.Text);
    }

    /// <summary>Новости и заказы изменились — открытые программы КПК обновляются.</summary>
    private void OnNewsChanged(ref ImperialNewsChangedEvent ev)
    {
        var news = EntityQueryEnumerator<ImperialNtosNewsComponent>();
        while (news.MoveNext(out var uid, out var comp))
        {
            if (Loader(uid) is { } loader && Active(loader, uid))
                UpdateNews((uid, comp), loader);
        }
        var bounties = EntityQueryEnumerator<ImperialNtosBountyComponent>();
        while (bounties.MoveNext(out var uid, out _))
        {
            if (Loader(uid) is { } loader && Active(loader, uid))
                UpdateBounty(loader);
        }
    }

    private EntityUid? Loader(EntityUid program)
    {
        return _container.TryGetContainingContainer((program, null, null), out var container) && HasComp<CartridgeLoaderComponent>(container.Owner)
            ? container.Owner
            : null;
    }

    private bool Active(EntityUid loader, EntityUid program) =>
        TryComp<CartridgeLoaderComponent>(loader, out var comp) && comp.ActiveProgram == program;

    // ───────────── Анализ атмосферы ─────────────

    private void UpdateAtmos(EntityUid loader)
    {
        var gases = new List<ImperialNtosGasEntry>();
        var pressure = 0f;
        var temperature = 0f;
        if (_atmos.GetContainingMixture(loader, true) is { } mixture)
        {
            pressure = mixture.Pressure;
            temperature = mixture.Temperature;
            var total = mixture.TotalMoles;
            for (var i = 0; i < Atmospherics.TotalNumberOfGases; i++)
            {
                var moles = mixture.GetMoles(i);
                if (moles <= 0.01f)
                    continue;
                gases.Add(new ImperialNtosGasEntry
                {
                    Gas = Loc.GetString(_atmos.GetGas(i).Name),
                    Moles = moles,
                    Percent = total > 0 ? moles / total * 100f : 0,
                });
            }
        }
        _loader.UpdateCartridgeUiState(loader, new ImperialNtosAtmosUiState(pressure, temperature, gases));
    }

    // ───────────── Управление должностями ─────────────

    private bool Authorized(Entity<ImperialNtosJobsComponent> ent, EntityUid user)
    {
        var access = _access.FindAccessTags(user).Select(a => a.Id).ToHashSet();
        return ent.Comp.Access.Any(access.Contains);
    }

    private void UpdateJobs(Entity<ImperialNtosJobsComponent> ent, EntityUid loader)
    {
        var holder = Holder(loader);
        var station = _station.GetOwningStation(loader);
        var jobs = new List<ImperialNtosJobEntry>();
        if (station != null)
        {
            foreach (var (job, slots) in _jobs.GetJobs(station.Value))
            {
                if (ent.Comp.Blacklist.Contains(job) || !_proto.TryIndex(job, out var jobProto))
                    continue;
                jobs.Add(new ImperialNtosJobEntry { Id = job, Name = jobProto.LocalizedName, Slots = slots });
            }
        }
        jobs.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.Ordinal));
        _loader.UpdateCartridgeUiState(loader, new ImperialNtosJobsUiState(holder != null && Authorized(ent, holder.Value), jobs));
    }

    /// <summary>Открыть или закрыть одно место (TG: не больше 5 открытых сверх начального).</summary>
    private void OnJobsMessage(Entity<ImperialNtosJobsComponent> ent, ref CartridgeMessageEvent args)
    {
        if (args is not ImperialNtosJobsAdjustMessage adjust || !Authorized(ent, args.Actor) || ent.Comp.Blacklist.Contains(adjust.Job))
            return;
        var loader = GetEntity(args.LoaderUid);
        if (_station.GetOwningStation(loader) is not { } station || !_proto.TryIndex<JobPrototype>(adjust.Job, out var job))
            return;
        if (_jobs.TryGetJobSlot(station, job, out var slots) && slots == null)
            return;
        _jobs.TryAdjustJobSlot(station, job, Math.Sign(adjust.Delta), clamp: true);
        UpdateJobs(ent, loader);
    }
}
