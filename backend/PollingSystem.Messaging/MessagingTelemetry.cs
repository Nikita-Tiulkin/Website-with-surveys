using System.Diagnostics;
using System.Text;
using RabbitMQ.Client;

namespace PollingSystem.Messaging;

public static class MessagingTelemetry
{
    public const string ActivitySourceName = "PollingSystem.Messaging";

    public static readonly ActivitySource ActivitySource =
        new(ActivitySourceName);

    public static void Inject(BasicProperties properties)
    {
        Activity? activity = Activity.Current;
        if (activity is null)
        {
            return;
        }

        properties.Headers ??= new Dictionary<string, object?>();
        properties.Headers["traceparent"] = Encoding.UTF8.GetBytes(activity.Id!);

        if (!string.IsNullOrWhiteSpace(activity.TraceStateString))
        {
            properties.Headers["tracestate"] =
                Encoding.UTF8.GetBytes(activity.TraceStateString);
        }

        string? correlationId = activity.GetBaggageItem("correlationId");
        if (!string.IsNullOrWhiteSpace(correlationId))
        {
            properties.Headers["x-correlation-id"] =
                Encoding.UTF8.GetBytes(correlationId);
        }
    }

    public static Activity? StartConsumerActivity(
        string queueName,
        IDictionary<string, object?>? headers)
    {
        ActivityContext parentContext = default;
        string? traceParent = ReadHeader(headers, "traceparent");
        string? traceState = ReadHeader(headers, "tracestate");

        if (!string.IsNullOrWhiteSpace(traceParent))
        {
            ActivityContext.TryParse(
                traceParent,
                traceState,
                isRemote: true,
                out parentContext);
        }

        Activity? activity = ActivitySource.StartActivity(
            $"rabbitmq consume {queueName}",
            ActivityKind.Consumer,
            parentContext);

        activity?.SetTag("messaging.system", "rabbitmq");
        activity?.SetTag("messaging.destination.name", queueName);
        activity?.SetTag("messaging.operation.type", "process");

        string? correlationId = ReadCorrelationId(headers);
        if (!string.IsNullOrWhiteSpace(correlationId))
        {
            activity?.AddBaggage("correlationId", correlationId);
        }

        return activity;
    }

    public static string? ReadCorrelationId(
        IDictionary<string, object?>? headers)
    {
        return ReadHeader(headers, "x-correlation-id");
    }

    private static string? ReadHeader(
        IDictionary<string, object?>? headers,
        string name)
    {
        if (headers is null || !headers.TryGetValue(name, out object? value))
        {
            return null;
        }

        return value switch
        {
            byte[] bytes => Encoding.UTF8.GetString(bytes),
            ReadOnlyMemory<byte> memory => Encoding.UTF8.GetString(memory.Span),
            string text => text,
            _ => value?.ToString()
        };
    }
}
