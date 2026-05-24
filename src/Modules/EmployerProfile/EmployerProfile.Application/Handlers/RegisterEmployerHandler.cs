using EmployerProfile.Domain;
using JobSite.SharedKernel;

namespace EmployerProfile.Application;

public sealed partial class EmployerProfileHandlers
{
    public async Task<Result<Guid>> Handle(RegisterEmployerCommand command, CancellationToken ct)
    {
        var companyName = CompanyName.Create(command.CompanyName); if (companyName.IsFailure) return Result.Failure<Guid>(companyName.Error);
        var email = EmailAddress.Create(command.Email); if (email.IsFailure) return Result.Failure<Guid>(email.Error);
        var mobile = MobileNumber.Create(command.Mobile); if (mobile.IsFailure) return Result.Failure<Guid>(mobile.Error);
        var companyId = CompanyIdentifier.Create(command.CompanyIdentifier); if (companyId.IsFailure) return Result.Failure<Guid>(companyId.Error);
        if (string.IsNullOrWhiteSpace(command.Password)) return Result.Failure<Guid>(CommonErrors.Validation("E-REG-INVALID-PASSWORD", "Password is required."));
        if (await _profiles.CompanyIdentifierExists(companyId.Value!, ct)) return Result.Failure<Guid>(CommonErrors.Conflict("E-REG-DUPLICATE", "Company identifier already exists."));

        var provisioned = await _identity.ProvisionCredential(email.Value!.Value, mobile.Value!.Value, command.Password, "Employer", ct);
        if (provisioned.IsFailure) return Result.Failure<Guid>(provisioned.Error);

        var profile = Domain.EmployerProfile.Register(provisioned.Value!.UserId, companyName.Value!, email.Value!, mobile.Value!, companyId.Value!, _clock.UtcNow).Value!;
        await _profiles.Add(profile, ct);
        await FlushEvents(profile, ct);
        await _unitOfWork.SaveChanges(ct);
        return Result.Success(profile.Id.Value);
    }
}
