using JobSite.SharedKernel;

namespace EmployerProfile.Application;

public sealed partial class EmployerProfileHandlers
{
    public async Task<Result<IReadOnlyCollection<MatchedCandidateDto>>> Handle(GetMatchedCandidatesQuery query, CancellationToken ct) =>
        Result.Success(await _dashboard.GetMatchedCandidates(query.UserId, ct));
}
