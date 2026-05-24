using EmployerProfile.Application;
using EmployerProfile.Contracts;
using EmployerProfile.Domain;
using JobSite.SharedKernel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using System.Text;
using System.Text.Json;

namespace EmployerProfile.Infrastructure;

public static class EmployerProfileModule
{
    public static IServiceCollection AddEmployerProfileModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(new EmployerProfileInfrastructureOptions(
            configuration.GetConnectionString("MongoDb") ?? "mongodb://localhost:27017/",
            configuration.GetConnectionString("RabbitMQ") ?? "",
            configuration.GetSection("EmployerProfile")["MongoDatabaseName"] ?? "jobsite_employer_profile",
            configuration.GetSection("EmployerProfile")["RabbitMqExchange"] ?? "jobsite.integration-events",
            configuration.GetSection("EmployerProfile")["RabbitMqQueue"] ?? "employer-profile.integration-events"));
        services.AddSingleton<MongoCollectionRegistry>();
        services.AddSingleton<EmployerProfileMongoContext>();
        services.AddHostedService<MongoIndexInitializer>();
        services.AddSingleton<IClock, SystemClock>();
        services.AddSingleton<IEmployerProfileRepository, MongoEmployerProfileRepository>();
        services.AddSingleton<IShortlistRepository, MongoShortlistRepository>();
        services.AddSingleton<IDashboardProjectionStore, MongoDashboardProjectionStore>();
        services.AddSingleton<IOutboxWriter, MongoOutboxWriter>();
        services.AddSingleton<IInboxStore, MongoInboxStore>();
        services.AddSingleton<IEmployerProfileUnitOfWork, MongoUnitOfWork>();
        services.AddSingleton<IIdentityProvisioningApi, StubIdentityProvisioningApi>();
        services.AddSingleton<IObjectStorage, StubObjectStorage>();
        services.AddSingleton<IVirusScanner, StubVirusScanner>();
        services.AddScoped<EmployerProfileHandlers>();
        services.AddScoped<EmployerProfileIntegrationEventHandlers>();
        services.AddScoped<IEmployerProfilePublicApi, EmployerProfilePublicApi>();
        services.AddHostedService<RabbitMqEmployerProfileConsumer>();
        return services;
    }
}

public sealed record EmployerProfileInfrastructureOptions(
    string MongoConnectionString,
    string RabbitMqConnectionString,
    string MongoDatabaseName,
    string RabbitMqExchange,
    string RabbitMqQueue);

public sealed class RabbitMqEmployerProfileConsumer(
    EmployerProfileInfrastructureOptions options,
    IServiceScopeFactory scopeFactory,
    ILogger<RabbitMqEmployerProfileConsumer> logger) : BackgroundService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private IConnection? _connection;
    private IModel? _channel;

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (string.IsNullOrWhiteSpace(options.RabbitMqConnectionString))
        {
            logger.LogWarning("RabbitMQ connection string is empty; EmployerProfile consumer is disabled.");
            return Task.CompletedTask;
        }

        var factory = new ConnectionFactory
        {
            Uri = new Uri(options.RabbitMqConnectionString),
            DispatchConsumersAsync = true,
            AutomaticRecoveryEnabled = true,
            NetworkRecoveryInterval = TimeSpan.FromSeconds(10)
        };

        _connection = factory.CreateConnection("jobsite-employer-profile-consumer");
        _channel = _connection.CreateModel();
        _channel.BasicQos(0, 10, false);
        _channel.ExchangeDeclare(options.RabbitMqExchange, ExchangeType.Topic, durable: true, autoDelete: false);
        _channel.QueueDeclare(options.RabbitMqQueue, durable: true, exclusive: false, autoDelete: false);

        foreach (var routingKey in RabbitMqEmployerProfileMessageDispatcher.SupportedEventNames)
            _channel.QueueBind(options.RabbitMqQueue, options.RabbitMqExchange, routingKey);

        var consumer = new AsyncEventingBasicConsumer(_channel);
        consumer.Received += OnMessageReceived;
        _channel.BasicConsume(options.RabbitMqQueue, autoAck: false, consumer);

        logger.LogInformation("EmployerProfile RabbitMQ consumer started. Exchange: {Exchange}; Queue: {Queue}", options.RabbitMqExchange, options.RabbitMqQueue);
        return Task.CompletedTask;
    }

    private async Task OnMessageReceived(object sender, BasicDeliverEventArgs args)
    {
        if (_channel is null) return;

        try
        {
            var messageType = ResolveMessageType(args);
            var body = Encoding.UTF8.GetString(args.Body.Span);

            await using var scope = scopeFactory.CreateAsyncScope();
            var handlers = scope.ServiceProvider.GetRequiredService<EmployerProfileIntegrationEventHandlers>();
            await RabbitMqEmployerProfileMessageDispatcher.Dispatch(messageType, body, handlers, CancellationToken.None);

            _channel.BasicAck(args.DeliveryTag, multiple: false);
        }
        catch (NotSupportedException ex)
        {
            logger.LogWarning(ex, "Unsupported EmployerProfile RabbitMQ message. RoutingKey: {RoutingKey}", args.RoutingKey);
            _channel.BasicNack(args.DeliveryTag, multiple: false, requeue: false);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to consume EmployerProfile RabbitMQ message. RoutingKey: {RoutingKey}", args.RoutingKey);
            _channel.BasicNack(args.DeliveryTag, multiple: false, requeue: true);
        }
    }

    private static string ResolveMessageType(BasicDeliverEventArgs args)
    {
        if (!string.IsNullOrWhiteSpace(args.BasicProperties?.Type))
            return args.BasicProperties.Type;

        if (args.BasicProperties?.Headers is not null)
        {
            foreach (var key in new[] { "message-type", "event-type", "type" })
            {
                if (!args.BasicProperties.Headers.TryGetValue(key, out var value)) continue;
                return value switch
                {
                    byte[] bytes => Encoding.UTF8.GetString(bytes),
                    string text => text,
                    _ => value.ToString() ?? args.RoutingKey
                };
            }
        }

        return args.RoutingKey;
    }

    public override void Dispose()
    {
        _channel?.Dispose();
        _connection?.Dispose();
        base.Dispose();
    }
}

