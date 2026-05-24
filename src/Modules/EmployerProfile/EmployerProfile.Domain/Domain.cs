using System.Text.RegularExpressions;
using EmployerProfile.Contracts;
using JobSite.SharedKernel;

namespace EmployerProfile.Domain;

public readonly record struct EmployerProfileId(Guid Value) { public static EmployerProfileId New() => new(Guid.NewGuid()); }
public readonly record struct CompanyImageId(Guid Value) { public static CompanyImageId New() => new(Guid.NewGuid()); }
public readonly record struct SupplementaryDocumentId(Guid Value) { public static SupplementaryDocumentId New() => new(Guid.NewGuid()); }
public readonly record struct ShortlistId(Guid Value) { public static ShortlistId New() => new(Guid.NewGuid()); }
public readonly record struct ShortlistMemberId(Guid Value) { public static ShortlistMemberId New() => new(Guid.NewGuid()); }

public enum EmployerProfileStatus { PendingActivation, PendingVerification, PendingManualVerification, Verified, Rejected, Suspended, Deactivated }
public enum CompanySize { Micro, Small, Medium, Large }
public enum VirusScanStatus { Pending, Clean, Infected }
public enum DocumentKind { RegistrationCertificate, VatCertificate, Other }
public enum VerificationOutcome { NotStarted, AutoPending, AutoPassed, AutoFailed, ManualPending, ManualPassed, ManualRejected }
public enum VerificationMethod { None, Automatic, Manual }

public sealed record CompanyName(string Value) : ValueObject
{
    public static Result<CompanyName> Create(string value)
    {
        value = (value ?? "").Trim();
        return value.Length is > 0 and <= 200
            ? Result.Success(new CompanyName(value))
            : Result.Failure<CompanyName>(CommonErrors.Validation("E-REG-INVALID-COMPANY-NAME", "Company name is required and must be 200 characters or fewer."));
    }
}

public sealed record EmailAddress(string Value) : ValueObject
{
    private static readonly Regex Pattern = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled);
    public static Result<EmailAddress> Create(string value)
    {
        value = (value ?? "").Trim().ToLowerInvariant();
        return Pattern.IsMatch(value)
            ? Result.Success(new EmailAddress(value))
            : Result.Failure<EmailAddress>(CommonErrors.Validation("E-REG-INVALID-EMAIL", "Email format is invalid."));
    }
}

public sealed record MobileNumber(string Value) : ValueObject
{
    private static readonly Regex Pattern = new(@"^\+[1-9]\d{7,14}$", RegexOptions.Compiled);
    public static Result<MobileNumber> Create(string value)
    {
        value = (value ?? "").Trim();
        if (value.StartsWith("01", StringComparison.Ordinal)) value = "+880" + value[1..];
        return Pattern.IsMatch(value)
            ? Result.Success(new MobileNumber(value))
            : Result.Failure<MobileNumber>(CommonErrors.Validation("E-REG-INVALID-MOBILE", "Mobile number must be E.164, defaulting Bangladesh numbers to +880."));
    }
}

public sealed record CompanyIdentifier(string Value) : ValueObject
{
    private static readonly Regex Pattern = new(@"^[a-zA-Z0-9]+$", RegexOptions.Compiled);
    public static Result<CompanyIdentifier> Create(string value)
    {
        value = (value ?? "").Trim().ToUpperInvariant();
        return Pattern.IsMatch(value)
            ? Result.Success(new CompanyIdentifier(value))
            : Result.Failure<CompanyIdentifier>(CommonErrors.Validation("E-REG-INVALID-COMPANY-ID", "Company identifier must be non-empty and alphanumeric."));
    }
}

public sealed record WebsiteUrl(string Value) : ValueObject
{
    public static Result<WebsiteUrl> Create(string? value)
    {
        value = (value ?? "").Trim();
        return Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? Result.Success(new WebsiteUrl(value))
            : Result.Failure<WebsiteUrl>(CommonErrors.Validation("E-REG-INVALID-WEBSITE", "Website must be an absolute http or https URL."));
    }
}

