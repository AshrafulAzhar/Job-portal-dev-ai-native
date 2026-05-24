using JobSite.SharedKernel;

namespace EmployerProfile.Application;

public sealed partial class EmployerProfileHandlers
{
    public async Task<Result<FileDto>> Handle(UploadEmployerLogoCommand command, CancellationToken ct)
    {
        var profile = await LoadMine(command.UserId, ct); if (profile.IsFailure) return Result.Failure<FileDto>(profile.Error);
        var file = await _storage.Store(command.File, ct);
        var scan = await _scanner.Scan(file, ct);
        var result = profile.Value!.SetLogo(file, scan, _clock.UtcNow);
        if (result.IsFailure) { await _storage.Delete(file.StorageKey, ct); return Result.Failure<FileDto>(result.Error); }
        await Save(profile.Value, result, ct);
        return Result.Success(ToFileDto(null, file));
    }
}
