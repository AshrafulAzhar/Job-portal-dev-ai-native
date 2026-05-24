using JobSite.SharedKernel;

namespace EmployerProfile.Application;

public sealed partial class EmployerProfileHandlers
{
    public async Task<Result<Guid>> Handle(UploadEmployerDocumentCommand command, CancellationToken ct)
    {
        var profile = await LoadMine(command.UserId, ct); if (profile.IsFailure) return Result.Failure<Guid>(profile.Error);
        var file = await _storage.Store(command.File, ct);
        var scan = await _scanner.Scan(file, ct);
        var result = profile.Value!.AddSupplementaryDocument(file, command.Kind, scan, _clock.UtcNow);
        if (result.IsFailure) { await _storage.Delete(file.StorageKey, ct); return Result.Failure<Guid>(result.Error); }
        await Save(profile.Value, result, ct);
        return Result.Success(profile.Value.Documents.Last().Id.Value);
    }
}
