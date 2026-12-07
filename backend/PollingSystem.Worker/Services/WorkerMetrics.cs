using Prometheus;

namespace PollingSystem.Worker.Services;

public static class WorkerMetrics
{
    public static readonly Counter EventsProcessed = Metrics.CreateCounter(
        "polling_worker_events_processed_total",
        "Количество обработанных Worker событий.",
        new CounterConfiguration
        {
            LabelNames = new[] { "event_type", "result" }
        });

    public static readonly Histogram EventProcessingDuration = Metrics.CreateHistogram(
        "polling_worker_event_processing_duration_seconds",
        "Время обработки события Worker в секундах.");

    public static readonly Histogram ExpiredSurveyJobDuration = Metrics.CreateHistogram(
        "polling_worker_expired_survey_job_duration_seconds",
        "Время выполнения фоновой проверки просроченных опросов в секундах.");

    public static readonly Gauge PendingSurveys = Metrics.CreateGauge(
        "polling_surveys_pending_total",
        "Количество активных опросов, ожидающих завершения.");
}
