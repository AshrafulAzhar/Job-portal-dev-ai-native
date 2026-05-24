using JobSite.SharedKernel;

namespace EmployerProfile.Application;

public sealed partial class EmployerProfileHandlers
{
    public async Task<Result> Handle(ResubmitEmployerVerificationCommand command, CancellationToken ct)
    {
        var profile = await LoadMine(command.UserId, ct); if (profile.IsFailure) return Result.Failure(profile.Error);
        if (profile.Value!.Verification.LastAttemptUtc is not null && profile.Value.UpdatedOnUtc <= profile.Value.Verification.LastAttemptUtc)
            return Result.Failure(CommonErrors.Conflict("E-VERIFY-NO-CHANGES", "Company information must be edited before resubmission."));
        return await Save(profile.Value, profile.Value.ResubmitForVerification(_clock.UtcNow), ct);
    }
}