public sealed record Address(string Line1, string? Line2, string City, string District, string Postcode, string Country) : ValueObject
{
    public static Result<Address> Create(string line1, string? line2, string city, string district, string postcode, string country) =>
        string.IsNullOrWhiteSpace(line1) || string.IsNullOrWhiteSpace(city) || string.IsNullOrWhiteSpace(district) || string.IsNullOrWhiteSpace(country)
            ? Result.Failure<Address>(CommonErrors.Validation("E-REG-INVALID-ADDRESS", "Line1, city, district and country are required."))
            : Result.Success(new Address(line1.Trim(), string.IsNullOrWhiteSpace(line2) ? null : line2.Trim(), city.Trim(), district.Trim(), postcode.Trim(), country.Trim()));
}

public sealed record CompanyDescription(string Value) : ValueObject
{
    public static Result<CompanyDescription> Create(string? value)
    {
        value ??= "";
        return value.Length <= 5000
            ? Result.Success(new CompanyDescription(value.Trim()))
            : Result.Failure<CompanyDescription>(CommonErrors.Validation("E-REG-INVALID-DESCRIPTION", "Description must be 5000 characters or fewer."));
    }
}

public sealed record FileReference(string StorageKey, string OriginalFileName, string MimeType, long SizeBytes) : ValueObject
{
    public static Result<FileReference> Create(string storageKey, string fileName, string mimeType, long sizeBytes) =>
        string.IsNullOrWhiteSpace(storageKey) || sizeBytes <= 0
            ? Result.Failure<FileReference>(CommonErrors.Validation("E-UPLOAD-INVALID-FILE", "File reference is invalid."))
            : Result.Success(new FileReference(storageKey, fileName, mimeType.ToLowerInvariant(), sizeBytes));
}

public sealed record VirusScanResult(VirusScanStatus Status, DateTime? ScannedOnUtc) : ValueObject
{
    public static VirusScanResult Clean(DateTime now) => new(VirusScanStatus.Clean, now);
}

public sealed record VerificationState(VerificationOutcome Outcome, VerificationMethod Method, string? EvidenceRef, string? RejectionReason, DateTime? LastAttemptUtc) : ValueObject
{
    public static VerificationState NotStarted() => new(VerificationOutcome.NotStarted, VerificationMethod.None, null, null, null);
    public static Result<VerificationState> Create(VerificationOutcome outcome, VerificationMethod method, string? evidenceRef, string? rejectionReason, DateTime? lastAttemptUtc) =>
        outcome == VerificationOutcome.ManualRejected && string.IsNullOrWhiteSpace(rejectionReason)
            ? Result.Failure<VerificationState>(CommonErrors.Validation("E-VERIFY-REASON-REQUIRED", "Manual rejection requires a reason."))
            : Result.Success(new VerificationState(outcome, method, evidenceRef, rejectionReason, lastAttemptUtc));
}

public sealed record ProfileCompleteness(bool Level1Complete, bool Level2Complete) : ValueObject;

public sealed class CompanyImage : Entity<CompanyImageId>
{
    public CompanyImage(FileReference file, VirusScanResult scanResult, DateTime uploadedOnUtc)
    {
        Id = CompanyImageId.New();
        File = file;
        ScanResult = scanResult;
        UploadedOnUtc = uploadedOnUtc;
    }
    public FileReference File { get; private set; }
    public VirusScanResult ScanResult { get; private set; }
    public DateTime UploadedOnUtc { get; private set; }

    public static CompanyImage Rehydrate(CompanyImageId id, FileReference file, VirusScanResult scanResult, DateTime uploadedOnUtc) =>
        new(file, scanResult, uploadedOnUtc) { Id = id };
}

public sealed class SupplementaryDocument : Entity<SupplementaryDocumentId>
{
    public SupplementaryDocument(FileReference file, DocumentKind kind, VirusScanResult scanResult, DateTime uploadedOnUtc)
    {
        Id = SupplementaryDocumentId.New();
        File = file;
        Kind = kind;
        ScanResult = scanResult;
        UploadedOnUtc = uploadedOnUtc;
    }
    public FileReference File { get; private set; }
    public DocumentKind Kind { get; private set; }
    public VirusScanResult ScanResult { get; private set; }
    public DateTime UploadedOnUtc { get; private set; }

