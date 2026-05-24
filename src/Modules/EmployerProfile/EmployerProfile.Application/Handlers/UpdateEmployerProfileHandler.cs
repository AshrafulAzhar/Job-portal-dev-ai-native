using EmployerProfile.Domain;
using JobSite.SharedKernel;

namespace EmployerProfile.Application;

public sealed partial class EmployerProfileHandlers
{
    public async Task<Result> Handle(UpdateEmployerProfileCommand command, CancellationToken ct)
    {
        var profile = await LoadMine(command.UserId, ct); if (profile.IsFailure) return Result.Failure(profile.Error);
        var name = string.IsNullOrWhiteSpace(command.CompanyName) ? null : CompanyName.Create(command.CompanyName).Value;
        var website = string.IsNullOrWhiteSpace(command.Website) ? null : WebsiteUrl.Create(command.Website).Value;
        Address? address = null;
        if (command.Address is not null)
        {
            var created = Address.Create(command.Address.Line1, command.Address.Line2, command.Address.City, command.Address.District, command.Address.Postcode, command.Address.Country);
            if (created.IsFailure) return created;
            address = created.Value;
        }
        var description = command.Description is null ? null : CompanyDescription.Create(command.Description).Value;
        return await Save(profile.Value!, profile.Value!.UpdateCompanyInformation(name, website, command.Industry, command.CompanySize, address, description, _clock.UtcNow), ct);
    }
}
