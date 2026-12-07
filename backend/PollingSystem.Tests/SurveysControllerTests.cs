
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;
using PollingSystem.Api.Controllers;
using PollingSystem.Api.Models;
using PollingSystem.Api.Services.Interfaces;
using PollingSystem.Data.DTOs;
using PollingSystem.Data.Entities;

namespace PollingSystem.Tests;

public class SurveysControllerTests
{
    private readonly Mock<ISurveyService> _surveyService = new();

    private SurveysController CreateController(string? userId = null)
    {
        SurveysController controller = new(_surveyService.Object);

        ClaimsIdentity identity = userId is null
            ? new ClaimsIdentity()
            : new ClaimsIdentity(
                new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, userId)
                },
                "Test");

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(identity)
            }
        };

        return controller;
    }

    [Fact]
    public async Task GetAll_ReturnsOkWithSurveys()
    {
        List<SurveyDto> surveys = new()
        {
            new SurveyDto { Id = Guid.NewGuid(), Title = "Survey 1" },
            new SurveyDto { Id = Guid.NewGuid(), Title = "Survey 2" }
        };

        _surveyService
            .Setup(service => service.GetAllAsync(null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(surveys);

        SurveysController controller = CreateController();

        IActionResult result = await controller.GetAll();

        OkObjectResult okResult = Assert.IsType<OkObjectResult>(result);
        Assert.Same(surveys, okResult.Value);

        _surveyService.Verify(
            service => service.GetAllAsync(null, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task GetAll_MineTrueWithValidUser_ReturnsUserSurveys()
    {
        Guid userId = Guid.NewGuid();

        List<SurveyDto> surveys = new()
        {
            new SurveyDto { Id = Guid.NewGuid(), Title = "My survey" }
        };

        _surveyService
            .Setup(service => service.GetAllAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(surveys);

        SurveysController controller = CreateController(userId.ToString());

        IActionResult result = await controller.GetAll(mine: true);

        OkObjectResult okResult = Assert.IsType<OkObjectResult>(result);
        Assert.Same(surveys, okResult.Value);

        _surveyService.Verify(
            service => service.GetAllAsync(userId, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task GetAll_MineTrueWithoutUserId_ReturnsUnauthorized()
    {
        SurveysController controller = CreateController();

        IActionResult result = await controller.GetAll(mine: true);

        Assert.IsType<UnauthorizedObjectResult>(result);

        _surveyService.Verify(
            service => service.GetAllAsync(
                It.IsAny<Guid?>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task GetById_WithoutValidUserId_ReturnsUnauthorized()
    {
        SurveysController controller = CreateController();

        IActionResult result = await controller.GetById(
            Guid.NewGuid(),
            CancellationToken.None);

        Assert.IsType<UnauthorizedObjectResult>(result);

        _surveyService.Verify(
            service => service.GetByIdAsync(
                It.IsAny<Guid>(),
                It.IsAny<Guid>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task GetById_SurveyNotFound_ReturnsNotFound()
    {
        Guid surveyId = Guid.NewGuid();
        Guid userId = Guid.NewGuid();

        _surveyService
            .Setup(service => service.GetByIdAsync(
                surveyId,
                userId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((SurveyDto?)null);

        SurveysController controller = CreateController(userId.ToString());

        IActionResult result = await controller.GetById(
            surveyId,
            CancellationToken.None);

        Assert.IsType<NotFoundObjectResult>(result);
    }

    [Fact]
    public async Task GetById_SurveyExists_ReturnsOk()
    {
        Guid surveyId = Guid.NewGuid();
        Guid userId = Guid.NewGuid();

        SurveyDto survey = new()
        {
            Id = surveyId,
            Title = "Test survey"
        };

        _surveyService
            .Setup(service => service.GetByIdAsync(
                surveyId,
                userId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(survey);

        SurveysController controller = CreateController(userId.ToString());

        IActionResult result = await controller.GetById(
            surveyId,
            CancellationToken.None);

        OkObjectResult okResult = Assert.IsType<OkObjectResult>(result);
        Assert.Same(survey, okResult.Value);
    }

    [Fact]
    public async Task Create_WithoutValidUserId_ReturnsUnauthorized()
    {
        SurveysController controller = CreateController();

        IActionResult result = await controller.Create(
            new CreateSurveyRequest(),
            CancellationToken.None);

        Assert.IsType<UnauthorizedObjectResult>(result);

        _surveyService.Verify(
            service => service.CreateAsync(
                It.IsAny<Guid>(),
                It.IsAny<CreateSurveyRequest>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Create_ValidRequest_ReturnsCreatedAtAction()
    {
        Guid userId = Guid.NewGuid();

        SurveyDto survey = new()
        {
            Id = Guid.NewGuid(),
            Title = "New survey"
        };

        CreateSurveyRequest request = new()
        {
            Title = "New survey"
        };

        _surveyService
            .Setup(service => service.CreateAsync(
                userId,
                request,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(survey);

        SurveysController controller = CreateController(userId.ToString());

        IActionResult result = await controller.Create(
            request,
            CancellationToken.None);

        CreatedAtActionResult createdResult =
            Assert.IsType<CreatedAtActionResult>(result);

        Assert.Equal(nameof(SurveysController.GetById), createdResult.ActionName);
        Assert.Equal(survey.Id, createdResult.RouteValues!["id"]);
        Assert.Same(survey, createdResult.Value);
    }

    [Fact]
    public async Task Create_InvalidOperationException_ReturnsBadRequest()
    {
        Guid userId = Guid.NewGuid();

        CreateSurveyRequest request = new()
        {
            Title = "Invalid survey"
        };

        _surveyService
            .Setup(service => service.CreateAsync(
                userId,
                request,
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Invalid survey"));

        SurveysController controller = CreateController(userId.ToString());

        IActionResult result = await controller.Create(
            request,
            CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task Vote_WithoutValidUserId_ReturnsUnauthorized()
    {
        SurveysController controller = CreateController();

        IActionResult result = await controller.Vote(
            Guid.NewGuid(),
            new SubmitVoteDto(),
            CancellationToken.None);

        Assert.IsType<UnauthorizedObjectResult>(result);

        _surveyService.Verify(
            service => service.VoteAsync(
                It.IsAny<Guid>(),
                It.IsAny<Guid>(),
                It.IsAny<SubmitVoteDto>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Vote_ValidRequest_ReturnsOk()
    {
        Guid surveyId = Guid.NewGuid();
        Guid userId = Guid.NewGuid();
        Guid responseId = Guid.NewGuid();

        SurveyResponse response = new()
        {
            Id = responseId
        };

        SubmitVoteDto request = new();

        _surveyService
            .Setup(service => service.VoteAsync(
                surveyId,
                userId,
                request,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(response);

        SurveysController controller = CreateController(userId.ToString());

        IActionResult result = await controller.Vote(
            surveyId,
            request,
            CancellationToken.None);

        OkObjectResult okResult = Assert.IsType<OkObjectResult>(result);

        Assert.NotNull(okResult.Value);
        Assert.Equal(
            responseId,
            okResult.Value.GetType().GetProperty("responseId")!.GetValue(okResult.Value));
    }

    [Fact]
    public async Task Vote_SurveyNotFound_ReturnsNotFound()
    {
        Guid surveyId = Guid.NewGuid();
        Guid userId = Guid.NewGuid();

        _surveyService
            .Setup(service => service.VoteAsync(
                surveyId,
                userId,
                It.IsAny<SubmitVoteDto>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new KeyNotFoundException("Survey not found"));

        SurveysController controller = CreateController(userId.ToString());

        IActionResult result = await controller.Vote(
            surveyId,
            new SubmitVoteDto(),
            CancellationToken.None);

        Assert.IsType<NotFoundObjectResult>(result);
    }

    [Fact]
    public async Task Vote_InvalidOperationException_ReturnsBadRequest()
    {
        Guid surveyId = Guid.NewGuid();
        Guid userId = Guid.NewGuid();

        _surveyService
            .Setup(service => service.VoteAsync(
                surveyId,
                userId,
                It.IsAny<SubmitVoteDto>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Voting is not allowed"));

        SurveysController controller = CreateController(userId.ToString());

        IActionResult result = await controller.Vote(
            surveyId,
            new SubmitVoteDto(),
            CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task Vote_DbUpdateException_ReturnsConflict()
    {
        Guid surveyId = Guid.NewGuid();
        Guid userId = Guid.NewGuid();

        _surveyService
            .Setup(service => service.VoteAsync(
                surveyId,
                userId,
                It.IsAny<SubmitVoteDto>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DbUpdateException());

        SurveysController controller = CreateController(userId.ToString());

        IActionResult result = await controller.Vote(
            surveyId,
            new SubmitVoteDto(),
            CancellationToken.None);

        Assert.IsType<ConflictObjectResult>(result);
    }

    [Fact]
    public async Task GetStats_StatsNotFound_ReturnsNotFound()
    {
        Guid surveyId = Guid.NewGuid();

        _surveyService
            .Setup(service => service.GetStatsAsync(
                surveyId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((SurveyStatsDto?)null);

        SurveysController controller = CreateController();

        IActionResult result = await controller.GetStats(
            surveyId,
            CancellationToken.None);

        Assert.IsType<NotFoundObjectResult>(result);
    }

    [Fact]
    public async Task GetStats_StatsExist_ReturnsOk()
    {
        Guid surveyId = Guid.NewGuid();

        SurveyStatsDto stats = new()
        {
            TotalVotes = 10
        };

        _surveyService
            .Setup(service => service.GetStatsAsync(
                surveyId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(stats);

        SurveysController controller = CreateController();

        IActionResult result = await controller.GetStats(
            surveyId,
            CancellationToken.None);

        OkObjectResult okResult = Assert.IsType<OkObjectResult>(result);
        Assert.Same(stats, okResult.Value);
    }
}