    public static SupplementaryDocument Rehydrate(SupplementaryDocumentId id, FileReference file, DocumentKind kind, VirusScanResult scanResult, DateTime uploadedOnUtc) =>
        new(file, kind, scanResult, uploadedOnUtc) { Id = id };
}

public sealed class EmployerProfile : AggregateRoot<EmployerProfileId>
{
    private readonly List<CompanyImage> _images = [];
    private readonly List<SupplementaryDocument> _documents = [];
    private EmployerProfileStatus? _preSuspensionStatus;

    private EmployerProfile() { }

    public Guid UserId { get; private set; }
    public EmployerProfileStatus Status { get; private set; }
    public CompanyName CompanyName { get; private set; } = null!;
    public EmailAddress Email { get; private set; } = null!;
    public MobileNumber Mobile { get; private set; } = null!;
    public CompanyIdentifier CompanyIdentifier { get; private set; } = null!;
    public WebsiteUrl? Website { get; private set; }
    public string? Industry { get; private set; }
    public CompanySize? CompanySize { get; private set; }
    public Address? Address { get; private set; }
    public CompanyDescription? Description { get; private set; }
    public FileReference? Logo { get; private set; }
    public IReadOnlyCollection<CompanyImage> Images => _images.AsReadOnly();
    public IReadOnlyCollection<SupplementaryDocument> Documents => _documents.AsReadOnly();
    public VerificationState Verification { get; private set; } = VerificationState.NotStarted();
    public ProfileCompleteness Completeness { get; private set; } = new(false, false);
    public DateTime CreatedOnUtc { get; private set; }
    public DateTime UpdatedOnUtc { get; private set; }
    public int Version { get; set; }
    public bool IsVerified => Status == EmployerProfileStatus.Verified;

    public static EmployerProfile Rehydrate(
        EmployerProfileId id,
        Guid userId,
        EmployerProfileStatus status,
        CompanyName companyName,
        EmailAddress email,
        MobileNumber mobile,
        CompanyIdentifier companyIdentifier,
        WebsiteUrl? website,
        string? industry,
        CompanySize? companySize,
        Address? address,
        CompanyDescription? description,
        FileReference? logo,
        IReadOnlyCollection<CompanyImage> images,
        IReadOnlyCollection<SupplementaryDocument> documents,
        VerificationState verification,
        ProfileCompleteness completeness,
        DateTime createdOnUtc,
        DateTime updatedOnUtc,
        int version)
    {
        var profile = new EmployerProfile
        {
            Id = id,
            UserId = userId,
            Status = status,
            CompanyName = companyName,
            Email = email,
            Mobile = mobile,
            CompanyIdentifier = companyIdentifier,
            Website = website,
            Industry = industry,
            CompanySize = companySize,
            Address = address,
            Description = description,
            Logo = logo,
            Verification = verification,
            Completeness = completeness,
            CreatedOnUtc = createdOnUtc,
            UpdatedOnUtc = updatedOnUtc,
            Version = version
        };
        profile._images.AddRange(images);
        profile._documents.AddRange(documents);
        return profile;
    }

    public static Result<EmployerProfile> Register(Guid userId, CompanyName companyName, EmailAddress email, MobileNumber mobile, CompanyIdentifier companyIdentifier, DateTime now)
    {
        var profile = new EmployerProfile
        {
            Id = EmployerProfileId.New(),
            UserId = userId,
            Status = EmployerProfileStatus.PendingActivation,
            CompanyName = companyName,
            Email = email,
            Mobile = mobile,
            CompanyIdentifier = companyIdentifier,
            Completeness = new ProfileCompleteness(true, false),
            CreatedOnUtc = now,
            UpdatedOnUtc = now
        };
        profile.Raise(new EmployerRegisteredIntegrationEvent(Guid.NewGuid(), now, profile.Id.Value, userId, companyName.Value, now));
        return Result.Success(profile);
    }

    public Result Activate(DateTime now) => Status switch
    {
        EmployerProfileStatus.PendingActivation => TransitionTo(EmployerProfileStatus.PendingVerification, now),
        EmployerProfileStatus.Suspended or EmployerProfileStatus.Deactivated => Result.Failure(CommonErrors.Conflict("E-PROFILE-WRONG-STATUS", "Suspended or deactivated profiles cannot be activated.")),
        _ => Result.Success()
    };

