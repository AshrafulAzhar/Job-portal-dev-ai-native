using EmployerProfile.Application;
using EmployerProfile.Domain;
using EmployerProfile.Infrastructure;
using JobSite.SharedKernel;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddEmployerProfileModule(builder.Configuration);

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

var employers = app.MapGroup("/api/employers").WithTags("Employer Profile");

employers.MapPost("/register", async (RegisterEmployerRequest request, EmployerProfileHandlers handlers, CancellationToken ct) =>
    ToDataResponse(await handlers.Handle(new RegisterEmployerCommand(request.CompanyName, request.Email, request.Mobile, request.CompanyIdentifier, request.Password), ct), value => Results.Created($"/api/employers/{value}", new { EmployerProfileId = value })));

employers.MapPut("/me/level2", async (HttpContext http, CompleteLevel2Request request, EmployerProfileHandlers handlers, CancellationToken ct) =>
    ToCommandDefault(await handlers.Handle(new CompleteEmployerLevel2Command(GetUserId(http), request.Website, request.Industry, request.CompanySize, request.Address, request.Description), ct)));

employers.MapGet("/me", async (HttpContext http, EmployerProfileHandlers handlers, CancellationToken ct) =>
    ToDataResponse(await handlers.Handle(new GetMyEmployerProfileQuery(GetUserId(http)), ct), value => Results.Ok(value)));

employers.MapPut("/me", async (HttpContext http, UpdateEmployerProfileRequest request, EmployerProfileHandlers handlers, CancellationToken ct) =>
    ToCommandDefault(await handlers.Handle(new UpdateEmployerProfileCommand(GetUserId(http), request.CompanyName, request.Website, request.Industry, request.CompanySize, request.Address, request.Description), ct)));

employers.MapGet("/me/verification", async (HttpContext http, EmployerProfileHandlers handlers, CancellationToken ct) =>
    ToDataResponse(await handlers.Handle(new GetEmployerVerificationStatusQuery(GetUserId(http)), ct), value => Results.Ok(value)));

employers.MapPost("/me/verification/request", async (HttpContext http, RequestVerificationRequest request, EmployerProfileHandlers handlers, CancellationToken ct) =>
    ToCommandCustom(await handlers.Handle(new RequestEmployerVerificationCommand(GetUserId(http), request.RegistryRef), ct), () => Results.Accepted()));

employers.MapPost("/me/verification/resubmit", async (HttpContext http, EmployerProfileHandlers handlers, CancellationToken ct) =>
    ToCommandCustom(await handlers.Handle(new ResubmitEmployerVerificationCommand(GetUserId(http)), ct), () => Results.Accepted()));

employers.MapPost("/{id:guid}/verification/approve", async (Guid id, HttpContext http, ApproveVerificationRequest request, EmployerProfileHandlers handlers, CancellationToken ct) =>
{
    if (!IsAdmin(http)) return Results.Forbid();
    return ToCommandDefault(await handlers.Handle(new ApproveEmployerVerificationCommand(id, GetUserId(http), request.EvidenceRef), ct));
});

employers.MapPost("/{id:guid}/verification/reject", async (Guid id, HttpContext http, RejectVerificationRequest request, EmployerProfileHandlers handlers, CancellationToken ct) =>
{
    if (!IsAdmin(http)) return Results.Forbid();
    return ToCommandDefault(await handlers.Handle(new RejectEmployerVerificationCommand(id, GetUserId(http), request.Reason), ct));
});

employers.MapPost("/me/logo", async (HttpContext http, IFormFile file, EmployerProfileHandlers handlers, CancellationToken ct) =>
{
    await using var stream = file.OpenReadStream();
    return ToDataResponse(await handlers.Handle(new UploadEmployerLogoCommand(GetUserId(http), new UploadFile(file.FileName, file.ContentType, file.Length, stream)), ct), value => Results.Ok(value));
}).DisableAntiforgery();

