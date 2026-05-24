using JobSite.SharedKernel;

namespace EmployerProfile.Application;

public sealed partial class EmployerProfileHandlers
{
    public async Task<Result<EmployerDashboardDto>> Handle(GetEmployerDashboardQuery query, CancellationToken ct)
    {
        var profile = await LoadMine(query.UserId, ct); if (profile.IsFailure) return Result.Failure<EmployerDashboardDto>(profile.Error);
        var lists = await _shortlists.GetByEmployerProfileId(profile.Value!.Id, ct);
        return Result.Success(await _dashboard.GetDashboard(query.UserId, lists.Count(x => !x.IsDeleted), ct));
    }
}
