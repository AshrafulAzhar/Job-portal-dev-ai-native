using EmployerProfile.Contracts;
using EmployerProfile.Domain;
using JobSite.SharedKernel;

namespace EmployerProfile.Application;

public sealed partial class EmployerProfileHandlers
{
    public async Task<Result<PublicEmployerProfileDto>> Handle(GetPublicEmployerProfileQuery query, CancellationToken ct)
    {
        var profile = await _profiles.GetById(new EmployerProfileId(query.EmployerProfileId), ct);
        if (profile is null || profile.Status is EmployerProfileStatus.Suspended or EmployerProfileStatus.Deactivated or EmployerProfileStatus.Rejected)
            return Result.Failure<PublicEmployerProfileDto>(CommonErrors.NotFound());
        return Result.Success(new PublicEmployerProfileDto(profile.Id.Value, profile.CompanyName.Value, profile.Logo?.StorageKey, profile.Description?.Value, profile.IsVerified, profile.Images.Select(x => x.File.StorageKey).ToArray()));
    }
}
