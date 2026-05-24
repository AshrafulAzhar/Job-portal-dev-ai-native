using EmployerProfile.Contracts;
using EmployerProfile.Domain;
using JobSite.SharedKernel;

namespace EmployerProfile.Application;

public interface IClock { DateTime UtcNow { get; } }
public sealed class SystemClock : IClock { public DateTime UtcNow => DateTime.UtcNow; }

public sealed record RegisterEmployerCommand(string CompanyName, string Email, string Mobile, string CompanyIdentifier, string Password);
public sealed record CompleteEmployerLevel2Command(Guid UserId, string? Website, string Industry, CompanySize CompanySize, AddressDto Address, string? Description);
public sealed record RequestEmployerVerificationCommand(Guid UserId, string RegistryRef);
public sealed record ApproveEmployerVerificationCommand(Guid EmployerProfileId, Guid AdminId, string EvidenceRef);
public sealed record RejectEmployerVerificationCommand(Guid EmployerProfileId, Guid AdminId, string Reason);
public sealed record ResubmitEmployerVerificationCommand(Guid UserId);
public sealed record UpdateEmployerProfileCommand(Guid UserId, string? CompanyName, string? Website, string? Industry, CompanySize? CompanySize, AddressDto? Address, string? Description);
public sealed record UploadEmployerLogoCommand(Guid UserId, UploadFile File);
public sealed record UploadCompanyImageCommand(Guid UserId, UploadFile File);
public sealed record RemoveCompanyImageCommand(Guid UserId, Guid ImageId);
public sealed record UploadEmployerDocumentCommand(Guid UserId, UploadFile File, DocumentKind Kind);
public sealed record RemoveEmployerDocumentCommand(Guid UserId, Guid DocumentId);
public sealed record CreateShortlistCommand(Guid UserId, string Name);
public sealed record RenameShortlistCommand(Guid UserId, Guid ShortlistId, string Name);
public sealed record DeleteShortlistCommand(Guid UserId, Guid ShortlistId);
public sealed record AddCandidateToShortlistCommand(Guid UserId, Guid ShortlistId, Guid CandidateUserId, int? MatchScore);
public sealed record RemoveCandidateFromShortlistCommand(Guid UserId, Guid ShortlistId, Guid MemberId);

public sealed record GetMyEmployerProfileQuery(Guid UserId);
public sealed record GetEmployerVerificationStatusQuery(Guid UserId);
public sealed record GetPublicEmployerProfileQuery(Guid EmployerProfileId);
public sealed record GetEmployerDashboardQuery(Guid UserId);
public sealed record GetEmployerJobPostingsQuery(Guid UserId);
public sealed record GetMatchedCandidatesQuery(Guid UserId);
public sealed record GetShortlistsQuery(Guid UserId);
public sealed record GetShortlistQuery(Guid UserId, Guid ShortlistId);

public sealed record AddressDto(string Line1, string? Line2, string City, string District, string Postcode, string Country);
public sealed record UploadFile(string FileName, string MimeType, long SizeBytes, Stream Content);
public sealed record EmployerProfileDto(Guid Id, Guid UserId, string Status, string CompanyName, string Email, string Mobile, string CompanyIdentifier, string? Website, string? Industry, string? CompanySize, AddressDto? Address, string? Description, FileDto? Logo, IReadOnlyCollection<FileDto> Images, IReadOnlyCollection<FileDto> Documents, VerificationStatusDto Verification, bool Level1Complete, bool Level2Complete, bool IsVerified);
public sealed record FileDto(Guid? Id, string StorageKey, string OriginalFileName, string MimeType, long SizeBytes);
public sealed record VerificationStatusDto(string Status, string Outcome, string? EvidenceRef, string? RejectionReason, string NextSteps);
public sealed record DashboardPostingDto(Guid PostingId, Guid EmployerUserId, string Title, string Status, DateTime LastEventOnUtc);
public sealed record DashboardApplicationDto(Guid ApplicationId, Guid EmployerUserId, Guid PostingId, Guid JobSeekerId, DateTime SubmittedOnUtc);
public sealed record MatchedCandidateDto(Guid Id, Guid EmployerUserId, Guid PostingId, Guid CandidateUserId, int MatchScore, DateTime GeneratedOnUtc, string CandidateName);
public sealed record EmployerDashboardDto(int ActivePostingCount, int TotalApplicationCount, int MatchedCandidateCount, int ShortlistCount);
public sealed record ShortlistDto(Guid Id, string Name, int MemberCount);
public sealed record ShortlistDetailDto(Guid Id, string Name, IReadOnlyCollection<ShortlistMemberDto> Members);
public sealed record ShortlistMemberDto(Guid Id, Guid CandidateUserId, int? MatchScore, DateTime AddedOnUtc);

