using JobSite.SharedKernel;

namespace EmployerProfile.Application;

public sealed partial class EmployerProfileHandlers
{
    public async Task<Result<VerificationStatusDto>> Handle(GetEmployerVerificationStatusQuery query, CancellationToken ct)
    {
        var profile = await LoadMine(query.UserId, ct);
        return profile.IsFailure ? Result.Failure<VerificationStatusDto>(profile.Error) : Result.Success(ToVerificationDto(profile.Value!));
    }
}