    public Result CompleteLevel2(WebsiteUrl? website, string industry, CompanySize companySize, Address address, CompanyDescription description, DateTime now)
    {
        if (Status == EmployerProfileStatus.PendingActivation) return Result.Failure(CommonErrors.Conflict("E-PROFILE-NOT-ACTIVATED", "Level 2 is available after activation."));
        Website = website;
        Industry = string.IsNullOrWhiteSpace(industry) ? null : industry.Trim();
        CompanySize = companySize;
        Address = address;
        Description = description;
        Completeness = EmployerProfileCompletenessService.Calculate(this);
        TouchAndUpdated(now, ["website", "industry", "companySize", "address", "description"]);
        return Result.Success();
    }

    public Result BeginAutomaticVerification(string registryRef, DateTime now)
    {
        if (Status != EmployerProfileStatus.PendingVerification || !Completeness.Level1Complete || !Completeness.Level2Complete)
            return Result.Failure(CommonErrors.Conflict("E-VERIFY-WRONG-STATUS", "Verification requires pending verification status and complete profile."));
        Verification = new VerificationState(VerificationOutcome.AutoPending, VerificationMethod.Automatic, registryRef, null, now);
        Touch(now);
        Raise(new EmployerVerificationRequestedIntegrationEvent(Guid.NewGuid(), now, Id.Value, registryRef, now));
        return Result.Success();
    }

    public Result RecordAutomaticVerificationPassed(string evidenceRef, DateTime now)
    {
        if (Verification.Outcome != VerificationOutcome.AutoPending) return Result.Failure(CommonErrors.Conflict("E-VERIFY-WRONG-STATUS", "Automatic verification is not pending."));
        Status = EmployerProfileStatus.Verified;
        Verification = new VerificationState(VerificationOutcome.AutoPassed, VerificationMethod.Automatic, evidenceRef, null, now);
        Touch(now);
        Raise(new EmployerVerifiedIntegrationEvent(Guid.NewGuid(), now, Id.Value, now, evidenceRef));
        return Result.Success();
    }

    public Result RecordAutomaticVerificationFailed(DateTime now)
    {
        if (Verification.Outcome != VerificationOutcome.AutoPending) return Result.Failure(CommonErrors.Conflict("E-VERIFY-WRONG-STATUS", "Automatic verification is not pending."));
        Status = EmployerProfileStatus.PendingManualVerification;
        Verification = new VerificationState(VerificationOutcome.AutoFailed, VerificationMethod.Automatic, null, null, now);
        Touch(now);
        Raise(new EmployerManualVerificationRequiredIntegrationEvent(Guid.NewGuid(), now, Id.Value, "auto-verification-failed", now));
        return Result.Success();
    }

    public Result ApproveManualVerification(Guid byAdminId, string evidenceRef, DateTime now)
    {
        if (Status != EmployerProfileStatus.PendingManualVerification) return Result.Failure(CommonErrors.Conflict("E-VERIFY-WRONG-STATUS", "Manual verification is not pending."));
        Status = EmployerProfileStatus.Verified;
        Verification = new VerificationState(VerificationOutcome.ManualPassed, VerificationMethod.Manual, evidenceRef, null, now);
        Touch(now);
        Raise(new EmployerVerifiedIntegrationEvent(Guid.NewGuid(), now, Id.Value, now, evidenceRef));
        return Result.Success();
    }

    public Result RejectManualVerification(Guid byAdminId, string reason, DateTime now)
    {
        if (Status != EmployerProfileStatus.PendingManualVerification) return Result.Failure(CommonErrors.Conflict("E-VERIFY-WRONG-STATUS", "Manual verification is not pending."));
        if (string.IsNullOrWhiteSpace(reason)) return Result.Failure(CommonErrors.Validation("E-VERIFY-REASON-REQUIRED", "Rejection reason is required."));
        Status = EmployerProfileStatus.Rejected;
        Verification = new VerificationState(VerificationOutcome.ManualRejected, VerificationMethod.Manual, null, reason.Trim(), now);
        Touch(now);
        Raise(new EmployerVerificationFailedIntegrationEvent(Guid.NewGuid(), now, Id.Value, reason.Trim(), now));
        return Result.Success();
    }

