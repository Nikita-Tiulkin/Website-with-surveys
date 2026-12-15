
using Microsoft.EntityFrameworkCore;
using PollingSystem.Data;
using PollingSystem.Data.Entities;
using Testcontainers.PostgreSql;
using Xunit;

namespace PollingSystem.Tests;

public sealed class PostgreSqlIntegrationTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres =
        new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .WithDatabase("polling_test")
            .WithUsername("polling_test")
            .WithPassword("polling_test")
            .Build();

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();

        DbContextOptions<AppDbContext> options = CreateOptions();

        await using AppDbContext context = new(options);

        await context.Database.MigrateAsync();
    }

    public async Task DisposeAsync()
    {
        await _postgres.DisposeAsync();
    }

    [Fact]
    public async Task SaveUserAndSurvey_ShouldPersistDataInPostgreSql()
    {
        Guid userId = Guid.NewGuid();
        Guid surveyId = Guid.NewGuid();

        DbContextOptions<AppDbContext> options = CreateOptions();

        await using (AppDbContext context = new(options))
        {
            User user = new()
            {
                Id = userId,
                Login = "integration_user",
                Email = "integration@example.com",
                NormalizedEmail = "INTEGRATION@EXAMPLE.COM",
                PasswordHash = "test_password_hash"
            };

            Survey survey = new()
            {
                Id = surveyId,
                AuthorId = userId,
                Title = "Integration test survey",
                Description = "Testing PostgreSQL persistence"
            };

            context.Users.Add(user);
            context.Surveys.Add(survey);

            await context.SaveChangesAsync();
        }

        await using (AppDbContext context = new(options))
        {
            Survey? savedSurvey = await context.Surveys
                .AsNoTracking()
                .Include(survey => survey.Author)
                .FirstOrDefaultAsync(survey => survey.Id == surveyId);

            Assert.NotNull(savedSurvey);
            Assert.Equal("Integration test survey", savedSurvey.Title);
            Assert.Equal(userId, savedSurvey.AuthorId);
            Assert.NotNull(savedSurvey.Author);
            Assert.Equal("integration_user", savedSurvey.Author.Login);
        }
    }

    private DbContextOptions<AppDbContext> CreateOptions()
    {
        return new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options;
    }
}