employers.MapPost("/me/images", async (HttpContext http, IFormFile file, EmployerProfileHandlers handlers, CancellationToken ct) =>
{
    await using var stream = file.OpenReadStream();
    return ToDataResponse(await handlers.Handle(new UploadCompanyImageCommand(GetUserId(http), new UploadFile(file.FileName, file.ContentType, file.Length, stream)), ct), value => Results.Created($"/api/employers/me/images/{value}", new { ImageId = value }));
}).DisableAntiforgery();

employers.MapDelete("/me/images/{id:guid}", async (Guid id, HttpContext http, EmployerProfileHandlers handlers, CancellationToken ct) =>
    ToCommandCustom(await handlers.Handle(new RemoveCompanyImageCommand(GetUserId(http), id), ct), () => Results.NoContent()));

employers.MapPost("/me/documents", async (HttpContext http, IFormFile file, [FromForm] DocumentKind kind, EmployerProfileHandlers handlers, CancellationToken ct) =>
{
    await using var stream = file.OpenReadStream();
    return ToDataResponse(await handlers.Handle(new UploadEmployerDocumentCommand(GetUserId(http), new UploadFile(file.FileName, file.ContentType, file.Length, stream), kind), ct), value => Results.Created($"/api/employers/me/documents/{value}", new { DocumentId = value }));
}).DisableAntiforgery();

employers.MapDelete("/me/documents/{id:guid}", async (Guid id, HttpContext http, EmployerProfileHandlers handlers, CancellationToken ct) =>
    ToCommandCustom(await handlers.Handle(new RemoveEmployerDocumentCommand(GetUserId(http), id), ct), () => Results.NoContent()));

employers.MapGet("/me/dashboard", async (HttpContext http, EmployerProfileHandlers handlers, CancellationToken ct) =>
    ToDataResponse(await handlers.Handle(new GetEmployerDashboardQuery(GetUserId(http)), ct), value => Results.Ok(value)));

employers.MapGet("/me/dashboard/postings", async (HttpContext http, EmployerProfileHandlers handlers, CancellationToken ct) =>
    ToDataResponse(await handlers.Handle(new GetEmployerJobPostingsQuery(GetUserId(http)), ct), value => Results.Ok(value)));

employers.MapGet("/me/dashboard/matched-candidates", async (HttpContext http, EmployerProfileHandlers handlers, CancellationToken ct) =>
    ToDataResponse(await handlers.Handle(new GetMatchedCandidatesQuery(GetUserId(http)), ct), value => Results.Ok(value)));

employers.MapGet("/me/shortlists", async (HttpContext http, EmployerProfileHandlers handlers, CancellationToken ct) =>
    ToDataResponse(await handlers.Handle(new GetShortlistsQuery(GetUserId(http)), ct), value => Results.Ok(value)));

employers.MapPost("/me/shortlists", async (HttpContext http, ShortlistRequest request, EmployerProfileHandlers handlers, CancellationToken ct) =>
    ToDataResponse(await handlers.Handle(new CreateShortlistCommand(GetUserId(http), request.Name), ct), value => Results.Created($"/api/employers/me/shortlists/{value}", new { ShortlistId = value })));

employers.MapGet("/me/shortlists/{id:guid}", async (Guid id, HttpContext http, EmployerProfileHandlers handlers, CancellationToken ct) =>
    ToDataResponse(await handlers.Handle(new GetShortlistQuery(GetUserId(http), id), ct), value => Results.Ok(value)));

employers.MapPut("/me/shortlists/{id:guid}", async (Guid id, HttpContext http, ShortlistRequest request, EmployerProfileHandlers handlers, CancellationToken ct) =>
    ToCommandDefault(await handlers.Handle(new RenameShortlistCommand(GetUserId(http), id, request.Name), ct)));

employers.MapDelete("/me/shortlists/{id:guid}", async (Guid id, HttpContext http, EmployerProfileHandlers handlers, CancellationToken ct) =>
    ToCommandCustom(await handlers.Handle(new DeleteShortlistCommand(GetUserId(http), id), ct), () => Results.NoContent()));

