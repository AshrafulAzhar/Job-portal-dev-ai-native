using EmployerProfile.Domain;
using JobSite.SharedKernel;

namespace EmployerProfile.Application;

public sealed partial class EmployerProfileHandlers
{
    public async Task<Result> Handle(RemoveEmployerDocumentCommand command, CancellationToken ct)
    {
        var profile = await LoadMine(command.UserId, ct); if (profile.IsFailure) return Result.Failure(profile.Error);
        return await Save(profile.Value!, profile.Value!.RemoveSupplementaryDocument(new SupplementaryDocumentId(command.DocumentId), _clock.UtcNow), ct);
    }
}