public sealed record ProvisionedIdentity(Guid UserId);

public interface IIdentityProvisioningApi
{
    Task<Result<ProvisionedIdentity>> ProvisionCredential(string email, string mobile, string password, string role, CancellationToken cancellationToken);
}

public interface IVirusScanner
{
    Task<VirusScanResult> Scan(FileReference file, CancellationToken cancellationToken);
}

public interface IObjectStorage
{
    Task<FileReference> Store(UploadFile file, CancellationToken cancellationToken);
    Task Delete(string storageKey, CancellationToken cancellationToken);
}

public interface IEmployerProfileRepository
{
    Task<EmployerProfile.Domain.EmployerProfile?> GetById(EmployerProfileId id, CancellationToken cancellationToken);
    Task<EmployerProfile.Domain.EmployerProfile?> GetByUserId(Guid userId, CancellationToken cancellationToken);
    Task<bool> CompanyIdentifierExists(CompanyIdentifier companyIdentifier, CancellationToken cancellationToken);
    Task Add(EmployerProfile.Domain.EmployerProfile profile, CancellationToken cancellationToken);
    Task Update(EmployerProfile.Domain.EmployerProfile profile, CancellationToken cancellationToken);
}

public interface IShortlistRepository
{
    Task<Shortlist?> GetById(ShortlistId id, CancellationToken cancellationToken);
    Task<IReadOnlyCollection<Shortlist>> GetByEmployerProfileId(EmployerProfileId employerProfileId, CancellationToken cancellationToken);
    Task Add(Shortlist shortlist, CancellationToken cancellationToken);
    Task Update(Shortlist shortlist, CancellationToken cancellationToken);
}

public interface IDashboardProjectionStore
{
    Task UpsertPosting(DashboardPostingDto posting, CancellationToken cancellationToken);
    Task AddApplication(DashboardApplicationDto application, CancellationToken cancellationToken);
    Task UpsertMatchedCandidate(MatchedCandidateDto candidate, CancellationToken cancellationToken);
    Task<EmployerDashboardDto> GetDashboard(Guid employerUserId, int shortlistCount, CancellationToken cancellationToken);
    Task<IReadOnlyCollection<DashboardPostingDto>> GetPostings(Guid employerUserId, CancellationToken cancellationToken);
    Task<IReadOnlyCollection<MatchedCandidateDto>> GetMatchedCandidates(Guid employerUserId, CancellationToken cancellationToken);
}

public interface IOutboxWriter
{
    Task Add(IIntegrationEvent integrationEvent, CancellationToken cancellationToken);
}

public interface IInboxStore
{
    Task<bool> HasProcessed(Guid eventId, CancellationToken cancellationToken);
    Task MarkProcessed(Guid eventId, CancellationToken cancellationToken);
}

public interface IEmployerProfileUnitOfWork
{
    Task SaveChanges(CancellationToken cancellationToken);
}

public sealed partial class EmployerProfileHandlers
{
    private readonly IEmployerProfileRepository _profiles;
    private readonly IShortlistRepository _shortlists;
    private readonly IDashboardProjectionStore _dashboard;
    private readonly IIdentityProvisioningApi _identity;
    private readonly IObjectStorage _storage;
    private readonly IVirusScanner _scanner;
    private readonly IOutboxWriter _outbox;
    private readonly IEmployerProfileUnitOfWork _unitOfWork;
    private readonly IClock _clock;

    public EmployerProfileHandlers(
        IEmployerProfileRepository profiles,
        IShortlistRepository shortlists,
        IDashboardProjectionStore dashboard,
        IIdentityProvisioningApi identity,
        IObjectStorage storage,
        IVirusScanner scanner,
        IOutboxWriter outbox,
        IEmployerProfileUnitOfWork unitOfWork,
        IClock clock)
    {
        _profiles = profiles;
        _shortlists = shortlists;
        _dashboard = dashboard;
        _identity = identity;
        _storage = storage;
        _scanner = scanner;
        _outbox = outbox;
        _unitOfWork = unitOfWork;
        _clock = clock;
    }
}

public sealed class EmployerProfileIntegrationEventHandlers(IEmployerProfileRepository profiles, IDashboardProjectionStore dashboard, IInboxStore inbox, IEmployerProfileUnitOfWork unitOfWork, IClock clock)
{
    public async Task Handle(UserAccountActivatedIntegrationEvent e, CancellationToken ct) =>
        await Process(e.EventId, ct, async () => { var p = await profiles.GetByUserId(e.UserId, ct); if (p is not null) { p.Activate(clock.UtcNow); await profiles.Update(p, ct); } });

    public async Task Handle(AccountDeactivatedIntegrationEvent e, CancellationToken ct) =>
        await Process(e.EventId, ct, async () => { var p = await profiles.GetByUserId(e.UserId, ct); if (p is not null) { p.Deactivate(clock.UtcNow); await profiles.Update(p, ct); } });

