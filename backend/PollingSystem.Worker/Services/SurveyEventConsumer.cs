using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PollingSystem.Data;
using PollingSystem.Data.Entities;
using PollingSystem.Messaging;
using PollingSystem.Messaging.Events;
using PollingSystem.Messaging.Queues;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Serilog.Context;

namespace PollingSystem.Worker.Services;

public sealed class SurveyEventConsumer : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IEventPublisher _publisher;
    private readonly IConfiguration _configuration;
    private readonly ILogger<SurveyEventConsumer> _logger;

    public SurveyEventConsumer(
        IServiceScopeFactory scopeFactory,
        IEventPublisher publisher,
        IConfiguration configuration,
        ILogger<SurveyEventConsumer> logger)
    {
        _scopeFactory = scopeFactory;
        _publisher = publisher;
        _configuration = configuration;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            IConnection? connection = null;
            IChannel? channel = null;

            try
            {
                ConnectionFactory factory = CreateConnectionFactory();
                connection = await factory.CreateConnectionAsync(stoppingToken);
                channel = await connection.CreateChannelAsync(
                    cancellationToken: stoppingToken);

                await channel.QueueDeclareAsync(
                    QueueNames.SurveyEvents,
                    durable: true,
                    exclusive: false,
                    autoDelete: false,
                    arguments: null,
                    cancellationToken: stoppingToken);

                await channel.BasicQosAsync(
                    prefetchSize: 0,
                    prefetchCount: 1,
                    global: false,
                    cancellationToken: stoppingToken);

                AsyncEventingBasicConsumer consumer = new(channel);
                consumer.ReceivedAsync += async (_, args) =>
                {
                    SurveyEvent? surveyEvent = null;
                    string eventType = "unknown";
                    string result = "success";
                    long startedAt = Stopwatch.GetTimestamp();

                    using Activity? activity = MessagingTelemetry.StartConsumerActivity(
                        QueueNames.SurveyEvents,
                        args.BasicProperties.Headers);
                    string correlationId =
                        MessagingTelemetry.ReadCorrelationId(args.BasicProperties.Headers) ??
                        activity?.TraceId.ToString() ??
                        string.Empty;

                    using (LogContext.PushProperty("CorrelationId", correlationId))
                    using (LogContext.PushProperty("TraceId", activity?.TraceId.ToString()))
                    using (LogContext.PushProperty("SpanId", activity?.SpanId.ToString()))
                    {
                        try
                        {
                            byte[] body = args.Body.ToArray();
                            surveyEvent = JsonSerializer.Deserialize<SurveyEvent>(body);

                            if (surveyEvent is null || surveyEvent.EventId == Guid.Empty)
                            {
                                throw new InvalidOperationException("Получено некорректное событие.");
                            }

                            eventType = surveyEvent.EventType;

                            using (Activity? dbActivity = MessagingTelemetry.ActivitySource.StartActivity(
                                "postgres process survey event",
                                ActivityKind.Client))
                            {
                                dbActivity?.SetTag("db.system", "postgresql");
                                dbActivity?.SetTag("db.namespace", "polling");
                                dbActivity?.SetTag("db.operation.name", "check_processed_event_and_save");

                                await using AsyncServiceScope scope =
                                    _scopeFactory.CreateAsyncScope();
                                AppDbContext db = scope.ServiceProvider
                                    .GetRequiredService<AppDbContext>();

                                bool alreadyProcessed = await db.ProcessedEvents
                                    .AnyAsync(item => item.EventId == surveyEvent.EventId,
                                        stoppingToken);

                                if (alreadyProcessed)
                                {
                                    result = "duplicate";
                                }
                                else
                                {
                                    await _publisher.PublishAsync(
                                        QueueNames.SurveyNotifications,
                                        surveyEvent,
                                        stoppingToken);

                                    db.ProcessedEvents.Add(new ProcessedEvent
                                    {
                                        EventId = surveyEvent.EventId,
                                        ProcessedAt = DateTime.UtcNow
                                    });
                                    await db.SaveChangesAsync(stoppingToken);
                                }
                            }

                            await channel.BasicAckAsync(args.DeliveryTag, false, stoppingToken);
                        }
                        catch (Exception exception)
                        {
                            result = "error";
                            activity?.SetStatus(ActivityStatusCode.Error, exception.Message);
                            _logger.LogError(exception,
                                "Не удалось обработать событие {EventId}.",
                                surveyEvent?.EventId);

                            await channel.BasicNackAsync(
                                args.DeliveryTag,
                                multiple: false,
                                requeue: true,
                                cancellationToken: CancellationToken.None);
                        }
                        finally
                        {
                            WorkerMetrics.EventsProcessed
                                .WithLabels(eventType, result)
                                .Inc();
                            WorkerMetrics.EventProcessingDuration.Observe(
                                Stopwatch.GetElapsedTime(startedAt).TotalSeconds);
                        }
                    }
                };

                await channel.BasicConsumeAsync(
                    queue: QueueNames.SurveyEvents,
                    autoAck: false,
                    consumer: consumer,
                    cancellationToken: stoppingToken);

                _logger.LogInformation("Worker читает очередь {Queue}.",
                    QueueNames.SurveyEvents);
                await Task.Delay(Timeout.Infinite, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Ошибка подключения к RabbitMQ. Повтор через 5 секунд.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
            finally
            {
                if (channel is not null)
                {
                    await channel.DisposeAsync();
                }

                if (connection is not null)
                {
                    await connection.DisposeAsync();
                }
            }
        }
    }

    private ConnectionFactory CreateConnectionFactory()
    {
        return new ConnectionFactory
        {
            HostName = _configuration["RabbitMq:Host"] ?? "localhost",
            Port = int.TryParse(_configuration["RabbitMq:Port"], out int rabbitPort)
                ? rabbitPort
                : 5672,
            UserName = _configuration["RabbitMq:UserName"] ?? "guest",
            Password = _configuration["RabbitMq:Password"] ?? "guest",
            AutomaticRecoveryEnabled = true,
            NetworkRecoveryInterval = TimeSpan.FromSeconds(10),
            ClientProvidedName = "PollingSystem-worker-consumer"
        };
    }
}
