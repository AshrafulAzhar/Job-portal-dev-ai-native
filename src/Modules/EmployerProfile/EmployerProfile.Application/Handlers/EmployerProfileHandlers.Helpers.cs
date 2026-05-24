using EmployerProfile.Contracts;
using EmployerProfile.Domain;
using JobSite.SharedKernel;

namespace EmployerProfile.Application;

public sealed partial class EmployerProfileHandlers
{
    private async Task<Result<Domain.EmployerProfile>> LoadMine(Guid userId, CancellationToken ct)
    {
        var profile = await _profiles.GetByUserId(userId, ct);
        return profile is null ? Result.Failure<Domain.EmployerProfile>(CommonErrors.NotFound("Employer profile not found.")) : Result.Success(profile);
    }

    private async Task<Result<Shortlist>> LoadShortlist(Guid userId, Guid shortlistId, CancellationToken ct)
    {
        var profile = await LoadMine(userId, ct); if (profile.IsFailure) return Result.Failure<Shortlist>(profile.Error);
        var shortlist = await _shortlists.GetById(new ShortlistId(shortlistId), ct);
        return shortlist is null || shortlist.EmployerProfileId != profile.Value!.Id || shortlist.IsDeleted
            ? Result.Failure<Shortlist>(CommonErrors.NotFound("Shortlist not found."))
            : Result.Success(shortlist);
    }

    private async Task<Result> Save(AggregateRoot<EmployerProfileId> aggregate, Result result, CancellationToken ct)
    {
        if (result.IsFailure) return result;
        await _profiles.Update((Domain.EmployerProfile)aggregate, ct);
        await FlushEvents(aggregate, ct);
        await _unitOfWork.SaveChanges(ct);
        return Result.Success();
    }

    private async Task<Result> Save(Shortlist aggregate, Result result, CancellationToken ct)
    {
        if (result.IsFailure) return result;
        await _shortlists.Update(aggregate, ct);
        await FlushEvents(aggregate, ct);
        await _unitOfWork.SaveChanges(ct);
        return Result.Success();
    }

    private async Task FlushEvents<TId>(AggregateRoot<TId> aggregate, CancellationToken ct)
    {
        foreach (var domainEvent in aggregate.DomainEvents.OfType<IIntegrationEvent>())
            await _outbox.Add(domainEvent, ct);
        aggregate.ClearDomainEvents();
    }

    public static EmployerProfileDto ToDto(Domain.EmployerProfile p) =>
        new(p.Id.Value, p.UserId, p.Status.ToString(), p.CompanyName.Value, p.Email.Value, p.Mobile.Value, p.CompanyIdentifier.Value, p.Website?.Value, p.Industry, p.CompanySize?.ToString(),
            p.Address is null ? null : new AddressDto(p.Address.Line1, p.Address.Line2, p.Address.City, p.Address.District, p.Address.Postcode, p.Address.Country),
            p.Description?.Value, p.Logo is null ? null : ToFileDto(null, p.Logo), p.Images.Select(x => ToFileDto(x.Id.Value, x.File)).ToArray(), p.Documents.Select(x => ToFileDto(x.Id.Value, x.File)).ToArray(), ToVerificationDto(p), p.Completeness.Level1Complete, p.Completeness.Level2Complete, p.IsVerified);

    public static FileDto ToFileDto(Guid? id, FileReference f) => new(id, f.StorageKey, f.OriginalFileName, f.MimeType, f.SizeBytes);

    public static VerificationStatusDto ToVerificationDto(Domain.EmployerProfile p)
    {
        var next = p.Status switch
        {
            EmployerProfileStatus.PendingActivation => "Activate account with OTP.",
            EmployerProfileStatus.PendingVerification => "Complete Level 2 and request verification.",
            EmployerProfileStatus.PendingManualVerification => "Manual review is pending.",
            EmployerProfileStatus.Rejected => "Edit company information and resubmit.",
            EmployerProfileStatus.Verified => "Employer is verified.",
            _ => "Profile is not active."
        };
        return new VerificationStatusDto(p.Status.ToString(), p.Verification.Outcome.ToString(), p.Verification.EvidenceRef, p.Verification.RejectionReason, next);
    }

    public static ShortlistDetailDto ToShortlistDetail(Shortlist s) =>
        new(s.Id.Value, s.Name, s.Members.Select(m => new ShortlistMemberDto(m.Id.Value, m.CandidateUserId, m.MatchScore, m.AddedOnUtc)).ToArray());
}
