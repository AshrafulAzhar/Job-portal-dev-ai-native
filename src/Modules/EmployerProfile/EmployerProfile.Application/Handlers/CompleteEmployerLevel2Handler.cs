using EmployerProfile.Domain;
using JobSite.SharedKernel;

namespace EmployerProfile.Application;

public sealed partial class EmployerProfileHandlers
{
    public async Task<Result> Handle(CompleteEmployerLevel2Command command, CancellationToken ct)
    {
        var profile = await LoadMine(command.UserId, ct); if (profile.IsFailure) return Result.Failure(profile.Error);
        var website = string.IsNullOrWhiteSpace(command.Website) ? null : WebsiteUrl.Create(command.Website).Value;
        if (!string.IsNullOrWhiteSpace(command.Website) && website is null) return Result.Failure(CommonErrors.Validation("E-REG-INVALID-WEBSITE", "Website is invalid."));
        var address = Address.Create(command.Address.Line1, command.Address.Line2, command.Address.City, command.Address.District, command.Address.Postcode, command.Address.Country);
        if (address.IsFailure) return address;
        var description = CompanyDescription.Create(command.Description); if (description.IsFailure) return description;
        var result = profile.Value!.CompleteLevel2(website, command.Industry, command.CompanySize, address.Value!, description.Value!, _clock.UtcNow);
        return await Save(profile.Value!, result, ct);
    }
}