public static class RabbitMqEmployerProfileMessageDispatcher
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static readonly IReadOnlyCollection<string> SupportedEventNames =
    [
        nameof(UserAccountActivatedIntegrationEvent),
        nameof(AccountDeactivatedIntegrationEvent),
        nameof(UserAccountSuspendedIntegrationEvent),
        nameof(UserAccountReinstatedIntegrationEvent),
        nameof(EmployerVerifiedByGovernmentIntegrationEvent),
        nameof(EmployerVerificationFailedByGovernmentIntegrationEvent),
        nameof(JobPostingPublishedIntegrationEvent),
        nameof(JobPostingClosedIntegrationEvent),
        "JobPostingExpiredIntegrationEvent",
        "JobPostingSuspendedIntegrationEvent",
        nameof(ApplicationSubmittedIntegrationEvent),
        nameof(CandidateRecommendationGeneratedIntegrationEvent)
    ];

    public static Task Dispatch(string messageType, string json, EmployerProfileIntegrationEventHandlers handlers, CancellationToken cancellationToken)
    {
        messageType = NormalizeTypeName(messageType, json);
        var payload = ExtractPayloadJson(json);

        return messageType switch
        {
            nameof(UserAccountActivatedIntegrationEvent) => handlers.Handle(Deserialize<UserAccountActivatedIntegrationEvent>(payload), cancellationToken),
            nameof(AccountDeactivatedIntegrationEvent) => handlers.Handle(Deserialize<AccountDeactivatedIntegrationEvent>(payload), cancellationToken),
            nameof(UserAccountSuspendedIntegrationEvent) => handlers.Handle(Deserialize<UserAccountSuspendedIntegrationEvent>(payload), cancellationToken),
            nameof(UserAccountReinstatedIntegrationEvent) => handlers.Handle(Deserialize<UserAccountReinstatedIntegrationEvent>(payload), cancellationToken),
            nameof(EmployerVerifiedByGovernmentIntegrationEvent) => handlers.Handle(Deserialize<EmployerVerifiedByGovernmentIntegrationEvent>(payload), cancellationToken),
            nameof(EmployerVerificationFailedByGovernmentIntegrationEvent) => handlers.Handle(Deserialize<EmployerVerificationFailedByGovernmentIntegrationEvent>(payload), cancellationToken),
            nameof(JobPostingPublishedIntegrationEvent) => handlers.Handle(Deserialize<JobPostingPublishedIntegrationEvent>(payload), cancellationToken),
            nameof(JobPostingClosedIntegrationEvent) or "JobPostingExpiredIntegrationEvent" or "JobPostingSuspendedIntegrationEvent" => handlers.Handle(Deserialize<JobPostingClosedIntegrationEvent>(payload), cancellationToken),
            nameof(ApplicationSubmittedIntegrationEvent) => handlers.Handle(Deserialize<ApplicationSubmittedIntegrationEvent>(payload), cancellationToken),
            nameof(CandidateRecommendationGeneratedIntegrationEvent) => handlers.Handle(Deserialize<CandidateRecommendationGeneratedIntegrationEvent>(payload), cancellationToken),
            _ => throw new NotSupportedException($"Unsupported EmployerProfile integration event type '{messageType}'.")
        };
    }

    private static string NormalizeTypeName(string messageType, string json)
    {
        messageType = messageType.Split('.').Last().Trim();
        if (!string.IsNullOrWhiteSpace(messageType)) return messageType;

        using var document = JsonDocument.Parse(json);
        foreach (var propertyName in new[] { "type", "eventType", "messageType" })
        {
            if (document.RootElement.TryGetProperty(propertyName, out var property))
                return property.GetString()?.Split('.').Last() ?? "";
        }

        return "";
    }

    private static string ExtractPayloadJson(string json)
    {
        using var document = JsonDocument.Parse(json);
        foreach (var propertyName in new[] { "payload", "data", "message" })
        {
            if (document.RootElement.TryGetProperty(propertyName, out var property) && property.ValueKind == JsonValueKind.Object)
                return property.GetRawText();
        }

        return json;
    }

    private static T Deserialize<T>(string json) =>
        JsonSerializer.Deserialize<T>(json, JsonOptions)
        ?? throw new JsonException($"Could not deserialize {typeof(T).Name}.");
}

public sealed class MongoCollectionRegistry
{
    public string[] Collections { get; } =
    [
        "employer_profiles",
        "shortlists",
        "dashboard_postings",
        "dashboard_applications",
        "dashboard_matched_candidates",
        "outbox_messages",
        "inbox_messages"
    ];

    public string[] UniqueIndexes { get; } =
    [
        "employer_profiles.userId",
        "employer_profiles.companyIdentifier",
        "shortlists.employerProfileId+name",
        "dashboard_matched_candidates.employerUserId+postingId+candidateUserId"
    ];
}

