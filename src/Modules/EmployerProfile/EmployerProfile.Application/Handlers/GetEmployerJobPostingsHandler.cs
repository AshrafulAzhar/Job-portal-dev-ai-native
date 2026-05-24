using JobSite.SharedKernel;

namespace EmployerProfile.Application;

public sealed partial class EmployerProfileHandlers
{
    public async Task<Result<IReadOnlyCollection<DashboardPostingDto>>> Handle(GetEmployerJobPostingsQuery query, CancellationToken ct) =>
        Result.Success(await _dashboard.GetPostings(query.UserId, ct));
}