    public Result ResubmitForVerification(DateTime now)
    {
        if (Status != EmployerProfileStatus.Rejected) return Result.Failure(CommonErrors.Conflict("E-VERIFY-WRONG-STATUS", "Only rejected profiles can resubmit."));
        Status = EmployerProfileStatus.PendingManualVerification;
        Verification = new VerificationState(VerificationOutcome.ManualPending, VerificationMethod.Manual, null, null, now);
        Touch(now);
        Raise(new EmployerManualVerificationRequiredIntegrationEvent(Guid.NewGuid(), now, Id.Value, "resubmitted", now));
        return Result.Success();
    }

    public Result UpdateCompanyInformation(CompanyName? companyName, WebsiteUrl? website, string? industry, CompanySize? companySize, Address? address, CompanyDescription? description, DateTime now)
    {
        if (Status is EmployerProfileStatus.PendingActivation or EmployerProfileStatus.Suspended or EmployerProfileStatus.Deactivated)
            return Result.Failure(CommonErrors.Conflict("E-PROFILE-WRONG-STATUS", "Profile cannot be edited in current status."));
        var changed = new List<string>();
        if (companyName is not null) { CompanyName = companyName; changed.Add("companyName"); }
        if (website is not null) { Website = website; changed.Add("website"); }
        if (industry is not null) { Industry = industry.Trim(); changed.Add("industry"); }
        if (companySize is not null) { CompanySize = companySize; changed.Add("companySize"); }
        if (address is not null) { Address = address; changed.Add("address"); }
        if (description is not null) { Description = description; changed.Add("description"); }
        Completeness = EmployerProfileCompletenessService.Calculate(this);
        if (changed.Count > 0) TouchAndUpdated(now, changed);
        return Result.Success();
    }

    public Result SetLogo(FileReference file, VirusScanResult scanResult, DateTime now)
    {
        var policy = UploadPolicyService.ValidateLogo(file, scanResult);
        if (policy.IsFailure) return policy;
        Logo = file;
        TouchAndUpdated(now, ["logo"]);
        return Result.Success();
    }

    public Result AddCompanyImage(FileReference file, VirusScanResult scanResult, DateTime now)
    {
        var policy = UploadPolicyService.ValidateCompanyImage(file, scanResult, _images.Count);
        if (policy.IsFailure) return policy;
        _images.Add(new CompanyImage(file, scanResult, now));
        TouchAndUpdated(now, ["images"]);
        return Result.Success();
    }

    public Result RemoveCompanyImage(CompanyImageId id, DateTime now)
    {
        var removed = _images.RemoveAll(x => x.Id == id);
        if (removed == 0) return Result.Failure(CommonErrors.NotFound("Company image not found."));
        TouchAndUpdated(now, ["images"]);
        return Result.Success();
    }

    public Result AddSupplementaryDocument(FileReference file, DocumentKind kind, VirusScanResult scanResult, DateTime now)
    {
        var policy = UploadPolicyService.ValidateDocument(file, scanResult, _documents.Count);
        if (policy.IsFailure) return policy;
        _documents.Add(new SupplementaryDocument(file, kind, scanResult, now));
        Touch(now);
        return Result.Success();
    }

    public Result RemoveSupplementaryDocument(SupplementaryDocumentId id, DateTime now)
    {
        var removed = _documents.RemoveAll(x => x.Id == id);
        if (removed == 0) return Result.Failure(CommonErrors.NotFound("Supplementary document not found."));
        Touch(now);
        return Result.Success();
    }

    public Result Suspend(string reason, DateTime now)
    {
        if (Status is EmployerProfileStatus.Suspended or EmployerProfileStatus.Deactivated) return Result.Success();
        _preSuspensionStatus = Status;
        return TransitionTo(EmployerProfileStatus.Suspended, now);
    }

    public Result Reinstate(DateTime now)
    {
        if (Status != EmployerProfileStatus.Suspended) return Result.Failure(CommonErrors.Conflict("E-PROFILE-WRONG-STATUS", "Only suspended profiles can be reinstated."));
        return TransitionTo(_preSuspensionStatus ?? EmployerProfileStatus.PendingVerification, now);
    }

    public Result Deactivate(DateTime now) => TransitionTo(EmployerProfileStatus.Deactivated, now);

