
using Microsoft.EntityFrameworkCore;
using PollingSystem.Data;
using PollingSystem.Data.DTOs;
using PollingSystem.Data.Entities;
using PollingSystem.Data.Enums;
using PollingSystem.Data.Repositories;

namespace PollingSystem.Tests;

public class SurveyRepositoryTests
{
    private static AppDbContext CreateContext()
    {
        DbContextOptions<AppDbContext> options =
            new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

        return new AppDbContext(options);
    }

    private static Survey CreateSurvey(
        Guid authorId,
        SurveyStatus status,
        DateTime createdAt)
    {
        return new Survey
        {
            AuthorId = authorId,
            Title = "Test survey",
            Description = "Description",
            Status = status,
            CreatedAt = createdAt,
            Questions = new List<Question>
            {
                new()
                {
                    Title = "Question",
                    Type = Enum.GetValues<QuestionType>()[0],
                    IsRequired = true,
                    Position = 0,
                    Options = new List<QuestionOption>
                    {
                        new()
                        {
                            Text = "Option 1",
                            Position = 0
                        },
                        new()
                        {
                            Text = "Option 2",
                            Position = 1
                        }
                    }
                }
            }
        };
    }

    [Fact]
    public async Task AddAsync_NullDto_ThrowsArgumentNullException()
    {
        await using AppDbContext context = CreateContext();
        SurveyRepository repository = new(context);

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => repository.AddAsync(null!));
    }

    [Fact]
    public async Task AddAsync_ValidDto_CreatesSurveyWithTrimmedValues()
    {
        await using AppDbContext context = CreateContext();
        SurveyRepository repository = new(context);

        CreateSurveyDto dto = new()
        {
            AuthorId = Guid.NewGuid(),
            Title = "  Survey title  ",
            Description = "Description",
            Questions = new List<CreateQuestionDto>
            {
                new()
                {
                    Title = "  Question title  ",
                    Type = Enum.GetValues<QuestionType>()[0],
                    IsRequired = true,
                    Options = new List<CreateQuestionOptionDto>
                    {
                        new() { Text = "  First option  " },
                        new() { Text = "  Second option  " }
                    }
                }
            }
        };

        Survey result = await repository.AddAsync(dto);

        Assert.Equal("Survey title", result.Title);
        Assert.Equal(SurveyStatus.Active, result.Status);

        Question createdQuestion = Assert.Single(result.Questions);
        List<QuestionOption> createdOptions = createdQuestion.Options
            .OrderBy(option => option.Position)
            .ToList();

        Assert.Equal("Question title", createdQuestion.Title);
        Assert.Equal("First option", createdOptions[0].Text);
        Assert.Equal("Second option", createdOptions[1].Text);
        Assert.Equal(0, createdQuestion.Position);
        Assert.Equal(0, createdOptions[0].Position);
        Assert.Equal(1, createdOptions[1].Position);
        Assert.Equal(1, await context.Surveys.CountAsync());
    }

    [Fact]
    public async Task GetByIdAsync_ExistingSurvey_ReturnsSurveyWithQuestionsAndOptions()
    {
        await using AppDbContext context = CreateContext();

        Survey survey = CreateSurvey(
            Guid.NewGuid(),
            SurveyStatus.Active,
            DateTime.UtcNow);

        context.Surveys.Add(survey);
        await context.SaveChangesAsync();

        SurveyRepository repository = new(context);

        Survey? result = await repository.GetByIdAsync(survey.Id);

        Assert.NotNull(result);
        Assert.Equal(survey.Id, result.Id);

        Question question = Assert.Single(result.Questions);

        Assert.Equal(2, question.Options.Count);
    }

    [Fact]
    public async Task GetByIdAsync_NonExistingSurvey_ReturnsNull()
    {
        await using AppDbContext context = CreateContext();
        SurveyRepository repository = new(context);

        Survey? result = await repository.GetByIdAsync(Guid.NewGuid());

        Assert.Null(result);
    }

    [Fact]
    public async Task GetAllAsync_ExcludesDraftSurveys()
    {
        await using AppDbContext context = CreateContext();

        Survey draft = CreateSurvey(
            Guid.NewGuid(),
            SurveyStatus.Draft,
            DateTime.UtcNow.AddDays(-2));

        Survey active = CreateSurvey(
            Guid.NewGuid(),
            SurveyStatus.Active,
            DateTime.UtcNow.AddDays(-1));

        Survey closed = CreateSurvey(
            Guid.NewGuid(),
            SurveyStatus.Closed,
            DateTime.UtcNow);

        context.Surveys.AddRange(draft, active, closed);
        await context.SaveChangesAsync();

        SurveyRepository repository = new(context);

        List<Survey> result = await repository.GetAllAsync();

        Assert.Equal(2, result.Count);
        Assert.DoesNotContain(result, survey => survey.Status == SurveyStatus.Draft);
    }

    [Fact]
    public async Task GetAllAsync_ReturnsSurveysOrderedByCreationDateDescending()
    {
        await using AppDbContext context = CreateContext();

        Survey older = CreateSurvey(
            Guid.NewGuid(),
            SurveyStatus.Active,
            DateTime.UtcNow.AddDays(-2));

        Survey newer = CreateSurvey(
            Guid.NewGuid(),
            SurveyStatus.Active,
            DateTime.UtcNow);

        context.Surveys.AddRange(older, newer);
        await context.SaveChangesAsync();

        SurveyRepository repository = new(context);

        List<Survey> result = await repository.GetAllAsync();

        Assert.Equal(2, result.Count);
        Assert.Equal(newer.Id, result[0].Id);
        Assert.Equal(older.Id, result[1].Id);
    }

    [Fact]
    public async Task GetByAuthorIdAsync_ReturnsOnlyAuthorSurveys()
    {
        await using AppDbContext context = CreateContext();

        Guid authorId = Guid.NewGuid();

        Survey first = CreateSurvey(
            authorId,
            SurveyStatus.Active,
            DateTime.UtcNow.AddDays(-1));

        Survey second = CreateSurvey(
            authorId,
            SurveyStatus.Draft,
            DateTime.UtcNow);

        Survey anotherAuthor = CreateSurvey(
            Guid.NewGuid(),
            SurveyStatus.Active,
            DateTime.UtcNow.AddDays(1));

        context.Surveys.AddRange(first, second, anotherAuthor);
        await context.SaveChangesAsync();

        SurveyRepository repository = new(context);

        List<Survey> result = await repository.GetByAuthorIdAsync(authorId);

        Assert.Equal(2, result.Count);
        Assert.All(result, survey => Assert.Equal(authorId, survey.AuthorId));
        Assert.Equal(second.Id, result[0].Id);
        Assert.Equal(first.Id, result[1].Id);
    }

    [Fact]
    public async Task AddResponseAsync_NullResponse_ThrowsArgumentNullException()
    {
        await using AppDbContext context = CreateContext();
        SurveyRepository repository = new(context);

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => repository.AddResponseAsync(null!));
    }

    [Fact]
    public async Task AddResponseAsync_ValidResponse_SavesResponse()
    {
        await using AppDbContext context = CreateContext();
        SurveyRepository repository = new(context);

        SurveyResponse response = new()
        {
            SurveyId = Guid.NewGuid(),
            UserId = Guid.NewGuid()
        };

        await repository.AddResponseAsync(response);

        SurveyResponse? savedResponse =
            await context.SurveyResponses.SingleOrDefaultAsync();

        Assert.NotNull(savedResponse);
        Assert.Equal(response.Id, savedResponse.Id);
    }

    [Fact]
    public async Task GetStatsAsync_NonExistingSurvey_ReturnsNull()
    {
        await using AppDbContext context = CreateContext();
        SurveyRepository repository = new(context);

        SurveyStatsDto? result =
            await repository.GetStatsAsync(Guid.NewGuid());

        Assert.Null(result);
    }

    [Fact]
    public async Task GetStatsAsync_SurveyWithoutVotes_ReturnsZeroCountsAndPercents()
    {
        await using AppDbContext context = CreateContext();

        Survey survey = CreateSurvey(
            Guid.NewGuid(),
            SurveyStatus.Active,
            DateTime.UtcNow);

        context.Surveys.Add(survey);
        await context.SaveChangesAsync();

        SurveyRepository repository = new(context);

        SurveyStatsDto? result = await repository.GetStatsAsync(survey.Id);

        Assert.NotNull(result);

        QuestionStatsDto questionStats = Assert.Single(result.Questions);

        Assert.Equal(2, questionStats.Options.Count);

        Assert.All(
            questionStats.Options,
            option =>
            {
                Assert.Equal(0, option.Count);
                Assert.Equal(0, option.Percent);
            });
    }

    [Fact]
    public async Task GetStatsAsync_WithVotes_CalculatesOptionStatistics()
    {
        await using AppDbContext context = CreateContext();

        Survey survey = CreateSurvey(
            Guid.NewGuid(),
            SurveyStatus.Active,
            DateTime.UtcNow);

        Question question = survey.Questions.Single();

        QuestionOption selectedOption = question.Options
            .OrderBy(option => option.Position)
            .First();

        SurveyResponse firstResponse = new()
        {
            SurveyId = survey.Id,
            UserId = Guid.NewGuid()
        };

        SurveyResponse secondResponse = new()
        {
            SurveyId = survey.Id,
            UserId = Guid.NewGuid()
        };

        Answer answer = new()
        {
            ResponseId = firstResponse.Id,
            QuestionId = question.Id
        };

        AnswerSelectedOption selectedAnswer = new()
        {
            AnswerId = answer.Id,
            OptionId = selectedOption.Id
        };

        context.Surveys.Add(survey);
        context.SurveyResponses.AddRange(firstResponse, secondResponse);
        context.Answers.Add(answer);
        context.AnswerSelectedOptions.Add(selectedAnswer);

        await context.SaveChangesAsync();

        SurveyRepository repository = new(context);

        SurveyStatsDto? result = await repository.GetStatsAsync(survey.Id);

        Assert.NotNull(result);

        QuestionStatsDto questionStats = Assert.Single(result.Questions);

        OptionStatsDto firstOption = questionStats.Options
            .Single(option => option.Id == selectedOption.Id);

        Assert.Equal(1, firstOption.Count);
        Assert.Equal(50, firstOption.Percent);
    }

    [Fact]
    public async Task HasUserVotedAsync_UserHasVoted_ReturnsTrue()
    {
        await using AppDbContext context = CreateContext();

        Guid surveyId = Guid.NewGuid();
        Guid userId = Guid.NewGuid();

        context.SurveyResponses.Add(new SurveyResponse
        {
            SurveyId = surveyId,
            UserId = userId
        });

        await context.SaveChangesAsync();

        SurveyRepository repository = new(context);

        bool result = await repository.HasUserVotedAsync(surveyId, userId);

        Assert.True(result);
    }

    [Fact]
    public async Task HasUserVotedAsync_UserHasNotVoted_ReturnsFalse()
    {
        await using AppDbContext context = CreateContext();
        SurveyRepository repository = new(context);

        bool result = await repository.HasUserVotedAsync(
            Guid.NewGuid(),
            Guid.NewGuid());

        Assert.False(result);
    }
}
