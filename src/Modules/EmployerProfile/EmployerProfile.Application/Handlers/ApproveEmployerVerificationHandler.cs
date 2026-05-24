using EmployerProfile.Domain;
using JobSite.SharedKernel;

namespace EmployerProfile.Application;

public sealed partial class EmployerProfileHandlers
{
    public async Task<Result> Handle(ApproveEmployerVerificationCommand command, CancellationToken ct)
    {
        var profile = await _profiles.GetById(new EmployerProfileId(command.EmployerProfileId), ct);
        if (profile is null) return Result.Failure(CommonErrors.NotFound());
        return await Save(profile, profile.ApproveManualVerification(command.AdminId, command.EvidenceRef, _clock.UtcNow), ct);
    }
}