    private Result TransitionTo(EmployerProfileStatus next, DateTime now)
    {
        var result = VerificationStateMachine.CanTransition(Status, next);
        if (result.IsFailure) return result;
        Status = next;
        Touch(now);
        return Result.Success();
    }

    private void TouchAndUpdated(DateTime now, IReadOnlyCollection<string> fields)
    {
        Touch(now);
        Raise(new EmployerProfileUpdatedIntegrationEvent(Guid.NewGuid(), now, Id.Value, fields, now));
    }

    private void Touch(DateTime now) => UpdatedOnUtc = now;
}

public sealed class ShortlistMember : Entity<ShortlistMemberId>
{
    public ShortlistMember(Guid candidateUserId, int? matchScore, DateTime addedOnUtc)
    {
        Id = ShortlistMemberId.New();
        CandidateUserId = candidateUserId;
        MatchScore = matchScore;
        AddedOnUtc = addedOnUtc;
    }
    public Guid CandidateUserId { get; private set; }
    public int? MatchScore { get; private set; }
    public DateTime AddedOnUtc { get; private set; }

    public static ShortlistMember Rehydrate(ShortlistMemberId id, Guid candidateUserId, int? matchScore, DateTime addedOnUtc) =>
        new(candidateUserId, matchScore, addedOnUtc) { Id = id };
}

public sealed class Shortlist : AggregateRoot<ShortlistId>
{
    private readonly List<ShortlistMember> _members = [];
    public EmployerProfileId EmployerProfileId { get; private set; }
    public Guid EmployerUserId { get; private set; }
    public string Name { get; private set; } = "";
    public IReadOnlyCollection<ShortlistMember> Members => _members.AsReadOnly();
    public DateTime CreatedOnUtc { get; private set; }
    public DateTime UpdatedOnUtc { get; private set; }
    public bool IsDeleted { get; private set; }
    public int Version { get; set; }

    public static Shortlist Rehydrate(
        ShortlistId id,
        EmployerProfileId employerProfileId,
        Guid employerUserId,
        string name,
        IReadOnlyCollection<ShortlistMember> members,
        DateTime createdOnUtc,
        DateTime updatedOnUtc,
        bool isDeleted,
        int version)
    {
        var shortlist = new Shortlist
        {
            Id = id,
            EmployerProfileId = employerProfileId,
            EmployerUserId = employerUserId,
            Name = name,
            CreatedOnUtc = createdOnUtc,
            UpdatedOnUtc = updatedOnUtc,
            IsDeleted = isDeleted,
            Version = version
        };
        shortlist._members.AddRange(members);
        return shortlist;
    }

    public static Result<Shortlist> Create(EmployerProfileId employerProfileId, Guid employerUserId, string name, DateTime now)
    {
        var validation = ValidateName(name);
        if (validation.IsFailure) return Result.Failure<Shortlist>(validation.Error);
        return Result.Success(new Shortlist { Id = ShortlistId.New(), EmployerProfileId = employerProfileId, EmployerUserId = employerUserId, Name = name.Trim(), CreatedOnUtc = now, UpdatedOnUtc = now });
    }

    public Result Rename(string name, DateTime now)
    {
        if (IsDeleted) return Result.Failure(CommonErrors.Conflict("E-SHORTLIST-DELETED", "Deleted shortlist cannot be changed."));
        var validation = ValidateName(name);
        if (validation.IsFailure) return validation;
        Name = name.Trim();
        UpdatedOnUtc = now;
        return Result.Success();
    }

    public Result AddCandidate(Guid candidateUserId, int? matchScore, DateTime now)
    {
        if (IsDeleted) return Result.Failure(CommonErrors.Conflict("E-SHORTLIST-DELETED", "Deleted shortlist cannot be changed."));
        if (_members.Any(x => x.CandidateUserId == candidateUserId)) return Result.Failure(CommonErrors.Conflict("E-SHORTLIST-DUPLICATE-CANDIDATE", "Candidate is already in this shortlist."));
        _members.Add(new ShortlistMember(candidateUserId, matchScore, now));
        UpdatedOnUtc = now;
        Raise(new CandidateSavedToTalentPoolIntegrationEvent(Guid.NewGuid(), now, EmployerUserId, candidateUserId, Id.Value, now));
        return Result.Success();
    }