public sealed class EmployerProfileMongoContext
{
    public EmployerProfileMongoContext(EmployerProfileInfrastructureOptions options)
    {
        var client = new MongoClient(options.MongoConnectionString);
        Database = client.GetDatabase(options.MongoDatabaseName);
        EmployerProfiles = Database.GetCollection<EmployerProfileDocument>("employer_profiles");
        Shortlists = Database.GetCollection<ShortlistDocument>("shortlists");
        DashboardPostings = Database.GetCollection<DashboardPostingDocument>("dashboard_postings");
        DashboardApplications = Database.GetCollection<DashboardApplicationDocument>("dashboard_applications");
        DashboardMatchedCandidates = Database.GetCollection<DashboardMatchedCandidateDocument>("dashboard_matched_candidates");
        OutboxMessages = Database.GetCollection<OutboxMessageDocument>("outbox_messages");
        InboxMessages = Database.GetCollection<InboxMessageDocument>("inbox_messages");
    }

    public IMongoDatabase Database { get; }
    public IMongoCollection<EmployerProfileDocument> EmployerProfiles { get; }
    public IMongoCollection<ShortlistDocument> Shortlists { get; }
    public IMongoCollection<DashboardPostingDocument> DashboardPostings { get; }
    public IMongoCollection<DashboardApplicationDocument> DashboardApplications { get; }
    public IMongoCollection<DashboardMatchedCandidateDocument> DashboardMatchedCandidates { get; }
    public IMongoCollection<OutboxMessageDocument> OutboxMessages { get; }
    public IMongoCollection<InboxMessageDocument> InboxMessages { get; }
}

