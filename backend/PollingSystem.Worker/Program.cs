using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using PollingSystem.Data;
using PollingSystem.Messaging;
using PollingSystem.Worker.Services;
using Prometheus;
using Serilog;
using Serilog.Events;
using Serilog.Formatting.Json;
using Serilog.Sinks.Network;

HostApplicationBuilder builder = Host.CreateApplicationBuilder(args);

builder.Services.AddSerilog((services, loggerConfiguration) =>
{
    loggerConfiguration
        .MinimumLevel.Information()
        .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
        .Enrich.FromLogContext()
        .Enrich.WithProperty("Service", "polling-worker")
        .Enrich.WithProperty("Environment", builder.Environment.EnvironmentName)
        .WriteTo.Console(new JsonFormatter(renderMessage: true));

    string? logstashHost = builder.Configuration["LOGSTASH_HOST"];
    if (!string.IsNullOrWhiteSpace(logstashHost))
    {
        int logstashPort = builder.Configuration.GetValue("LOGSTASH_PORT", 5000);
        string logstashUri = $"tcp://{logstashHost}:{logstashPort}";

        loggerConfiguration.WriteTo.TCPSink(logstashUri);
    }
});

string? connectionString = builder.Configuration["DATABASE_URL"];
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException("Не задан DATABASE_URL.");
}

builder.Services.AddOpenTelemetry()
    .WithTracing(tracing =>
    {
        tracing.SetResourceBuilder(ResourceBuilder.CreateDefault().AddService("polling-worker"))
            .AddSource(MessagingTelemetry.ActivitySourceName);

        string? otlpEndpoint = builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"];
        if (!string.IsNullOrWhiteSpace(otlpEndpoint))
        {
            tracing.AddOtlpExporter(options => options.Endpoint = new Uri(otlpEndpoint));
        }
    });

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString));

builder.Services.AddSingleton<IEventPublisher>(_ =>
    new RabbitMqEventPublisher(
        builder.Configuration["RabbitMq:Host"] ?? "localhost",
        int.TryParse(builder.Configuration["RabbitMq:Port"], out int rabbitPort)
            ? rabbitPort
            : 5672,
        builder.Configuration["RabbitMq:UserName"] ?? "guest",
        builder.Configuration["RabbitMq:Password"] ?? "guest"));

builder.Services.AddHostedService<SurveyEventConsumer>();
builder.Services.AddHostedService<ExpiredSurveyCloser>();

using KestrelMetricServer metricServer = new(port: 9464);
metricServer.Start();

await builder.Build().RunAsync();