    public Result RemoveCandidate(ShortlistMemberId memberId, DateTime now)
    {
        if (_members.RemoveAll(x => x.Id == memberId) == 0) return Result.Failure(CommonErrors.NotFound("Shortlist member not found."));
        UpdatedOnUtc = now;
        return Result.Success();
    }

    public Result Delete(DateTime now)
    {
        IsDeleted = true;
        UpdatedOnUtc = now;
        return Result.Success();
    }

    private static Result ValidateName(string name) =>
        string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100
            ? Result.Failure(CommonErrors.Validation("E-SHORTLIST-INVALID-NAME", "Shortlist name is required and must be 100 characters or fewer."))
            : Result.Success();
}

public static class EmployerProfileCompletenessService
{
    public static ProfileCompleteness Calculate(EmployerProfile profile) =>
        new(profile.Completeness.Level1Complete, profile.Website is not null && !string.IsNullOrWhiteSpace(profile.Industry) && profile.CompanySize is not null && profile.Address is not null && profile.Description is not null);
}

public static class VerificationStateMachine
{
    public static Result CanTransition(EmployerProfileStatus current, EmployerProfileStatus next)
    {
        if (next == EmployerProfileStatus.Deactivated) return Result.Success();
        if (next == EmployerProfileStatus.Suspended && current is not EmployerProfileStatus.Suspended and not EmployerProfileStatus.Deactivated) return Result.Success();
        var ok = (current, next) switch
        {
            (EmployerProfileStatus.PendingActivation, EmployerProfileStatus.PendingVerification) => true,
            (EmployerProfileStatus.PendingVerification, EmployerProfileStatus.Verified) => true,
            (EmployerProfileStatus.PendingVerification, EmployerProfileStatus.PendingManualVerification) => true,
            (EmployerProfileStatus.PendingManualVerification, EmployerProfileStatus.Verified) => true,
            (EmployerProfileStatus.PendingManualVerification, EmployerProfileStatus.Rejected) => true,
            (EmployerProfileStatus.Rejected, EmployerProfileStatus.PendingManualVerification) => true,
            (EmployerProfileStatus.Suspended, _) when next != EmployerProfileStatus.PendingActivation => true,
            _ when current == next => true,
            _ => false
        };
        return ok ? Result.Success() : Result.Failure(CommonErrors.Conflict("E-PROFILE-ILLEGAL-TRANSITION", $"Cannot transition from {current} to {next}."));
    }
}

public static class UploadPolicyService
{
    private const long Mb = 1024 * 1024;
    private static readonly HashSet<string> ImageTypes = ["image/png", "image/jpeg", "image/jpg"];
    private static readonly HashSet<string> DocumentTypes = ["application/pdf", "image/png", "image/jpeg", "image/jpg"];

    public static Result ValidateLogo(FileReference file, VirusScanResult scan) => Validate(file, scan, ImageTypes, 5 * Mb, null, null);
    public static Result ValidateCompanyImage(FileReference file, VirusScanResult scan, int currentCount) => Validate(file, scan, ImageTypes, 5 * Mb, currentCount, 5);
    public static Result ValidateDocument(FileReference file, VirusScanResult scan, int currentCount) => Validate(file, scan, DocumentTypes, 10 * Mb, currentCount, 10);

    private static Result Validate(FileReference file, VirusScanResult scan, HashSet<string> allowedTypes, long maxBytes, int? count, int? maxCount)
    {
        if (count >= maxCount) return Result.Failure(CommonErrors.Conflict("E-UPLOAD-LIMIT-EXCEEDED", "Upload limit exceeded."));
        if (scan.Status != VirusScanStatus.Clean) return Result.Failure(CommonErrors.Validation("E-UPLOAD-VIRUS", "File did not pass virus scanning."));
        if (!allowedTypes.Contains(file.MimeType)) return Result.Failure(CommonErrors.Validation("E-UPLOAD-INVALID-FORMAT", "Unsupported file format."));
        if (file.SizeBytes > maxBytes) return Result.Failure(CommonErrors.Validation("E-UPLOAD-SIZE-EXCEEDED", "File size exceeds the configured limit."));
        return Result.Success();
    }
}
