
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PollingSystem.Data;
using PollingSystem.Messaging;
using PollingSystem.Messaging.Events;
using PollingSystem.Messaging.Queues;
using PollingSystem.Worker.Services;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;
using Xunit;

namespace PollingSystem.Tests;

public sealed class WorkerIntegrationTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres =
        new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("polling_worker_test")
            .WithUsername("polling_test")
            .WithPassword("polling_test")
            .Build();

    private readonly RabbitMqContainer _rabbitMq =
        new RabbitMqBuilder()
            .WithImage("rabbitmq:4-alpine")
            .WithUsername("polling_test")
            .WithPassword("polling_test")
            .Build();

    private IHost _host = null!;
    private IServiceProvider _services = null!;

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        await _rabbitMq.StartAsync();

        HostApplicationBuilder builder = Host.CreateApplicationBuilder();

        builder.Configuration["RabbitMq:Host"] = _rabbitMq.Hostname;
        builder.Configuration["RabbitMq:Port"] =
            _rabbitMq.GetMappedPublicPort(5672).ToString();
        builder.Configuration["RabbitMq:UserName"] = "polling_test";
        builder.Configuration["RabbitMq:Password"] = "polling_test";

        builder.Services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(_postgres.GetConnectionString()));

        builder.Services.AddSingleton<IEventPublisher>(_ =>
            new RabbitMqEventPublisher(
                _rabbitMq.Hostname,
                _rabbitMq.GetMappedPublicPort(5672),
                "polling_test",
                "polling_test"));

        builder.Services.AddHostedService<SurveyEventConsumer>();

        _host = builder.Build();
        _services = _host.Services;

        await using (AsyncServiceScope scope = _services.CreateAsyncScope())
        {
            AppDbContext db = scope.ServiceProvider
                .GetRequiredService<AppDbContext>();

            await db.Database.MigrateAsync();
        }

        await _host.StartAsync();
    }

    public async Task DisposeAsync()
    {
        if (_host is not null)
        {
            await _host.StopAsync();
            _host.Dispose();
        }

        await _rabbitMq.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    [Fact]
    public async Task Worker_ShouldProcessEventAndSaveItToDatabase()
    {
        Guid eventId = Guid.NewGuid();

        SurveyEvent surveyEvent = new()
        {
            EventId = eventId,
            EventType = SurveyEventTypes.Created,
            SurveyId = Guid.NewGuid(),
            SurveyTitle = "Worker integration test",
            UserId = Guid.NewGuid(),
            OccurredAtUtc = DateTime.UtcNow
        };

        IEventPublisher publisher = _services
            .GetRequiredService<IEventPublisher>();

        await publisher.PublishAsync(
            QueueNames.SurveyEvents,
            surveyEvent);

        bool processed = await WaitForProcessedEventAsync(eventId);

        Assert.True(
            processed,
            "Worker не сохранил обработанное событие в PostgreSQL.");
    }

    private async Task<bool> WaitForProcessedEventAsync(Guid eventId)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(20);

        while (DateTime.UtcNow < deadline)
        {
            await using AsyncServiceScope scope =
                _services.CreateAsyncScope();

            AppDbContext db = scope.ServiceProvider
                .GetRequiredService<AppDbContext>();

            bool exists = await db.ProcessedEvents
                .AnyAsync(item => item.EventId == eventId);

            if (exists)
            {
                return true;
            }

            await Task.Delay(200);
        }

        return false;
    }
}