employers.MapPost("/me/shortlists/{id:guid}/candidates", async (Guid id, HttpContext http, AddCandidateRequest request, EmployerProfileHandlers handlers, CancellationToken ct) =>
    ToCommandCustom(await handlers.Handle(new AddCandidateToShortlistCommand(GetUserId(http), id, request.CandidateUserId, request.MatchScore), ct), () => Results.Created($"/api/employers/me/shortlists/{id}", null)));

employers.MapDelete("/me/shortlists/{id:guid}/candidates/{memberId:guid}", async (Guid id, Guid memberId, HttpContext http, EmployerProfileHandlers handlers, CancellationToken ct) =>
    ToCommandCustom(await handlers.Handle(new RemoveCandidateFromShortlistCommand(GetUserId(http), id, memberId), ct), () => Results.NoContent()));

employers.MapGet("/{id:guid}/public", async (Guid id, EmployerProfileHandlers handlers, CancellationToken ct) =>
    ToDataResponse(await handlers.Handle(new GetPublicEmployerProfileQuery(id), ct), value => Results.Ok(value))).AllowAnonymous();

app.MapGet("/", () => Results.Redirect("/swagger"));

app.Run();

static Guid GetUserId(HttpContext http)
{
    var claim = http.User.FindFirst("sub")?.Value ?? http.User.FindFirst("userId")?.Value;
    var header = http.Request.Headers["X-User-Id"].FirstOrDefault();
    return Guid.TryParse(claim ?? header, out var userId) ? userId : Guid.Empty;
}

static bool IsAdmin(HttpContext http)
{
    var permission = http.User.Claims.Any(x => x.Type == "permission" && x.Value == "users:manage");
    var header = string.Equals(http.Request.Headers["X-Permission"].FirstOrDefault(), "users:manage", StringComparison.OrdinalIgnoreCase);
    return permission || header;
}

static IResult ToCommandDefault(Result result) => result.IsSuccess ? Results.Ok() : ToProblem(result.Error);
static IResult ToCommandCustom(Result result, Func<IResult> success) => result.IsSuccess ? success() : ToProblem(result.Error);
static IResult ToDataResponse<T>(Result<T> result, Func<T, IResult> success) => result.IsSuccess ? success(result.Value!) : ToProblem(result.Error);

static IResult ToProblem(Error error)
{
    var status = error.Code switch
    {
        "E-NOT-FOUND" => StatusCodes.Status404NotFound,
        "E-REG-DUPLICATE" or "E-UPLOAD-LIMIT-EXCEEDED" or "E-PROFILE-WRONG-STATUS" or "E-PROFILE-NOT-ACTIVATED" or "E-VERIFY-WRONG-STATUS" or "E-VERIFY-NO-CHANGES" or "E-SHORTLIST-DUPLICATE-CANDIDATE" => StatusCodes.Status409Conflict,
        "E-UPLOAD-SIZE-EXCEEDED" => StatusCodes.Status413PayloadTooLarge,
        "E-UPLOAD-VIRUS" or "E-REG-PASSWORD-BREACHED" => StatusCodes.Status422UnprocessableEntity,
        _ => StatusCodes.Status400BadRequest
    };
    return Results.Problem(title: error.Code, detail: error.Message, statusCode: status, extensions: new Dictionary<string, object?> { ["code"] = error.Code });
}

public sealed record RegisterEmployerRequest(string CompanyName, string Email, string Mobile, string CompanyIdentifier, string Password);
public sealed record CompleteLevel2Request(string? Website, string Industry, CompanySize CompanySize, AddressDto Address, string? Description);
public sealed record UpdateEmployerProfileRequest(string? CompanyName, string? Website, string? Industry, CompanySize? CompanySize, AddressDto? Address, string? Description);
public sealed record RequestVerificationRequest(string RegistryRef);
public sealed record ApproveVerificationRequest(string EvidenceRef);
public sealed record RejectVerificationRequest(string Reason);
public sealed record ShortlistRequest(string Name);
public sealed record AddCandidateRequest(Guid CandidateUserId, int? MatchScore);