    public async Task Handle(UserAccountSuspendedIntegrationEvent e, CancellationToken ct) =>
        await Process(e.EventId, ct, async () => { var p = await profiles.GetByUserId(e.UserId, ct); if (p is not null) { p.Suspend(e.Reason, clock.UtcNow); await profiles.Update(p, ct); } });

    public async Task Handle(UserAccountReinstatedIntegrationEvent e, CancellationToken ct) =>
        await Process(e.EventId, ct, async () => { var p = await profiles.GetByUserId(e.UserId, ct); if (p is not null) { p.Reinstate(clock.UtcNow); await profiles.Update(p, ct); } });

    public async Task Handle(EmployerVerifiedByGovernmentIntegrationEvent e, CancellationToken ct) =>
        await Process(e.EventId, ct, async () => { var p = await profiles.GetById(new EmployerProfileId(e.EmployerProfileId), ct); if (p is not null) { p.RecordAutomaticVerificationPassed(e.Registry, clock.UtcNow); await profiles.Update(p, ct); } });

    public async Task Handle(EmployerVerificationFailedByGovernmentIntegrationEvent e, CancellationToken ct) =>
        await Process(e.EventId, ct, async () => { var p = await profiles.GetById(new EmployerProfileId(e.EmployerProfileId), ct); if (p is not null) { p.RecordAutomaticVerificationFailed(clock.UtcNow); await profiles.Update(p, ct); } });

    public async Task Handle(JobPostingPublishedIntegrationEvent e, CancellationToken ct) =>
        await Process(e.EventId, ct, () => dashboard.UpsertPosting(new DashboardPostingDto(e.PostingId, e.EmployerId, e.Title, "Published", e.At), ct));

    public async Task Handle(JobPostingClosedIntegrationEvent e, CancellationToken ct) =>
        await Process(e.EventId, ct, () => dashboard.UpsertPosting(new DashboardPostingDto(e.PostingId, e.EmployerId, e.Title ?? "", e.Status, e.At), ct));

    public async Task Handle(ApplicationSubmittedIntegrationEvent e, CancellationToken ct) =>
        await Process(e.EventId, ct, () => dashboard.AddApplication(new DashboardApplicationDto(e.ApplicationId, e.EmployerId, e.PostingId, e.JobSeekerId, e.At), ct));

    public async Task Handle(CandidateRecommendationGeneratedIntegrationEvent e, CancellationToken ct) =>
        await Process(e.EventId, ct, async () =>
        {
            foreach (var candidate in e.Candidates)
                await dashboard.UpsertMatchedCandidate(new MatchedCandidateDto(Guid.NewGuid(), e.EmployerId, e.PostingId, candidate.CandidateUserId, candidate.MatchScore, e.At, candidate.CandidateName), ct);
        });

    private async Task Process(Guid eventId, CancellationToken ct, Func<Task> action)
    {
        if (await inbox.HasProcessed(eventId, ct)) return;
        await action();
        await inbox.MarkProcessed(eventId, ct);
        await unitOfWork.SaveChanges(ct);
    }
}

public sealed record UserAccountActivatedIntegrationEvent(Guid EventId, Guid UserId, DateTime ActivatedAt);
public sealed record AccountDeactivatedIntegrationEvent(Guid EventId, Guid UserId, DateTime DeactivatedAt);
public sealed record UserAccountSuspendedIntegrationEvent(Guid EventId, Guid UserId, string Reason);
public sealed record UserAccountReinstatedIntegrationEvent(Guid EventId, Guid UserId);
public sealed record EmployerVerifiedByGovernmentIntegrationEvent(Guid EventId, Guid EmployerProfileId, string Registry, DateTime At);
public sealed record EmployerVerificationFailedByGovernmentIntegrationEvent(Guid EventId, Guid EmployerProfileId, string Reason, DateTime At);
public sealed record JobPostingPublishedIntegrationEvent(Guid EventId, Guid PostingId, Guid EmployerId, string Title, DateTime At);
public sealed record JobPostingClosedIntegrationEvent(Guid EventId, Guid PostingId, Guid EmployerId, string? Title, string Status, DateTime At);
public sealed record ApplicationSubmittedIntegrationEvent(Guid EventId, Guid ApplicationId, Guid EmployerId, Guid PostingId, Guid JobSeekerId, DateTime At);
public sealed record CandidateRecommendationGeneratedIntegrationEvent(Guid EventId, Guid EmployerId, Guid PostingId, IReadOnlyCollection<CandidateRecommendationItem> Candidates, DateTime At);
public sealed record CandidateRecommendationItem(Guid CandidateUserId, int MatchScore, string CandidateName);
