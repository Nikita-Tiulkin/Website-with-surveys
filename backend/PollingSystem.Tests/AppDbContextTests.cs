
using Microsoft.EntityFrameworkCore;
using PollingSystem.Data;
using PollingSystem.Data.Entities;

namespace PollingSystem.Tests;

public class AppDbContextTests
{
    private static AppDbContext CreateContext()
    {
        DbContextOptions<AppDbContext> options =
            new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

        return new AppDbContext(options);
    }

    [Fact]
    public void SaveChanges_NewSurvey_SetsCreatedAtAndUpdatedAt()
    {
        using AppDbContext context = CreateContext();

        Survey survey = new()
        {
            AuthorId = Guid.NewGuid(),
            Title = "Test survey",
            CreatedAt = default,
            UpdatedAt = default
        };

        context.Surveys.Add(survey);
        context.SaveChanges();

        Assert.NotEqual(default, survey.CreatedAt);
        Assert.Equal(survey.CreatedAt, survey.UpdatedAt);
    }

    [Fact]
    public void SaveChanges_NewSurveyWithCreatedAt_UsesCreatedAtForUpdatedAt()
    {
        using AppDbContext context = CreateContext();

        DateTime createdAt = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

        Survey survey = new()
        {
            AuthorId = Guid.NewGuid(),
            Title = "Test survey",
            CreatedAt = createdAt,
            UpdatedAt = default
        };

        context.Surveys.Add(survey);
        context.SaveChanges();

        Assert.Equal(createdAt, survey.CreatedAt);
        Assert.Equal(createdAt, survey.UpdatedAt);
    }

    [Fact]
    public void SaveChanges_ModifiedSurvey_UpdatesUpdatedAt()
    {
        using AppDbContext context = CreateContext();

        Survey survey = new()
        {
            AuthorId = Guid.NewGuid(),
            Title = "Original title"
        };

        context.Surveys.Add(survey);
        context.SaveChanges();

        DateTime previousUpdatedAt = survey.UpdatedAt;

        survey.Title = "Updated title";

        context.SaveChanges();

        Assert.True(survey.UpdatedAt >= previousUpdatedAt);
        Assert.Equal("Updated title", survey.Title);
    }

    [Fact]
    public void SaveChanges_ModifiedUser_DoesNotChangeSurveyTimestamps()
    {
        using AppDbContext context = CreateContext();

        Survey survey = new()
        {
            AuthorId = Guid.NewGuid(),
            Title = "Test survey"
        };

        context.Surveys.Add(survey);
        context.SaveChanges();

        DateTime createdAt = survey.CreatedAt;
        DateTime updatedAt = survey.UpdatedAt;

        User user = new()
        {
            Login = "testuser",
            Email = "test@example.com",
            NormalizedEmail = "TEST@EXAMPLE.COM",
            PasswordHash = "test-password-hash"
        };

        context.Users.Add(user);
        context.SaveChanges();

        Assert.Equal(createdAt, survey.CreatedAt);
        Assert.Equal(updatedAt, survey.UpdatedAt);
    }

    [Fact]
    public async Task SaveChangesAsync_NewSurvey_SetsTimestamps()
    {
        await using AppDbContext context = CreateContext();

        Survey survey = new()
        {
            AuthorId = Guid.NewGuid(),
            Title = "Async survey",
            CreatedAt = default,
            UpdatedAt = default
        };

        context.Surveys.Add(survey);
        await context.SaveChangesAsync();

        Assert.NotEqual(default, survey.CreatedAt);
        Assert.Equal(survey.CreatedAt, survey.UpdatedAt);
    }
}
