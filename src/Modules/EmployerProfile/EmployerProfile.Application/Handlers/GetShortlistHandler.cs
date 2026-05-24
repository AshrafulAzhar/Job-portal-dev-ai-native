using JobSite.SharedKernel;

namespace EmployerProfile.Application;

public sealed partial class EmployerProfileHandlers
{
    public async Task<Result<ShortlistDetailDto>> Handle(GetShortlistQuery query, CancellationToken ct)
    {
        var list = await LoadShortlist(query.UserId, query.ShortlistId, ct);
        return list.IsFailure ? Result.Failure<ShortlistDetailDto>(list.Error) : Result.Success(ToShortlistDetail(list.Value!));
    }
}
