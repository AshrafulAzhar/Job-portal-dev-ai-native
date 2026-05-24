using JobSite.SharedKernel;

namespace EmployerProfile.Application;

public sealed partial class EmployerProfileHandlers
{
    public async Task<Result<EmployerProfileDto>> Handle(GetMyEmployerProfileQuery query, CancellationToken ct)
    {
        var profile = await LoadMine(query.UserId, ct);
        return profile.IsFailure ? Result.Failure<EmployerProfileDto>(profile.Error) : Result.Success(ToDto(profile.Value!));
    }
}
