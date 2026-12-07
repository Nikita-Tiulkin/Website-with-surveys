
using Moq;
using PollingSystem.Api.Models;
using PollingSystem.Api.Services;
using PollingSystem.Data.DTOs;
using PollingSystem.Data.Entities;
using PollingSystem.Data.Enums;
using PollingSystem.Data.Repositories;
using PollingSystem.Messaging;
using PollingSystem.Messaging.Events;
using PollingSystem.Messaging.Queues;

namespace PollingSystem.Tests;

public class SurveyServiceTests
{
    private readonly Mock<ISurveyRepository> _surveyRepository = new();
    private readonly Mock<IEventPublisher> _eventPublisher = new();

    private SurveyService CreateService()
    {
        return new SurveyService(
            _surveyRepository.Object,
            _eventPublisher.Object);
    }

    private void SetupPublisher()
    {
        _eventPublisher
            .Setup(publisher => publisher.PublishAsync(
                QueueNames.SurveyEvents,
                It.IsAny<SurveyEvent>(),
                It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
    }

    private void SetupVote(Survey survey, Guid userId, bool alreadyVoted = false)
    {
        _surveyRepository
            .Setup(repository => repository.GetByIdAsync(
                survey.Id,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(survey);

        _surveyRepository
            .Setup(repository => repository.HasUserVotedAsync(
                survey.Id,
                userId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(alreadyVoted);
    }

    private static Survey CreateSurvey(
        SurveyStatus status = SurveyStatus.Active,
        DateTime? endsAt = null,
        params Question[] questions)
    {
        return new Survey
        {
            Id = Guid.NewGuid(),
            AuthorId = Guid.NewGuid(),
            Title = "Test survey",
            Description = "Test description",
            Status = status,
            EndsAt = endsAt,
            Questions = questions.ToList()
        };
    }

    private static Question CreateOptionQuestion(
        QuestionType type = QuestionType.SingleChoice,
        bool isRequired = true,
        params Guid[] optionIds)
    {
        return new Question
        {
            Id = Guid.NewGuid(),
            Title = "Test question",
            Type = type,
            IsRequired = isRequired,
            Position = 0,
            Options = optionIds.Select((id, index) => new QuestionOption
            {
                Id = id,
                Text = $"Option {index + 1}",
                Position = index
            }).ToList()
        };
    }

    private static Question CreateTextQuestion(bool isRequired = true)
    {
        return new Question
        {
            Id = Guid.NewGuid(),
            Title = "Text question",
            Type = QuestionType.Text,
            IsRequired = isRequired,
            Position = 0,
            Options = new List<QuestionOption>()
        };
    }

    private async Task AssertVoteRejected(
        Survey survey,
        Guid userId,
        SubmitVoteDto request)
    {
        SetupVote(survey, userId);

        SurveyService service = CreateService();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.VoteAsync(survey.Id, userId, request));

        _surveyRepository.Verify(
            repository => repository.AddResponseAsync(
                It.IsAny<SurveyResponse>(),
                It.IsAny<CancellationToken>()),
            Times.Never);

        _eventPublisher.Verify(
            publisher => publisher.PublishAsync(
                It.IsAny<string>(),
                It.IsAny<SurveyEvent>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task GetAllAsync_WithoutAuthorId_ReturnsAllSurveys()
    {
        List<Survey> surveys = new()
        {
            CreateSurvey(),
            CreateSurvey()
        };

        _surveyRepository
            .Setup(repository => repository.GetAllAsync(
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(surveys);

        SurveyService service = CreateService();

        List<SurveyDto> result = await service.GetAllAsync(null);

        Assert.Equal(2, result.Count);

        _surveyRepository.Verify(
            repository => repository.GetAllAsync(
                It.IsAny<CancellationToken>()),
            Times.Once);

        _surveyRepository.Verify(
            repository => repository.GetByAuthorIdAsync(
                It.IsAny<Guid>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task GetAllAsync_WithAuthorId_ReturnsAuthorSurveys()
    {
        Guid authorId = Guid.NewGuid();

        List<Survey> surveys = new()
        {
            new()
            {
                Id = Guid.NewGuid(),
                AuthorId = authorId,
                Title = "Author survey",
                Status = SurveyStatus.Active,
                Questions = new List<Question>()
            }
        };

        _surveyRepository
            .Setup(repository => repository.GetByAuthorIdAsync(
                authorId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(surveys);

        SurveyService service = CreateService();

        List<SurveyDto> result = await service.GetAllAsync(authorId);

        Assert.Single(result);
        Assert.Equal("Author survey", result[0].Title);
        Assert.Equal(authorId, result[0].CreatorId);

        _surveyRepository.Verify(
            repository => repository.GetByAuthorIdAsync(
                authorId,
                It.IsAny<CancellationToken>()),
            Times.Once);

        _surveyRepository.Verify(
            repository => repository.GetAllAsync(
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task GetByIdAsync_SurveyNotFound_ReturnsNull()
    {
        Guid surveyId = Guid.NewGuid();
        Guid userId = Guid.NewGuid();

        _surveyRepository
            .Setup(repository => repository.GetByIdAsync(
                surveyId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((Survey?)null);

        SurveyService service = CreateService();

        SurveyDto? result = await service.GetByIdAsync(surveyId, userId);

        Assert.Null(result);

        _surveyRepository.Verify(
            repository => repository.HasUserVotedAsync(
                It.IsAny<Guid>(),
                It.IsAny<Guid>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task GetByIdAsync_UserHasVoted_ReturnsHasVotedTrue()
    {
        Guid userId = Guid.NewGuid();
        Survey survey = CreateSurvey();

        _surveyRepository
            .Setup(repository => repository.GetByIdAsync(
                survey.Id,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(survey);

        _surveyRepository
            .Setup(repository => repository.HasUserVotedAsync(
                survey.Id,
                userId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        SurveyService service = CreateService();

        SurveyDto? result = await service.GetByIdAsync(survey.Id, userId);

        Assert.NotNull(result);
        Assert.True(result.HasVoted);
        Assert.Equal(survey.Id, result.Id);
    }

    [Fact]
    public async Task GetByIdAsync_UserHasNotVoted_ReturnsHasVotedFalse()
    {
        Guid userId = Guid.NewGuid();
        Survey survey = CreateSurvey();

        _surveyRepository
            .Setup(repository => repository.GetByIdAsync(
                survey.Id,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(survey);

        _surveyRepository
            .Setup(repository => repository.HasUserVotedAsync(
                survey.Id,
                userId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        SurveyService service = CreateService();

        SurveyDto? result = await service.GetByIdAsync(survey.Id, userId);

        Assert.NotNull(result);
        Assert.False(result.HasVoted);
    }

    [Fact]
    public async Task GetByIdAsync_MapsQuestionsAndOptionsInPositionOrder()
    {
        Guid userId = Guid.NewGuid();

        Question question = new()
        {
            Id = Guid.NewGuid(),
            Title = "Question",
            Type = QuestionType.SingleChoice,
            Position = 1,
            Options = new List<QuestionOption>
            {
                new()
                {
                    Id = Guid.NewGuid(),
                    Text = "Second",
                    Position = 1
                },
                new()
                {
                    Id = Guid.NewGuid(),
                    Text = "First",
                    Position = 0
                }
            }
        };

        Survey survey = CreateSurvey(
            questions: new[] { question, CreateTextQuestion() });

        _surveyRepository
            .Setup(repository => repository.GetByIdAsync(
                survey.Id,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(survey);

        _surveyRepository
            .Setup(repository => repository.HasUserVotedAsync(
                survey.Id,
                userId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        SurveyService service = CreateService();

        SurveyDto? result = await service.GetByIdAsync(survey.Id, userId);

        Assert.NotNull(result);
        Assert.Equal("text", result.Questions[0].Type);
        Assert.Equal("single", result.Questions[1].Type);
        Assert.Equal("First", result.Questions[1].Options[0].Text);
        Assert.Equal("Second", result.Questions[1].Options[1].Text);
    }

    [Fact]
    public async Task CreateAsync_ValidRequest_ReturnsCreatedSurvey()
    {
        Guid authorId = Guid.NewGuid();
        Guid surveyId = Guid.NewGuid();

        Guid questionId = Guid.NewGuid();
        Guid firstOptionId = Guid.NewGuid();
        Guid secondOptionId = Guid.NewGuid();

        Survey createdSurvey = CreateSurvey();

        createdSurvey.Id = surveyId;
        createdSurvey.AuthorId = authorId;
        createdSurvey.Title = "Favorite programming language";
        createdSurvey.Questions = new List<Question>
        {
            new()
            {
                Id = questionId,
                Title = "Which language do you prefer?",
                Type = QuestionType.SingleChoice,
                Position = 0,
                Options = new List<QuestionOption>
                {
                    new()
                    {
                        Id = firstOptionId,
                        Text = "C#",
                        Position = 0
                    },
                    new()
                    {
                        Id = secondOptionId,
                        Text = "Python",
                        Position = 1
                    }
                }
            }
        };

        _surveyRepository
            .Setup(repository => repository.AddAsync(
                It.IsAny<CreateSurveyDto>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(createdSurvey);

        SetupPublisher();

        CreateSurveyRequest request = new()
        {
            Title = "Favorite programming language",
            Questions = new List<CreateQuestionRequest>
            {
                new()
                {
                    Title = "Which language do you prefer?",
                    Type = "single",
                    Options = new List<CreateOptionRequest>
                    {
                        new() { Text = "C#" },
                        new() { Text = "Python" }
                    }
                }
            }
        };

        SurveyService service = CreateService();

        SurveyDto result = await service.CreateAsync(authorId, request);

        Assert.Equal(surveyId, result.Id);
        Assert.Equal("Favorite programming language", result.Title);
        Assert.Single(result.Questions);

        _surveyRepository.Verify(
            repository => repository.AddAsync(
                It.IsAny<CreateSurveyDto>(),
                It.IsAny<CancellationToken>()),
            Times.Once);

        _eventPublisher.Verify(
            publisher => publisher.PublishAsync(
                QueueNames.SurveyEvents,
                It.IsAny<SurveyEvent>(),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task CreateAsync_NullRequest_ThrowsArgumentNullException()
    {
        SurveyService service = CreateService();

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => service.CreateAsync(Guid.NewGuid(), null!));
    }

    [Fact]
    public async Task CreateAsync_NoQuestions_ThrowsInvalidOperationException()
    {
        CreateSurveyRequest request = new()
        {
            Title = "Test survey",
            Questions = new List<CreateQuestionRequest>()
        };

        SurveyService service = CreateService();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CreateAsync(Guid.NewGuid(), request));

        _surveyRepository.Verify(
            repository => repository.AddAsync(
                It.IsAny<CreateSurveyDto>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task CreateAsync_UnknownQuestionType_ThrowsInvalidOperationException()
    {
        CreateSurveyRequest request = new()
        {
            Title = "Test survey",
            Questions = new List<CreateQuestionRequest>
            {
                new()
                {
                    Title = "Test question",
                    Type = "unknown"
                }
            }
        };

        SurveyService service = CreateService();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CreateAsync(Guid.NewGuid(), request));

        _surveyRepository.Verify(
            repository => repository.AddAsync(
                It.IsAny<CreateSurveyDto>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task CreateAsync_ExpiredDate_ThrowsInvalidOperationException()
    {
        CreateSurveyRequest request = new()
        {
            Title = "Test survey",
            EndsAt = DateTime.UtcNow.AddMinutes(-1),
            Questions = new List<CreateQuestionRequest>
            {
                new()
                {
                    Title = "Question",
                    Type = "text"
                }
            }
        };

        SurveyService service = CreateService();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CreateAsync(Guid.NewGuid(), request));
    }

    [Fact]
    public async Task CreateAsync_OptionQuestionWithLessThanTwoOptions_ThrowsInvalidOperationException()
    {
        CreateSurveyRequest request = new()
        {
            Title = "Test survey",
            Questions = new List<CreateQuestionRequest>
            {
                new()
                {
                    Title = "Question",
                    Type = "single",
                    Options = new List<CreateOptionRequest>
                    {
                        new() { Text = "Only option" }
                    }
                }
            }
        };

        SurveyService service = CreateService();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CreateAsync(Guid.NewGuid(), request));
    }

    [Fact]
    public async Task CreateAsync_TextQuestionWithoutOptions_IsAccepted()
    {
        Guid authorId = Guid.NewGuid();

        Survey createdSurvey = CreateSurvey();

        createdSurvey.AuthorId = authorId;
        createdSurvey.Questions = new List<Question>
        {
            new()
            {
                Id = Guid.NewGuid(),
                Title = "Describe your experience",
                Type = QuestionType.Text,
                Position = 0,
                Options = new List<QuestionOption>()
            }
        };

        _surveyRepository
            .Setup(repository => repository.AddAsync(
                It.IsAny<CreateSurveyDto>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(createdSurvey);

        SetupPublisher();

        CreateSurveyRequest request = new()
        {
            Title = "Test survey",
            Questions = new List<CreateQuestionRequest>
            {
                new()
                {
                    Title = "Describe your experience",
                    Type = "text"
                }
            }
        };

        SurveyService service = CreateService();

        SurveyDto result = await service.CreateAsync(authorId, request);

        Assert.Single(result.Questions);
        Assert.Equal("text", result.Questions[0].Type);
    }

    [Fact]
    public async Task VoteAsync_ValidRequest_ReturnsCreatedResponse()
    {
        Guid userId = Guid.NewGuid();
        Guid optionId = Guid.NewGuid();

        Question question = CreateOptionQuestion(
            QuestionType.SingleChoice,
            true,
            optionId);

        Survey survey = CreateSurvey(questions: question);

        SetupVote(survey, userId);
        SetupPublisher();

        SubmitVoteDto request = new()
        {
            Answers = new List<SubmitAnswerDto>
            {
                new()
                {
                    QuestionId = question.Id,
                    SelectedOptionIds = new List<Guid> { optionId }
                }
            }
        };

        SurveyService service = CreateService();

        SurveyResponse result = await service.VoteAsync(
            survey.Id,
            userId,
            request);

        Assert.Equal(survey.Id, result.SurveyId);
        Assert.Equal(userId, result.UserId);
        Assert.Single(result.Answers);
        Assert.Single(result.Answers.First().SelectedOptions);
        Assert.Equal(
            optionId,
            result.Answers.First().SelectedOptions.First().OptionId);

        _surveyRepository.Verify(
            repository => repository.AddResponseAsync(
                It.IsAny<SurveyResponse>(),
                It.IsAny<CancellationToken>()),
            Times.Once);

        _eventPublisher.Verify(
            publisher => publisher.PublishAsync(
                QueueNames.SurveyEvents,
                It.IsAny<SurveyEvent>(),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task VoteAsync_NullRequest_ThrowsArgumentNullException()
    {
        SurveyService service = CreateService();

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => service.VoteAsync(
                Guid.NewGuid(),
                Guid.NewGuid(),
                null!));
    }

    [Fact]
    public async Task VoteAsync_SurveyNotFound_ThrowsKeyNotFoundException()
    {
        Guid surveyId = Guid.NewGuid();

        _surveyRepository
            .Setup(repository => repository.GetByIdAsync(
                surveyId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((Survey?)null);

        SurveyService service = CreateService();

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => service.VoteAsync(
                surveyId,
                Guid.NewGuid(),
                new SubmitVoteDto()));

        _surveyRepository.Verify(
            repository => repository.AddResponseAsync(
                It.IsAny<SurveyResponse>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task VoteAsync_ClosedSurvey_ThrowsInvalidOperationException()
    {
        Survey survey = CreateSurvey(SurveyStatus.Closed);

        await AssertVoteRejected(
            survey,
            Guid.NewGuid(),
            new SubmitVoteDto
            {
                Answers = new List<SubmitAnswerDto>
                {
                    new()
                    {
                        QuestionId = Guid.NewGuid()
                    }
                }
            });
    }

    [Fact]
    public async Task VoteAsync_ExpiredSurvey_ThrowsInvalidOperationException()
    {
        Guid optionId = Guid.NewGuid();
        Question question = CreateOptionQuestion(
            QuestionType.SingleChoice,
            true,
            optionId);

        Survey survey = CreateSurvey(
            SurveyStatus.Active,
            DateTime.UtcNow.AddMinutes(-1),
            question);

        await AssertVoteRejected(
            survey,
            Guid.NewGuid(),
            new SubmitVoteDto
            {
                Answers = new List<SubmitAnswerDto>
                {
                    new()
                    {
                        QuestionId = question.Id,
                        SelectedOptionIds = new List<Guid> { optionId }
                    }
                }
            });
    }

    [Fact]
    public async Task VoteAsync_UserAlreadyVoted_ThrowsInvalidOperationException()
    {
        Guid userId = Guid.NewGuid();
        Guid optionId = Guid.NewGuid();

        Question question = CreateOptionQuestion(
            QuestionType.SingleChoice,
            true,
            optionId);

        Survey survey = CreateSurvey(questions: question);

        SetupVote(survey, userId, true);

        SurveyService service = CreateService();

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.VoteAsync(
                survey.Id,
                userId,
                new SubmitVoteDto
                {
                    Answers = new List<SubmitAnswerDto>
                    {
                        new()
                        {
                            QuestionId = question.Id,
                            SelectedOptionIds = new List<Guid> { optionId }
                        }
                    }
                }));

        _surveyRepository.Verify(
            repository => repository.AddResponseAsync(
                It.IsAny<SurveyResponse>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task VoteAsync_NoAnswers_ThrowsInvalidOperationException()
    {
        Survey survey = CreateSurvey();
        await AssertVoteRejected(
            survey,
            Guid.NewGuid(),
            new SubmitVoteDto());
    }

    [Fact]
    public async Task VoteAsync_DuplicateQuestionAnswers_ThrowsInvalidOperationException()
    {
        Guid optionId = Guid.NewGuid();
        Question question = CreateOptionQuestion(
            QuestionType.SingleChoice,
            true,
            optionId);

        Survey survey = CreateSurvey(questions: question);

        await AssertVoteRejected(
            survey,
            Guid.NewGuid(),
            new SubmitVoteDto
            {
                Answers = new List<SubmitAnswerDto>
                {
                    new() { QuestionId = question.Id },
                    new() { QuestionId = question.Id }
                }
            });
    }

    [Fact]
    public async Task VoteAsync_UnknownQuestion_ThrowsInvalidOperationException()
    {
        Guid optionId = Guid.NewGuid();
        Question question = CreateOptionQuestion(
            QuestionType.SingleChoice,
            true,
            optionId);

        Survey survey = CreateSurvey(questions: question);

        await AssertVoteRejected(
            survey,
            Guid.NewGuid(),
            new SubmitVoteDto
            {
                Answers = new List<SubmitAnswerDto>
                {
                    new()
                    {
                        QuestionId = Guid.NewGuid(),
                        SelectedOptionIds = new List<Guid> { optionId }
                    }
                }
            });
    }

    [Fact]
    public async Task VoteAsync_MissingRequiredQuestion_ThrowsInvalidOperationException()
    {
        Question question = CreateOptionQuestion();
        Survey survey = CreateSurvey(questions: question);

        await AssertVoteRejected(
            survey,
            Guid.NewGuid(),
            new SubmitVoteDto
            {
                Answers = new List<SubmitAnswerDto>()
            });
    }

    [Fact]
    public async Task VoteAsync_DuplicateSelectedOptions_ThrowsInvalidOperationException()
    {
        Guid optionId = Guid.NewGuid();

        Question question = CreateOptionQuestion(
            QuestionType.MultipleChoice,
            true,
            optionId);

        Survey survey = CreateSurvey(questions: question);

        await AssertVoteRejected(
            survey,
            Guid.NewGuid(),
            new SubmitVoteDto
            {
                Answers = new List<SubmitAnswerDto>
                {
                    new()
                    {
                        QuestionId = question.Id,
                        SelectedOptionIds = new List<Guid>
                        {
                            optionId,
                            optionId
                        }
                    }
                }
            });
    }

    [Fact]
    public async Task VoteAsync_TextQuestionWithSelectedOptions_ThrowsInvalidOperationException()
    {
        Question question = CreateTextQuestion();
        Survey survey = CreateSurvey(questions: question);

        await AssertVoteRejected(
            survey,
            Guid.NewGuid(),
            new SubmitVoteDto
            {
                Answers = new List<SubmitAnswerDto>
                {
                    new()
                    {
                        QuestionId = question.Id,
                        SelectedOptionIds = new List<Guid> { Guid.NewGuid() },
                        TextValue = "Answer"
                    }
                }
            });
    }

    [Fact]
    public async Task VoteAsync_RequiredTextQuestionWithoutText_ThrowsInvalidOperationException()
    {
        Question question = CreateTextQuestion();
        Survey survey = CreateSurvey(questions: question);

        await AssertVoteRejected(
            survey,
            Guid.NewGuid(),
            new SubmitVoteDto
            {
                Answers = new List<SubmitAnswerDto>
                {
                    new()
                    {
                        QuestionId = question.Id,
                        TextValue = " "
                    }
                }
            });
    }

    [Fact]
    public async Task VoteAsync_OptionQuestionWithTextValue_ThrowsInvalidOperationException()
    {
        Guid optionId = Guid.NewGuid();

        Question question = CreateOptionQuestion(
            QuestionType.SingleChoice,
            true,
            optionId);

        Survey survey = CreateSurvey(questions: question);

        await AssertVoteRejected(
            survey,
            Guid.NewGuid(),
            new SubmitVoteDto
            {
                Answers = new List<SubmitAnswerDto>
                {
                    new()
                    {
                        QuestionId = question.Id,
                        SelectedOptionIds = new List<Guid> { optionId },
                        TextValue = "Unexpected text"
                    }
                }
            });
    }

    [Fact]
    public async Task VoteAsync_RequiredOptionQuestionWithoutSelection_ThrowsInvalidOperationException()
    {
        Guid optionId = Guid.NewGuid();

        Question question = CreateOptionQuestion(
            QuestionType.SingleChoice,
            true,
            optionId);

        Survey survey = CreateSurvey(questions: question);

        await AssertVoteRejected(
            survey,
            Guid.NewGuid(),
            new SubmitVoteDto
            {
                Answers = new List<SubmitAnswerDto>
                {
                    new()
                    {
                        QuestionId = question.Id
                    }
                }
            });
    }

    [Fact]
    public async Task VoteAsync_SingleChoiceWithMultipleOptions_ThrowsInvalidOperationException()
    {
        Guid firstOptionId = Guid.NewGuid();
        Guid secondOptionId = Guid.NewGuid();

        Question question = CreateOptionQuestion(
            QuestionType.SingleChoice,
            true,
            firstOptionId,
            secondOptionId);

        Survey survey = CreateSurvey(questions: question);

        await AssertVoteRejected(
            survey,
            Guid.NewGuid(),
            new SubmitVoteDto
            {
                Answers = new List<SubmitAnswerDto>
                {
                    new()
                    {
                        QuestionId = question.Id,
                        SelectedOptionIds = new List<Guid>
                        {
                            firstOptionId,
                            secondOptionId
                        }
                    }
                }
            });
    }

    [Fact]
    public async Task VoteAsync_OptionDoesNotBelongToQuestion_ThrowsInvalidOperationException()
    {
        Guid optionId = Guid.NewGuid();

        Question question = CreateOptionQuestion(
            QuestionType.SingleChoice,
            true,
            Guid.NewGuid());

        Survey survey = CreateSurvey(questions: question);

        await AssertVoteRejected(
            survey,
            Guid.NewGuid(),
            new SubmitVoteDto
            {
                Answers = new List<SubmitAnswerDto>
                {
                    new()
                    {
                        QuestionId = question.Id,
                        SelectedOptionIds = new List<Guid> { optionId }
                    }
                }
            });
    }

    [Fact]
    public async Task VoteAsync_ValidTextAnswer_SavesTrimmedText()
    {
        Guid userId = Guid.NewGuid();

        Question question = CreateTextQuestion();
        Survey survey = CreateSurvey(questions: question);

        SetupVote(survey, userId);
        SetupPublisher();

        SubmitVoteDto request = new()
        {
            Answers = new List<SubmitAnswerDto>
            {
                new()
                {
                    QuestionId = question.Id,
                    TextValue = "  My answer  "
                }
            }
        };

        SurveyService service = CreateService();

        SurveyResponse result = await service.VoteAsync(
            survey.Id,
            userId,
            request);

        Assert.Equal("My answer", result.Answers.Single().TextValue);
    }

    [Fact]
    public async Task VoteAsync_OptionalQuestionWithoutAnswer_IsAccepted()
    {
        Guid userId = Guid.NewGuid();
        Guid optionId = Guid.NewGuid();

        Question requiredQuestion = CreateOptionQuestion(
            QuestionType.SingleChoice,
            true,
            optionId);

        Question optionalQuestion = CreateTextQuestion(false);

        Survey survey = CreateSurvey(
            questions: new[] { requiredQuestion, optionalQuestion });

        SetupVote(survey, userId);
        SetupPublisher();

        SubmitVoteDto request = new()
        {
            Answers = new List<SubmitAnswerDto>
            {
                new()
                {
                    QuestionId = requiredQuestion.Id,
                    SelectedOptionIds = new List<Guid> { optionId }
                }
            }
        };

        SurveyService service = CreateService();

        SurveyResponse result = await service.VoteAsync(
            survey.Id,
            userId,
            request);

        Assert.Single(result.Answers);
    }

    [Fact]
    public async Task VoteAsync_ValidMultipleChoiceAnswer_IsAccepted()
    {
        Guid userId = Guid.NewGuid();
        Guid firstOptionId = Guid.NewGuid();
        Guid secondOptionId = Guid.NewGuid();

        Question question = CreateOptionQuestion(
            QuestionType.MultipleChoice,
            true,
            firstOptionId,
            secondOptionId);

        Survey survey = CreateSurvey(questions: question);

        SetupVote(survey, userId);
        SetupPublisher();

        SubmitVoteDto request = new()
        {
            Answers = new List<SubmitAnswerDto>
            {
                new()
                {
                    QuestionId = question.Id,
                    SelectedOptionIds = new List<Guid>
                    {
                        firstOptionId,
                        secondOptionId
                    }
                }
            }
        };

        SurveyService service = CreateService();

        SurveyResponse result = await service.VoteAsync(
            survey.Id,
            userId,
            request);

        Assert.Equal(2, result.Answers.Single().SelectedOptions.Count);
    }

    [Fact]
    public async Task GetStatsAsync_ReturnsRepositoryResult()
    {
        Guid surveyId = Guid.NewGuid();

        _surveyRepository
            .Setup(repository => repository.GetStatsAsync(
                surveyId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((SurveyStatsDto?)null);

        SurveyService service = CreateService();

        SurveyStatsDto? result = await service.GetStatsAsync(surveyId);

        Assert.Null(result);

        _surveyRepository.Verify(
            repository => repository.GetStatsAsync(
                surveyId,
                It.IsAny<CancellationToken>()),
            Times.Once);
    }
}
