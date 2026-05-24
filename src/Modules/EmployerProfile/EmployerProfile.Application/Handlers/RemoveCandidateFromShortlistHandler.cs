using EmployerProfile.Domain;
using JobSite.SharedKernel;

namespace EmployerProfile.Application;

public sealed partial class EmployerProfileHandlers
{
    public async Task<Result> Handle(RemoveCandidateFromShortlistCommand command, CancellationToken ct)
    {
        var shortlist = await LoadShortlist(command.UserId, command.ShortlistId, ct); if (shortlist.IsFailure) return Result.Failure(shortlist.Error);
        return await Save(shortlist.Value!, shortlist.Value!.RemoveCandidate(new ShortlistMemberId(command.MemberId), _clock.UtcNow), ct);
    }
}
