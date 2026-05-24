using EmployerProfile.Domain;
using DomainProfile = EmployerProfile.Domain.EmployerProfile;

namespace EmployerProfile.Domain.Tests;

public class EmployerProfileDomainTests
{
    [Fact]
    public void Register_creates_pending_activation_profile_and_integration_event()
    {
        var profile = CreateProfile();

        Assert.Equal(EmployerProfileStatus.PendingActivation, profile.Status);
        Assert.True(profile.Completeness.Level1Complete);
        Assert.Single(profile.DomainEvents);
    }

    [Fact]
    public void Pending_activation_cannot_begin_verification()
    {
        var result = CreateProfile().BeginAutomaticVerification("RJSC-123", DateTime.UtcNow);

        Assert.True(result.IsFailure);
        Assert.Equal("E-VERIFY-WRONG-STATUS", result.Error.Code);
    }

    [Fact]
    public void Verification_pass_grants_verified_badge()
    {
        var profile = CreateActivatedLevel2Profile();

        Assert.True(profile.BeginAutomaticVerification("RJSC-123", DateTime.UtcNow).IsSuccess);
        Assert.True(profile.RecordAutomaticVerificationPassed("gov:RJSC-123", DateTime.UtcNow).IsSuccess);

        Assert.Equal(EmployerProfileStatus.Verified, profile.Status);
        Assert.True(profile.IsVerified);
    }

    [Fact]
    public void Sixth_company_image_is_rejected()
    {
        var profile = CreateActivatedLevel2Profile();
        var clean = VirusScanResult.Clean(DateTime.UtcNow);

        for (var i = 0; i < 5; i++)
        {
            var result = profile.AddCompanyImage(FileReference.Create($"key-{i}", "logo.png", "image/png", 100).Value!, clean, DateTime.UtcNow);
            Assert.True(result.IsSuccess);
        }

        var sixth = profile.AddCompanyImage(FileReference.Create("key-6", "logo.png", "image/png", 100).Value!, clean, DateTime.UtcNow);

        Assert.True(sixth.IsFailure);
        Assert.Equal("E-UPLOAD-LIMIT-EXCEEDED", sixth.Error.Code);
    }

    [Fact]
    public void Shortlist_rejects_duplicate_candidate()
    {
        var profile = CreateProfile();
        var shortlist = Shortlist.Create(profile.Id, profile.UserId, "Frontend candidates", DateTime.UtcNow).Value!;
        var candidateId = Guid.NewGuid();

        Assert.True(shortlist.AddCandidate(candidateId, 87, DateTime.UtcNow).IsSuccess);
        var duplicate = shortlist.AddCandidate(candidateId, 90, DateTime.UtcNow);

        Assert.True(duplicate.IsFailure);
        Assert.Equal("E-SHORTLIST-DUPLICATE-CANDIDATE", duplicate.Error.Code);
    }

    private static DomainProfile CreateActivatedLevel2Profile()
    {
        var profile = CreateProfile();
        Assert.True(profile.Activate(DateTime.UtcNow).IsSuccess);
        Assert.True(profile.CompleteLevel2(
            WebsiteUrl.Create("https://example.com").Value,
            "Software",
            CompanySize.Medium,
            Address.Create("Road 1", null, "Dhaka", "Dhaka", "1200", "Bangladesh").Value!,
            CompanyDescription.Create("A software company.").Value!,
            DateTime.UtcNow).IsSuccess);
        return profile;
    }

    private static DomainProfile CreateProfile() =>
        DomainProfile.Register(
            Guid.NewGuid(),
            CompanyName.Create("Acme Ltd").Value!,
            EmailAddress.Create("hr@acme.test").Value!,
            MobileNumber.Create("+8801712345678").Value!,
            CompanyIdentifier.Create("ACME123").Value!,
            DateTime.UtcNow).Value!;
}
