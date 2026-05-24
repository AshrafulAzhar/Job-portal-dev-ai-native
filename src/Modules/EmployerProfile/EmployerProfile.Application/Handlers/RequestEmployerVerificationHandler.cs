using JobSite.SharedKernel;

namespace EmployerProfile.Application;

public sealed partial class EmployerProfileHandlers
{
    public async Task<Result> Handle(RequestEmployerVerificationCommand command, CancellationToken ct)
    {
        var profile = await LoadMine(command.UserId, ct); if (profile.IsFailure) return Result.Failure(profile.Error);
        return await Save(profile.Value!, profile.Value!.BeginAutomaticVerification(command.RegistryRef, _clock.UtcNow), ct);
    }
}
