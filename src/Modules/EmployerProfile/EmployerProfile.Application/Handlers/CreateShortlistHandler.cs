using EmployerProfile.Domain;
using JobSite.SharedKernel;

namespace EmployerProfile.Application;

public sealed partial class EmployerProfileHandlers
{
    public async Task<Result<Guid>> Handle(CreateShortlistCommand command, CancellationToken ct)
    {
        var profile = await LoadMine(command.UserId, ct); if (profile.IsFailure) return Result.Failure<Guid>(profile.Error);
        var shortlist = Shortlist.Create(profile.Value!.Id, profile.Value.UserId, command.Name, _clock.UtcNow);
        if (shortlist.IsFailure) return Result.Failure<Guid>(shortlist.Error);
        await _shortlists.Add(shortlist.Value!, ct);
        await FlushEvents(shortlist.Value!, ct);
        await _unitOfWork.SaveChanges(ct);
        return Result.Success(shortlist.Value!.Id.Value);
    }
}
