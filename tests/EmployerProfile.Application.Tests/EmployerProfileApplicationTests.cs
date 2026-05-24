using EmployerProfile.Application;
using EmployerProfile.Infrastructure;
using Domain = EmployerProfile.Domain;

namespace EmployerProfile.Application.Tests;

public class EmployerProfileApplicationTests
{
    [Fact]
    public async Task Register_persists_profile_and_writes_outbox_event()
    {
        var fixture = new Fixture();

        var result = await fixture.Handlers.Handle(new RegisterEmployerCommand("Acme Ltd", "hr@acme.test", "+8801712345678", "ACME123", "secret1"), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.NotNull(await fixture.Profiles.GetById(new Domain.EmployerProfileId(result.Value), CancellationToken.None));
        Assert.Single(fixture.Outbox.Messages);
    }

    [Fact]
    public async Task Duplicate_company_identifier_returns_duplicate_before_identity_call()
    {
        var fixture = new Fixture();
        await fixture.Handlers.Handle(new RegisterEmployerCommand("Acme Ltd", "hr@acme.test", "+8801712345678", "ACME123", "secret1"), CancellationToken.None);

        var result = await fixture.Handlers.Handle(new RegisterEmployerCommand("Acme 2", "new@acme.test", "+8801812345678", "ACME123", "secret1"), CancellationToken.None);

        Assert.True(result.IsFailure);
        Assert.Equal("E-REG-DUPLICATE", result.Error.Code);
    }

    [Fact]
    public async Task Upload_infected_logo_returns_virus_error()
    {
        var fixture = new Fixture();
        var registered = await fixture.Handlers.Handle(new RegisterEmployerCommand("Acme Ltd", "hr@acme.test", "+8801712345678", "ACME123", "secret1"), CancellationToken.None);
        var profile = await fixture.Profiles.GetById(new Domain.EmployerProfileId(registered.Value), CancellationToken.None);

        var upload = await fixture.Handlers.Handle(
            new UploadEmployerLogoCommand(profile!.UserId, new UploadFile("infected-logo.png", "image/png", 100, new MemoryStream([1, 2, 3]))),
            CancellationToken.None);

        Assert.True(upload.IsFailure);
        Assert.Equal("E-UPLOAD-VIRUS", upload.Error.Code);
    }

    [Fact]
    public async Task Rabbitmq_dispatcher_consumes_activation_event_envelope()
    {
        var fixture = new Fixture();
        var registered = await fixture.Handlers.Handle(new RegisterEmployerCommand("Acme Ltd", "hr@acme.test", "+8801712345678", "ACME123", "secret1"), CancellationToken.None);
        var profile = await fixture.Profiles.GetById(new Domain.EmployerProfileId(registered.Value), CancellationToken.None);
        var eventJson = $$"""
        {
          "type": "UserAccountActivatedIntegrationEvent",
          "payload": {
            "eventId": "{{Guid.NewGuid()}}",
            "userId": "{{profile!.UserId}}",
            "activatedAt": "{{DateTime.UtcNow:O}}"
          }
        }
        """;

        await RabbitMqEmployerProfileMessageDispatcher.Dispatch("ignored.namespace.UserAccountActivatedIntegrationEvent", eventJson, fixture.EventHandlers, CancellationToken.None);

        Assert.Equal(Domain.EmployerProfileStatus.PendingVerification, profile.Status);
    }

    private sealed class Fixture
    {
        public Fixture()
        {
            Profiles = new InMemoryEmployerProfileRepository();
            Outbox = new InMemoryOutboxWriter();
            Handlers = new EmployerProfileHandlers(
                Profiles,
                new InMemoryShortlistRepository(),
                new InMemoryDashboardProjectionStore(),
                new StubIdentityProvisioningApi(),
                new StubObjectStorage(),
                new StubVirusScanner(),
                Outbox,
                new InMemoryUnitOfWork(),
                new SystemClock());
            EventHandlers = new EmployerProfileIntegrationEventHandlers(
                Profiles,
                new InMemoryDashboardProjectionStore(),
                new InMemoryInboxStore(),
                new InMemoryUnitOfWork(),
                new SystemClock());
        }

        public InMemoryEmployerProfileRepository Profiles { get; }
        public InMemoryOutboxWriter Outbox { get; }
        public EmployerProfileHandlers Handlers { get; }
        public EmployerProfileIntegrationEventHandlers EventHandlers { get; }
    }
}
