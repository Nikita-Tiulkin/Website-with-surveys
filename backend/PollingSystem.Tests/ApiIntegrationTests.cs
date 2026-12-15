
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using PollingSystem.Api.Services;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;
using Xunit;

namespace PollingSystem.Tests;

public sealed class ApiIntegrationTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres =
        new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("polling_api_test")
            .WithUsername("polling_test")
            .WithPassword("polling_test")
            .Build();

    private readonly RabbitMqContainer _rabbitMq =
        new RabbitMqBuilder()
            .WithImage("rabbitmq:4-alpine")
            .WithUsername("polling_test")
            .WithPassword("polling_test")
            .Build();

    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    private readonly Dictionary<string, string?> _originalEnvironment = new()
    {
        ["DATABASE_URL"] = Environment.GetEnvironmentVariable("DATABASE_URL"),
        ["JWT_SECRET"] = Environment.GetEnvironmentVariable("JWT_SECRET"),
        ["Jwt__Issuer"] = Environment.GetEnvironmentVariable("Jwt__Issuer"),
        ["Jwt__Audience"] = Environment.GetEnvironmentVariable("Jwt__Audience"),
        ["Jwt__ExpiresMinutes"] = Environment.GetEnvironmentVariable("Jwt__ExpiresMinutes"),
        ["RabbitMq__Host"] = Environment.GetEnvironmentVariable("RabbitMq__Host"),
        ["RabbitMq__Port"] = Environment.GetEnvironmentVariable("RabbitMq__Port"),
        ["RabbitMq__UserName"] = Environment.GetEnvironmentVariable("RabbitMq__UserName"),
        ["RabbitMq__Password"] = Environment.GetEnvironmentVariable("RabbitMq__Password")
    };

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        await _rabbitMq.StartAsync();

        Environment.SetEnvironmentVariable(
            "DATABASE_URL",
            _postgres.GetConnectionString());

        Environment.SetEnvironmentVariable(
            "JWT_SECRET",
            "integration_test_secret_key_123456789");

        Environment.SetEnvironmentVariable(
            "Jwt__Issuer",
            "PollingSystem.Tests");

        Environment.SetEnvironmentVariable(
            "Jwt__Audience",
            "PollingSystem.Tests");

        Environment.SetEnvironmentVariable(
            "Jwt__ExpiresMinutes",
            "60");

        Environment.SetEnvironmentVariable(
            "RabbitMq__Host",
            _rabbitMq.Hostname);

        Environment.SetEnvironmentVariable(
            "RabbitMq__Port",
            _rabbitMq.GetMappedPublicPort(5672).ToString());

        Environment.SetEnvironmentVariable(
            "RabbitMq__UserName",
            "polling_test");

        Environment.SetEnvironmentVariable(
            "RabbitMq__Password",
            "polling_test");

        _factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.ConfigureServices(services =>
                {
                    services.RemoveAll<IHostedService>();
                    services.RemoveAll<SurveyNotificationConsumer>();
                });
            });

        _client = _factory.CreateClient();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        await _rabbitMq.DisposeAsync();
        await _postgres.DisposeAsync();

        foreach (KeyValuePair<string, string?> item in _originalEnvironment)
        {
            Environment.SetEnvironmentVariable(item.Key, item.Value);
        }
    }

    [Fact]
    public async Task AuthenticationAndSurveyCreation_ShouldWorkThroughHttp()
    {
        string email = $"integration_{Guid.NewGuid():N}@example.com";
        string password = "TestPassword123";
        string name = "integration_user";

        object registerRequest = new
        {
            name,
            email,
            password
        };

        HttpResponseMessage registerResponse =
            await _client.PostAsJsonAsync(
                "/api/auth/register",
                registerRequest);

        Assert.Equal(HttpStatusCode.Created, registerResponse.StatusCode);

        HttpResponseMessage duplicateRegisterResponse =
            await _client.PostAsJsonAsync(
                "/api/auth/register",
                registerRequest);

        Assert.Equal(
            HttpStatusCode.Conflict,
            duplicateRegisterResponse.StatusCode);

        HttpResponseMessage loginResponse =
            await _client.PostAsJsonAsync(
                "/api/auth/login",
                new
                {
                    email,
                    password
                });

        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);

        string loginContent =
            await loginResponse.Content.ReadAsStringAsync();

        using JsonDocument loginJson = JsonDocument.Parse(loginContent);

        string token = loginJson.RootElement
            .GetProperty("token")
            .GetString()!;

        Assert.False(string.IsNullOrWhiteSpace(token));

        HttpResponseMessage unauthorizedResponse =
            await _client.GetAsync("/api/auth/me");

        Assert.Equal(
            HttpStatusCode.Unauthorized,
            unauthorizedResponse.StatusCode);

        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", token);

        HttpResponseMessage currentUserResponse =
            await _client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.OK, currentUserResponse.StatusCode);

        string userContent =
            await currentUserResponse.Content.ReadAsStringAsync();

        using JsonDocument userJson = JsonDocument.Parse(userContent);

        Assert.Equal(
            email,
            userJson.RootElement.GetProperty("email").GetString());

        Assert.Equal(
            name,
            userJson.RootElement.GetProperty("name").GetString());

        HttpResponseMessage surveysResponse =
            await _client.GetAsync("/api/surveys");

        Assert.Equal(HttpStatusCode.OK, surveysResponse.StatusCode);

        object createSurveyRequest = new
        {
            title = "Integration test survey",
            description = "Survey created during API integration testing",
            questions = new[]
            {
                new
                {
                    title = "Do you like integration tests?",
                    type = "single",
                    isRequired = true,
                    options = new[]
                    {
                        new { text = "Yes" },
                        new { text = "No" }
                    }
                }
            }
        };

        HttpResponseMessage createSurveyResponse =
            await _client.PostAsJsonAsync(
                "/api/surveys",
                createSurveyRequest);

        Assert.Equal(
            HttpStatusCode.Created,
            createSurveyResponse.StatusCode);

        string createdSurveyContent =
            await createSurveyResponse.Content.ReadAsStringAsync();

        using JsonDocument createdSurveyJson =
            JsonDocument.Parse(createdSurveyContent);

        Guid surveyId = createdSurveyJson.RootElement
            .GetProperty("id")
            .GetGuid();

        Assert.NotEqual(Guid.Empty, surveyId);

        Assert.Equal(
            "Integration test survey",
            createdSurveyJson.RootElement.GetProperty("title").GetString());

        HttpResponseMessage getSurveyResponse =
            await _client.GetAsync($"/api/surveys/{surveyId}");

        Assert.Equal(HttpStatusCode.OK, getSurveyResponse.StatusCode);

        string surveyContent =
            await getSurveyResponse.Content.ReadAsStringAsync();

        using JsonDocument surveyJson = JsonDocument.Parse(surveyContent);

        Assert.Equal(
            surveyId,
            surveyJson.RootElement.GetProperty("id").GetGuid());

        Assert.Equal(
            "Integration test survey",
            surveyJson.RootElement.GetProperty("title").GetString());

        JsonElement questions = surveyJson.RootElement.GetProperty("questions");

        Assert.Single(questions.EnumerateArray());

        JsonElement question = questions[0];

        Assert.Equal(
            "Do you like integration tests?",
            question.GetProperty("title").GetString());

        Assert.Equal(
            "single",
            question.GetProperty("type").GetString());

        Assert.Equal(
            2,
            question.GetProperty("options").GetArrayLength());
    }
}