public sealed class MongoIndexInitializer(EmployerProfileMongoContext context, ILogger<MongoIndexInitializer> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await context.EmployerProfiles.Indexes.CreateManyAsync([
            new CreateIndexModel<EmployerProfileDocument>(
                Builders<EmployerProfileDocument>.IndexKeys.Ascending(x => x.UserId),
                new CreateIndexOptions { Unique = true, Name = "ux_employer_profiles_user_id" }),
            new CreateIndexModel<EmployerProfileDocument>(
                Builders<EmployerProfileDocument>.IndexKeys.Ascending(x => x.CompanyIdentifier),
                new CreateIndexOptions { Unique = true, Name = "ux_employer_profiles_company_identifier" })
        ], cancellationToken);

        await context.Shortlists.Indexes.CreateOneAsync(
            new CreateIndexModel<ShortlistDocument>(
                Builders<ShortlistDocument>.IndexKeys.Ascending(x => x.EmployerProfileId).Ascending(x => x.Name),
                new CreateIndexOptions { Unique = true, Name = "ux_shortlists_employer_profile_id_name" }),
            cancellationToken: cancellationToken);

        await context.DashboardMatchedCandidates.Indexes.CreateOneAsync(
            new CreateIndexModel<DashboardMatchedCandidateDocument>(
                Builders<DashboardMatchedCandidateDocument>.IndexKeys.Ascending(x => x.EmployerUserId).Ascending(x => x.PostingId).Ascending(x => x.CandidateUserId),
                new CreateIndexOptions { Unique = true, Name = "ux_dashboard_matches_employer_posting_candidate" }),
            cancellationToken: cancellationToken);

        logger.LogInformation("EmployerProfile MongoDB collections and indexes are ready.");
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

public sealed class MongoEmployerProfileRepository(EmployerProfileMongoContext context) : IEmployerProfileRepository
{
    public async Task Add(Domain.EmployerProfile profile, CancellationToken cancellationToken) =>
        await context.EmployerProfiles.InsertOneAsync(EmployerProfileMapper.ToDocument(profile), cancellationToken: cancellationToken);

    public async Task<bool> CompanyIdentifierExists(CompanyIdentifier companyIdentifier, CancellationToken cancellationToken) =>
        await context.EmployerProfiles.Find(x => x.CompanyIdentifier == companyIdentifier.Value).AnyAsync(cancellationToken);

    public async Task<Domain.EmployerProfile?> GetById(EmployerProfileId id, CancellationToken cancellationToken)
    {
        var document = await context.EmployerProfiles.Find(x => x.Id == id.Value).FirstOrDefaultAsync(cancellationToken);
        return document is null ? null : EmployerProfileMapper.ToDomain(document);
    }

    public async Task<Domain.EmployerProfile?> GetByUserId(Guid userId, CancellationToken cancellationToken)
    {
        var document = await context.EmployerProfiles.Find(x => x.UserId == userId).FirstOrDefaultAsync(cancellationToken);
        return document is null ? null : EmployerProfileMapper.ToDomain(document);
    }

    public async Task Update(Domain.EmployerProfile profile, CancellationToken cancellationToken)
    {
        var currentVersion = profile.Version;
        profile.Version++;
        var result = await context.EmployerProfiles.ReplaceOneAsync(
            x => x.Id == profile.Id.Value && x.Version == currentVersion,
            EmployerProfileMapper.ToDocument(profile),
            new ReplaceOptions { IsUpsert = false },
            cancellationToken);

        if (result.MatchedCount == 0)
            throw new InvalidOperationException("Optimistic concurrency conflict on employer_profiles.");
    }
}

public sealed class MongoShortlistRepository(EmployerProfileMongoContext context) : IShortlistRepository
{
    public async Task Add(Shortlist shortlist, CancellationToken cancellationToken) =>
        await context.Shortlists.InsertOneAsync(ShortlistMapper.ToDocument(shortlist), cancellationToken: cancellationToken);

    public async Task<Shortlist?> GetById(ShortlistId id, CancellationToken cancellationToken)
    {
        var document = await context.Shortlists.Find(x => x.Id == id.Value).FirstOrDefaultAsync(cancellationToken);
        return document is null ? null : ShortlistMapper.ToDomain(document);
    }

    public async Task<IReadOnlyCollection<Shortlist>> GetByEmployerProfileId(EmployerProfileId employerProfileId, CancellationToken cancellationToken)
    {
        var documents = await context.Shortlists.Find(x => x.EmployerProfileId == employerProfileId.Value).ToListAsync(cancellationToken);
        return documents.Select(ShortlistMapper.ToDomain).ToArray();
    }

    public async Task Update(Shortlist shortlist, CancellationToken cancellationToken)
    {
        var currentVersion = shortlist.Version;
        shortlist.Version++;
        var result = await context.Shortlists.ReplaceOneAsync(
            x => x.Id == shortlist.Id.Value && x.Version == currentVersion,
            ShortlistMapper.ToDocument(shortlist),
            cancellationToken: cancellationToken);

        if (result.MatchedCount == 0)
            throw new InvalidOperationException("Optimistic concurrency conflict on shortlists.");
    }
}

public sealed class MongoDashboardProjectionStore(EmployerProfileMongoContext context) : IDashboardProjectionStore
{
    public async Task AddApplication(DashboardApplicationDto application, CancellationToken cancellationToken) =>
        await context.DashboardApplications.ReplaceOneAsync(
            x => x.Id == application.ApplicationId,
            DashboardApplicationDocument.FromDto(application),
            new ReplaceOptions { IsUpsert = true },
            cancellationToken);

    public async Task<EmployerDashboardDto> GetDashboard(Guid employerUserId, int shortlistCount, CancellationToken cancellationToken)
    {
        var activePostings = await context.DashboardPostings.CountDocumentsAsync(x => x.EmployerUserId == employerUserId && x.Status == "Published", cancellationToken: cancellationToken);
        var applications = await context.DashboardApplications.CountDocumentsAsync(x => x.EmployerUserId == employerUserId, cancellationToken: cancellationToken);
        var candidates = await context.DashboardMatchedCandidates.CountDocumentsAsync(x => x.EmployerUserId == employerUserId, cancellationToken: cancellationToken);
        return new EmployerDashboardDto((int)activePostings, (int)applications, (int)candidates, shortlistCount);
    }

    public async Task<IReadOnlyCollection<MatchedCandidateDto>> GetMatchedCandidates(Guid employerUserId, CancellationToken cancellationToken)
    {
        var documents = await context.DashboardMatchedCandidates.Find(x => x.EmployerUserId == employerUserId).ToListAsync(cancellationToken);
        return documents.Select(x => x.ToDto()).ToArray();
    }

    public async Task<IReadOnlyCollection<DashboardPostingDto>> GetPostings(Guid employerUserId, CancellationToken cancellationToken)
    {
        var documents = await context.DashboardPostings.Find(x => x.EmployerUserId == employerUserId).ToListAsync(cancellationToken);
        return documents.Select(x => x.ToDto()).ToArray();
    }

    public async Task UpsertMatchedCandidate(MatchedCandidateDto candidate, CancellationToken cancellationToken) =>
        await context.DashboardMatchedCandidates.ReplaceOneAsync(
            x => x.EmployerUserId == candidate.EmployerUserId && x.PostingId == candidate.PostingId && x.CandidateUserId == candidate.CandidateUserId,
            DashboardMatchedCandidateDocument.FromDto(candidate),
            new ReplaceOptions { IsUpsert = true },
            cancellationToken);

    public async Task UpsertPosting(DashboardPostingDto posting, CancellationToken cancellationToken) =>
        await context.DashboardPostings.ReplaceOneAsync(
            x => x.Id == posting.PostingId,
            DashboardPostingDocument.FromDto(posting),
            new ReplaceOptions { IsUpsert = true },
            cancellationToken);
}

public sealed class MongoOutboxWriter(EmployerProfileMongoContext context) : IOutboxWriter
{
    public async Task Add(IIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        var document = new OutboxMessageDocument
        {
            Id = Guid.NewGuid(),
            Type = integrationEvent.GetType().Name,
            Content = JsonSerializer.Serialize(integrationEvent, integrationEvent.GetType(), new JsonSerializerOptions(JsonSerializerDefaults.Web)),
            OccurredOnUtc = integrationEvent.OccurredOnUtc
        };
        await context.OutboxMessages.InsertOneAsync(document, cancellationToken: cancellationToken);
    }
}

public sealed class MongoInboxStore(EmployerProfileMongoContext context) : IInboxStore
{
    public async Task<bool> HasProcessed(Guid eventId, CancellationToken cancellationToken) =>
        await context.InboxMessages.Find(x => x.Id == eventId).AnyAsync(cancellationToken);

    public async Task MarkProcessed(Guid eventId, CancellationToken cancellationToken)
    {
        await context.InboxMessages.ReplaceOneAsync(
            x => x.Id == eventId,
            new InboxMessageDocument { Id = eventId, ProcessedOnUtc = DateTime.UtcNow },
            new ReplaceOptions { IsUpsert = true },
            cancellationToken);
    }
}

public sealed class MongoUnitOfWork : IEmployerProfileUnitOfWork
{
    public Task SaveChanges(CancellationToken cancellationToken) => Task.CompletedTask;
}

public sealed class InMemoryEmployerProfileRepository : IEmployerProfileRepository
{
    private readonly Dictionary<Guid, Domain.EmployerProfile> _profiles = [];

    public Task Add(Domain.EmployerProfile profile, CancellationToken cancellationToken)
    {
        if (_profiles.Values.Any(x => x.UserId == profile.UserId || x.CompanyIdentifier.Value == profile.CompanyIdentifier.Value))
            throw new InvalidOperationException("Unique index violation on employer_profiles.");
        profile.Version++;
        _profiles[profile.Id.Value] = profile;
        return Task.CompletedTask;
    }

    public Task<bool> CompanyIdentifierExists(CompanyIdentifier companyIdentifier, CancellationToken cancellationToken) =>
        Task.FromResult(_profiles.Values.Any(x => x.CompanyIdentifier.Value == companyIdentifier.Value));

    public Task<Domain.EmployerProfile?> GetById(EmployerProfileId id, CancellationToken cancellationToken) =>
        Task.FromResult(_profiles.GetValueOrDefault(id.Value));

    public Task<Domain.EmployerProfile?> GetByUserId(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(_profiles.Values.FirstOrDefault(x => x.UserId == userId));

    public Task Update(Domain.EmployerProfile profile, CancellationToken cancellationToken)
    {
        profile.Version++;
        _profiles[profile.Id.Value] = profile;
        return Task.CompletedTask;
    }
}

public sealed class InMemoryShortlistRepository : IShortlistRepository
{
    private readonly Dictionary<Guid, Shortlist> _shortlists = [];

    public Task Add(Shortlist shortlist, CancellationToken cancellationToken)
    {
        if (_shortlists.Values.Any(x => x.EmployerProfileId == shortlist.EmployerProfileId && string.Equals(x.Name, shortlist.Name, StringComparison.OrdinalIgnoreCase) && !x.IsDeleted))
            throw new InvalidOperationException("Unique index violation on shortlists.");
        shortlist.Version++;
        _shortlists[shortlist.Id.Value] = shortlist;
        return Task.CompletedTask;
    }

    public Task<Shortlist?> GetById(ShortlistId id, CancellationToken cancellationToken) =>
        Task.FromResult(_shortlists.GetValueOrDefault(id.Value));

    public Task<IReadOnlyCollection<Shortlist>> GetByEmployerProfileId(EmployerProfileId employerProfileId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyCollection<Shortlist>>(_shortlists.Values.Where(x => x.EmployerProfileId == employerProfileId).ToArray());

    public Task Update(Shortlist shortlist, CancellationToken cancellationToken)
    {
        shortlist.Version++;
        _shortlists[shortlist.Id.Value] = shortlist;
        return Task.CompletedTask;
    }
}

public sealed class InMemoryDashboardProjectionStore : IDashboardProjectionStore
{
    private readonly Dictionary<Guid, DashboardPostingDto> _postings = [];
    private readonly Dictionary<Guid, DashboardApplicationDto> _applications = [];
    private readonly Dictionary<string, MatchedCandidateDto> _candidates = [];

    public Task AddApplication(DashboardApplicationDto application, CancellationToken cancellationToken)
    {
        _applications[application.ApplicationId] = application;
        return Task.CompletedTask;
    }

    public Task<EmployerDashboardDto> GetDashboard(Guid employerUserId, int shortlistCount, CancellationToken cancellationToken)
    {
        var active = _postings.Values.Count(x => x.EmployerUserId == employerUserId && string.Equals(x.Status, "Published", StringComparison.OrdinalIgnoreCase));
        var apps = _applications.Values.Count(x => x.EmployerUserId == employerUserId);
        var matched = _candidates.Values.Count(x => x.EmployerUserId == employerUserId);
        return Task.FromResult(new EmployerDashboardDto(active, apps, matched, shortlistCount));
    }

    public Task<IReadOnlyCollection<MatchedCandidateDto>> GetMatchedCandidates(Guid employerUserId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyCollection<MatchedCandidateDto>>(_candidates.Values.Where(x => x.EmployerUserId == employerUserId).ToArray());

    public Task<IReadOnlyCollection<DashboardPostingDto>> GetPostings(Guid employerUserId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyCollection<DashboardPostingDto>>(_postings.Values.Where(x => x.EmployerUserId == employerUserId).ToArray());

    public Task UpsertMatchedCandidate(MatchedCandidateDto candidate, CancellationToken cancellationToken)
    {
        _candidates[$"{candidate.EmployerUserId:N}:{candidate.PostingId:N}:{candidate.CandidateUserId:N}"] = candidate;
        return Task.CompletedTask;
    }

    public Task UpsertPosting(DashboardPostingDto posting, CancellationToken cancellationToken)
    {
        _postings[posting.PostingId] = posting;
        return Task.CompletedTask;
    }
}

public sealed record OutboxMessage(Guid Id, string Type, IIntegrationEvent Content, DateTime OccurredOnUtc, DateTime? ProcessedOnUtc, string? Error);

public sealed class InMemoryOutboxWriter : IOutboxWriter
{
    private readonly List<OutboxMessage> _messages = [];
    public IReadOnlyCollection<OutboxMessage> Messages => _messages.AsReadOnly();
    public Task Add(IIntegrationEvent integrationEvent, CancellationToken cancellationToken)
    {
        _messages.Add(new OutboxMessage(Guid.NewGuid(), integrationEvent.GetType().Name, integrationEvent, integrationEvent.OccurredOnUtc, null, null));
        return Task.CompletedTask;
    }
}

public sealed class InMemoryInboxStore : IInboxStore
{
    private readonly HashSet<Guid> _processed = [];
    public Task<bool> HasProcessed(Guid eventId, CancellationToken cancellationToken) => Task.FromResult(_processed.Contains(eventId));
    public Task MarkProcessed(Guid eventId, CancellationToken cancellationToken)
    {
        _processed.Add(eventId);
        return Task.CompletedTask;
    }
}

public sealed class InMemoryUnitOfWork : IEmployerProfileUnitOfWork
{
    public Task SaveChanges(CancellationToken cancellationToken) => Task.CompletedTask;
}

public sealed class StubIdentityProvisioningApi : IIdentityProvisioningApi
{
    private readonly HashSet<string> _emails = [];
    private readonly HashSet<string> _mobiles = [];

    public Task<Result<ProvisionedIdentity>> ProvisionCredential(string email, string mobile, string password, string role, CancellationToken cancellationToken)
    {
        if (!_emails.Add(email) || !_mobiles.Add(mobile))
            return Task.FromResult(Result.Failure<ProvisionedIdentity>(CommonErrors.Conflict("E-REG-DUPLICATE", "Email or mobile already exists.")));
        if (password.Length < 6)
            return Task.FromResult(Result.Failure<ProvisionedIdentity>(CommonErrors.Validation("E-REG-PASSWORD-BREACHED", "Password does not satisfy identity policy.")));
        return Task.FromResult(Result.Success(new ProvisionedIdentity(Guid.NewGuid())));
    }
}

public sealed class StubObjectStorage : IObjectStorage
{
    public Task Delete(string storageKey, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<FileReference> Store(UploadFile file, CancellationToken cancellationToken) =>
        Task.FromResult(FileReference.Create($"employer-profile/{Guid.NewGuid():N}/{file.FileName}", file.FileName, file.MimeType, file.SizeBytes).Value!);
}

public sealed class StubVirusScanner : IVirusScanner
{
    public Task<VirusScanResult> Scan(FileReference file, CancellationToken cancellationToken)
    {
        var infected = file.OriginalFileName.Contains("infected", StringComparison.OrdinalIgnoreCase);
        return Task.FromResult(new VirusScanResult(infected ? VirusScanStatus.Infected : VirusScanStatus.Clean, DateTime.UtcNow));
    }
}

public sealed class EmployerProfilePublicApi(IEmployerProfileRepository profiles) : IEmployerProfilePublicApi
{
    public async Task<EmployerSummaryDto?> GetEmployerSummary(Guid employerUserId, CancellationToken cancellationToken = default)
    {
        var profile = await profiles.GetByUserId(employerUserId, cancellationToken);
        return profile is null ? null : new EmployerSummaryDto(profile.Id.Value, profile.UserId, profile.CompanyName.Value, profile.IsVerified);
    }

    public async Task<PublicEmployerProfileDto?> GetPublicProfile(Guid employerProfileId, CancellationToken cancellationToken = default)
    {
        var profile = await profiles.GetById(new EmployerProfileId(employerProfileId), cancellationToken);
        if (profile is null || profile.Status is EmployerProfileStatus.Suspended or EmployerProfileStatus.Deactivated or EmployerProfileStatus.Rejected) return null;
        return new PublicEmployerProfileDto(profile.Id.Value, profile.CompanyName.Value, profile.Logo?.StorageKey, profile.Description?.Value, profile.IsVerified, profile.Images.Select(x => x.File.StorageKey).ToArray());
    }

    public async Task<bool> IsVerified(Guid employerUserId, CancellationToken cancellationToken = default)
    {
        var profile = await profiles.GetByUserId(employerUserId, cancellationToken);
        return profile?.IsVerified == true;
    }
}

public sealed class EmployerProfileDocument
{
    [BsonId] public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Status { get; set; } = "";
    public string CompanyName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Mobile { get; set; } = "";
    public string CompanyIdentifier { get; set; } = "";
    public string? Website { get; set; }
    public string? Industry { get; set; }
    public string? CompanySize { get; set; }
    public AddressDocument? Address { get; set; }
    public string? Description { get; set; }
    public FileReferenceDocument? Logo { get; set; }
    public List<CompanyImageDocument> Images { get; set; } = [];
    public List<SupplementaryDocumentDocument> Documents { get; set; } = [];
    public VerificationStateDocument Verification { get; set; } = new();
    public ProfileCompletenessDocument Completeness { get; set; } = new();
    public DateTime CreatedOnUtc { get; set; }
    public DateTime UpdatedOnUtc { get; set; }
    public int Version { get; set; }
}

public sealed class ShortlistDocument
{
    [BsonId] public Guid Id { get; set; }
    public Guid EmployerProfileId { get; set; }
    public Guid EmployerUserId { get; set; }
    public string Name { get; set; } = "";
    public List<ShortlistMemberDocument> Members { get; set; } = [];
    public DateTime CreatedOnUtc { get; set; }
    public DateTime UpdatedOnUtc { get; set; }
    public bool IsDeleted { get; set; }
    public int Version { get; set; }
}

public sealed class CompanyImageDocument
{
    public Guid Id { get; set; }
    public FileReferenceDocument File { get; set; } = new();
    public VirusScanResultDocument ScanResult { get; set; } = new();
    public DateTime UploadedOnUtc { get; set; }
}

public sealed class SupplementaryDocumentDocument
{
    public Guid Id { get; set; }
    public FileReferenceDocument File { get; set; } = new();
    public string Kind { get; set; } = "";
    public VirusScanResultDocument ScanResult { get; set; } = new();
    public DateTime UploadedOnUtc { get; set; }
}

public sealed class ShortlistMemberDocument
{
    public Guid Id { get; set; }
    public Guid CandidateUserId { get; set; }
    public int? MatchScore { get; set; }
    public DateTime AddedOnUtc { get; set; }
}

public sealed class AddressDocument
{
    public string Line1 { get; set; } = "";
    public string? Line2 { get; set; }
    public string City { get; set; } = "";
    public string District { get; set; } = "";
    public string Postcode { get; set; } = "";
    public string Country { get; set; } = "";
}

public sealed class FileReferenceDocument
{
    public string StorageKey { get; set; } = "";
    public string OriginalFileName { get; set; } = "";
    public string MimeType { get; set; } = "";
    public long SizeBytes { get; set; }
}

public sealed class VirusScanResultDocument
{
    public string Status { get; set; } = nameof(VirusScanStatus.Pending);
    public DateTime? ScannedOnUtc { get; set; }
}

public sealed class VerificationStateDocument
{
    public string Outcome { get; set; } = nameof(VerificationOutcome.NotStarted);
    public string Method { get; set; } = nameof(VerificationMethod.None);
    public string? EvidenceRef { get; set; }
    public string? RejectionReason { get; set; }
    public DateTime? LastAttemptUtc { get; set; }
}

public sealed class ProfileCompletenessDocument
{
    public bool Level1Complete { get; set; }
    public bool Level2Complete { get; set; }
}

public sealed class DashboardPostingDocument
{
    [BsonId] public Guid Id { get; set; }
    public Guid EmployerUserId { get; set; }
    public string Title { get; set; } = "";
    public string Status { get; set; } = "";
    public DateTime LastEventOnUtc { get; set; }
    public DashboardPostingDto ToDto() => new(Id, EmployerUserId, Title, Status, LastEventOnUtc);
    public static DashboardPostingDocument FromDto(DashboardPostingDto dto) => new() { Id = dto.PostingId, EmployerUserId = dto.EmployerUserId, Title = dto.Title, Status = dto.Status, LastEventOnUtc = dto.LastEventOnUtc };
}

public sealed class DashboardApplicationDocument
{
    [BsonId] public Guid Id { get; set; }
    public Guid EmployerUserId { get; set; }
    public Guid PostingId { get; set; }
    public Guid JobSeekerId { get; set; }
    public DateTime SubmittedOnUtc { get; set; }
    public static DashboardApplicationDocument FromDto(DashboardApplicationDto dto) => new() { Id = dto.ApplicationId, EmployerUserId = dto.EmployerUserId, PostingId = dto.PostingId, JobSeekerId = dto.JobSeekerId, SubmittedOnUtc = dto.SubmittedOnUtc };
}

public sealed class DashboardMatchedCandidateDocument
{
    [BsonId] public Guid Id { get; set; }
    public Guid EmployerUserId { get; set; }
    public Guid PostingId { get; set; }
    public Guid CandidateUserId { get; set; }
    public int MatchScore { get; set; }
    public DateTime GeneratedOnUtc { get; set; }
    public string CandidateName { get; set; } = "";
    public MatchedCandidateDto ToDto() => new(Id, EmployerUserId, PostingId, CandidateUserId, MatchScore, GeneratedOnUtc, CandidateName);
    public static DashboardMatchedCandidateDocument FromDto(MatchedCandidateDto dto) => new() { Id = dto.Id, EmployerUserId = dto.EmployerUserId, PostingId = dto.PostingId, CandidateUserId = dto.CandidateUserId, MatchScore = dto.MatchScore, GeneratedOnUtc = dto.GeneratedOnUtc, CandidateName = dto.CandidateName };
}

public sealed class OutboxMessageDocument
{
    [BsonId] public Guid Id { get; set; }
    public string Type { get; set; } = "";
    public string Content { get; set; } = "";
    public DateTime OccurredOnUtc { get; set; }
    public DateTime? ProcessedOnUtc { get; set; }
    public string? Error { get; set; }
}

public sealed class InboxMessageDocument
{
    [BsonId] public Guid Id { get; set; }
    public DateTime ProcessedOnUtc { get; set; }
}

public static class EmployerProfileMapper
{
    public static EmployerProfileDocument ToDocument(Domain.EmployerProfile profile) => new()
    {
        Id = profile.Id.Value,
        UserId = profile.UserId,
        Status = profile.Status.ToString(),
        CompanyName = profile.CompanyName.Value,
        Email = profile.Email.Value,
        Mobile = profile.Mobile.Value,
        CompanyIdentifier = profile.CompanyIdentifier.Value,
        Website = profile.Website?.Value,
        Industry = profile.Industry,
        CompanySize = profile.CompanySize?.ToString(),
        Address = profile.Address is null ? null : ToDocument(profile.Address),
        Description = profile.Description?.Value,
        Logo = profile.Logo is null ? null : ToDocument(profile.Logo),
        Images = profile.Images.Select(ToDocument).ToList(),
        Documents = profile.Documents.Select(ToDocument).ToList(),
        Verification = ToDocument(profile.Verification),
        Completeness = new ProfileCompletenessDocument { Level1Complete = profile.Completeness.Level1Complete, Level2Complete = profile.Completeness.Level2Complete },
        CreatedOnUtc = profile.CreatedOnUtc,
        UpdatedOnUtc = profile.UpdatedOnUtc,
        Version = profile.Version
    };

    public static Domain.EmployerProfile ToDomain(EmployerProfileDocument document) =>
        Domain.EmployerProfile.Rehydrate(
            new EmployerProfileId(document.Id),
            document.UserId,
            Enum.Parse<EmployerProfileStatus>(document.Status),
            CompanyName.Create(document.CompanyName).Value!,
            EmailAddress.Create(document.Email).Value!,
            MobileNumber.Create(document.Mobile).Value!,
            CompanyIdentifier.Create(document.CompanyIdentifier).Value!,
            document.Website is null ? null : WebsiteUrl.Create(document.Website).Value,
            document.Industry,
            document.CompanySize is null ? null : Enum.Parse<CompanySize>(document.CompanySize),
            document.Address is null ? null : ToDomain(document.Address),
            document.Description is null ? null : CompanyDescription.Create(document.Description).Value,
            document.Logo is null ? null : ToDomain(document.Logo),
            document.Images.Select(ToDomain).ToArray(),
            document.Documents.Select(ToDomain).ToArray(),
            ToDomain(document.Verification),
            new ProfileCompleteness(document.Completeness.Level1Complete, document.Completeness.Level2Complete),
            document.CreatedOnUtc,
            document.UpdatedOnUtc,
            document.Version);

    private static AddressDocument ToDocument(Address address) => new() { Line1 = address.Line1, Line2 = address.Line2, City = address.City, District = address.District, Postcode = address.Postcode, Country = address.Country };
    private static Address ToDomain(AddressDocument address) => Address.Create(address.Line1, address.Line2, address.City, address.District, address.Postcode, address.Country).Value!;
    private static FileReferenceDocument ToDocument(FileReference file) => new() { StorageKey = file.StorageKey, OriginalFileName = file.OriginalFileName, MimeType = file.MimeType, SizeBytes = file.SizeBytes };
    private static FileReference ToDomain(FileReferenceDocument file) => FileReference.Create(file.StorageKey, file.OriginalFileName, file.MimeType, file.SizeBytes).Value!;
    private static VirusScanResultDocument ToDocument(VirusScanResult scan) => new() { Status = scan.Status.ToString(), ScannedOnUtc = scan.ScannedOnUtc };
    private static VirusScanResult ToDomain(VirusScanResultDocument scan) => new(Enum.Parse<VirusScanStatus>(scan.Status), scan.ScannedOnUtc);
    private static CompanyImageDocument ToDocument(CompanyImage image) => new() { Id = image.Id.Value, File = ToDocument(image.File), ScanResult = ToDocument(image.ScanResult), UploadedOnUtc = image.UploadedOnUtc };
    private static CompanyImage ToDomain(CompanyImageDocument image) => CompanyImage.Rehydrate(new CompanyImageId(image.Id), ToDomain(image.File), ToDomain(image.ScanResult), image.UploadedOnUtc);
    private static SupplementaryDocumentDocument ToDocument(SupplementaryDocument document) => new() { Id = document.Id.Value, File = ToDocument(document.File), Kind = document.Kind.ToString(), ScanResult = ToDocument(document.ScanResult), UploadedOnUtc = document.UploadedOnUtc };
    private static SupplementaryDocument ToDomain(SupplementaryDocumentDocument document) => SupplementaryDocument.Rehydrate(new SupplementaryDocumentId(document.Id), ToDomain(document.File), Enum.Parse<DocumentKind>(document.Kind), ToDomain(document.ScanResult), document.UploadedOnUtc);
    private static VerificationStateDocument ToDocument(VerificationState verification) => new() { Outcome = verification.Outcome.ToString(), Method = verification.Method.ToString(), EvidenceRef = verification.EvidenceRef, RejectionReason = verification.RejectionReason, LastAttemptUtc = verification.LastAttemptUtc };
    private static VerificationState ToDomain(VerificationStateDocument verification) => VerificationState.Create(Enum.Parse<VerificationOutcome>(verification.Outcome), Enum.Parse<VerificationMethod>(verification.Method), verification.EvidenceRef, verification.RejectionReason, verification.LastAttemptUtc).Value!;
}

public static class ShortlistMapper
{
    public static ShortlistDocument ToDocument(Shortlist shortlist) => new()
    {
        Id = shortlist.Id.Value,
        EmployerProfileId = shortlist.EmployerProfileId.Value,
        EmployerUserId = shortlist.EmployerUserId,
        Name = shortlist.Name,
        Members = shortlist.Members.Select(ToDocument).ToList(),
        CreatedOnUtc = shortlist.CreatedOnUtc,
        UpdatedOnUtc = shortlist.UpdatedOnUtc,
        IsDeleted = shortlist.IsDeleted,
        Version = shortlist.Version
    };

    public static Shortlist ToDomain(ShortlistDocument document) =>
        Shortlist.Rehydrate(
            new ShortlistId(document.Id),
            new EmployerProfileId(document.EmployerProfileId),
            document.EmployerUserId,
            document.Name,
            document.Members.Select(ToDomain).ToArray(),
            document.CreatedOnUtc,
            document.UpdatedOnUtc,
            document.IsDeleted,
            document.Version);

    private static ShortlistMemberDocument ToDocument(ShortlistMember member) => new() { Id = member.Id.Value, CandidateUserId = member.CandidateUserId, MatchScore = member.MatchScore, AddedOnUtc = member.AddedOnUtc };
    private static ShortlistMember ToDomain(ShortlistMemberDocument member) => ShortlistMember.Rehydrate(new ShortlistMemberId(member.Id), member.CandidateUserId, member.MatchScore, member.AddedOnUtc);
}
