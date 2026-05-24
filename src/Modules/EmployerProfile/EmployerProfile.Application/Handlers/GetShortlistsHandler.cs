using JobSite.SharedKernel;

namespace EmployerProfile.Application;

public sealed partial class EmployerProfileHandlers
{
    public async Task<Result<IReadOnlyCollection<ShortlistDto>>> Handle(GetShortlistsQuery query, CancellationToken ct)
    {
        var profile = await LoadMine(query.UserId, ct); if (profile.IsFailure) return Result.Failure<IReadOnlyCollection<ShortlistDto>>(profile.Error);
        var lists = await _shortlists.GetByEmployerProfileId(profile.Value!.Id, ct);
        return Result.Success<IReadOnlyCollection<ShortlistDto>>(lists.Where(x => !x.IsDeleted).Select(x => new ShortlistDto(x.Id.Value, x.Name, x.Members.Count)).ToArray());
    }
}
