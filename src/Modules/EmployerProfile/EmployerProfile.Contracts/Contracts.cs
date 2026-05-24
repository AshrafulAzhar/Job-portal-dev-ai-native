using JobSite.SharedKernel;

namespace EmployerProfile.Contracts;

public sealed record EmployerRegisteredIntegrationEvent(
    Guid EventId,
    DateTime OccurredOnUtc,
    Guid EmployerProfileId,
    Guid UserId,
    string CompanyName,
    DateTime At) : IIntegrationEvent;

public sealed record EmployerProfileUpdatedIntegrationEvent(
    Guid EventId,
    DateTime OccurredOnUtc,
    Guid EmployerProfileId,
    IReadOnlyCollection<string> ChangedFields,
    DateTime At) : IIntegrationEvent;

public sealed record EmployerVerificationRequestedIntegrationEvent(
    Guid EventId,
    DateTime OccurredOnUtc,
    Guid EmployerProfileId,
    string RegistryRef,
    DateTime At) : IIntegrationEvent;

public sealed record EmployerVerifiedIntegrationEvent(
    Guid EventId,
    DateTime OccurredOnUtc,
    Guid EmployerProfileId,
    DateTime VerifiedAt,
    string EvidenceRef) : IIntegrationEvent;

public sealed record EmployerVerificationFailedIntegrationEvent(
    Guid EventId,
    DateTime OccurredOnUtc,
    Guid EmployerProfileId,
    string Reason,
    DateTime At) : IIntegrationEvent;

public sealed record EmployerManualVerificationRequiredIntegrationEvent(
    Guid EventId,
    DateTime OccurredOnUtc,
    Guid EmployerProfileId,
    string Reason,
    DateTime At) : IIntegrationEvent;

public sealed record CandidateSavedToTalentPoolIntegrationEvent(
    Guid EventId,
    DateTime OccurredOnUtc,
    Guid EmployerId,
    Guid JobSeekerId,
    Guid PoolId,
    DateTime At) : IIntegrationEvent;

public sealed record EmployerSummaryDto(Guid EmployerProfileId, Guid UserId, string CompanyName, bool IsVerified);
public sealed record PublicEmployerProfileDto(Guid EmployerProfileId, string CompanyName, string? LogoUrl, string? Description, bool VerifiedBadge, IReadOnlyCollection<string> ImageUrls);

public interface IEmployerProfilePublicApi
{
    Task<bool> IsVerified(Guid employerUserId, CancellationToken cancellationToken = default);
    Task<EmployerSummaryDto?> GetEmployerSummary(Guid employerUserId, CancellationToken cancellationToken = default);
    Task<PublicEmployerProfileDto?> GetPublicProfile(Guid employerProfileId, CancellationToken cancellationToken = default);
}
