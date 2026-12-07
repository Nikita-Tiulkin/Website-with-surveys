
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using PollingSystem.Api.Controllers;
using PollingSystem.Api.Models;
using PollingSystem.Data.DTOs;
using PollingSystem.Api.Services.Interfaces;

namespace PollingSystem.Tests;

public class AuthControllerTests
{
    private readonly Mock<IAuthService> _authService = new();

    private AuthController CreateController(string? userId = null)
    {
        AuthController controller = new AuthController(
            _authService.Object);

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
    public async Task Register_Success_ReturnsCreated()
    {
        AuthResponse response = new AuthResponse
        {
            User = new UserDto
            {
                Id = Guid.NewGuid(),
                Name = "testuser",
                Email = "test@example.com"
            },
            Token = "test-token"
        };

        _authService
            .Setup(service => service.RegisterAsync(
                It.IsAny<RegisterRequest>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthOperationResult
            {
                Response = response
            });

        AuthController controller = CreateController();

        ActionResult<AuthResponse> result = await controller.Register(
            new RegisterRequest
            {
                Name = "testuser",
                Email = "test@example.com",
                Password = "password123"
            },
            CancellationToken.None);

        ObjectResult objectResult = Assert.IsType<ObjectResult>(
            result.Result);

        Assert.Equal(StatusCodes.Status201Created, objectResult.StatusCode);
        Assert.Same(response, objectResult.Value);
    }

    [Fact]
    public async Task Register_Conflict_ReturnsConflict()
    {
        _authService
            .Setup(service => service.RegisterAsync(
                It.IsAny<RegisterRequest>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthOperationResult
            {
                Error = "User already exists",
                IsConflict = true
            });

        AuthController controller = CreateController();

        ActionResult<AuthResponse> result = await controller.Register(
            new RegisterRequest(),
            CancellationToken.None);

        ConflictObjectResult objectResult = Assert.IsType<ConflictObjectResult>(
            result.Result);

        Assert.Equal(StatusCodes.Status409Conflict, objectResult.StatusCode);
    }

    [Fact]
    public async Task Register_InvalidRequest_ReturnsBadRequest()
    {
        _authService
            .Setup(service => service.RegisterAsync(
                It.IsAny<RegisterRequest>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthOperationResult
            {
                Error = "Registration failed"
            });

        AuthController controller = CreateController();

        ActionResult<AuthResponse> result = await controller.Register(
            new RegisterRequest(),
            CancellationToken.None);

        BadRequestObjectResult objectResult = Assert.IsType<BadRequestObjectResult>(
            result.Result);

        Assert.Equal(StatusCodes.Status400BadRequest, objectResult.StatusCode);
    }

    [Fact]
    public async Task Login_Success_ReturnsOk()
    {
        AuthResponse response = new AuthResponse
        {
            User = new UserDto
            {
                Id = Guid.NewGuid(),
                Name = "testuser",
                Email = "test@example.com"
            },
            Token = "test-token"
        };

        _authService
            .Setup(service => service.LoginAsync(
                It.IsAny<LoginRequest>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthOperationResult
            {
                Response = response
            });

        AuthController controller = CreateController();

        ActionResult<AuthResponse> result = await controller.Login(
            new LoginRequest
            {
                Email = "test@example.com",
                Password = "password123"
            },
            CancellationToken.None);

        OkObjectResult okResult = Assert.IsType<OkObjectResult>(
            result.Result);

        Assert.Same(response, okResult.Value);
    }

    [Fact]
    public async Task Login_InvalidCredentials_ReturnsUnauthorized()
    {
        _authService
            .Setup(service => service.LoginAsync(
                It.IsAny<LoginRequest>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AuthOperationResult
            {
                Error = "Invalid credentials"
            });

        AuthController controller = CreateController();

        ActionResult<AuthResponse> result = await controller.Login(
            new LoginRequest(),
            CancellationToken.None);

        UnauthorizedObjectResult unauthorizedResult =
            Assert.IsType<UnauthorizedObjectResult>(result.Result);

        Assert.Equal(
            StatusCodes.Status401Unauthorized,
            unauthorizedResult.StatusCode);
    }

    [Fact]
    public async Task GetCurrentUser_InvalidUserId_ReturnsUnauthorized()
    {
        AuthController controller = CreateController("invalid-guid");

        ActionResult<UserDto> result = await controller.GetCurrentUser(
            CancellationToken.None);

        UnauthorizedObjectResult unauthorizedResult =
            Assert.IsType<UnauthorizedObjectResult>(result.Result);

        Assert.Equal(
            StatusCodes.Status401Unauthorized,
            unauthorizedResult.StatusCode);

        _authService.Verify(
            service => service.GetCurrentUserAsync(
                It.IsAny<Guid>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task GetCurrentUser_UserNotFound_ReturnsNotFound()
    {
        Guid userId = Guid.NewGuid();

        _authService
            .Setup(service => service.GetCurrentUserAsync(
                userId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((UserDto?)null);

        AuthController controller = CreateController(userId.ToString());

        ActionResult<UserDto> result = await controller.GetCurrentUser(
            CancellationToken.None);

        NotFoundObjectResult notFoundResult =
            Assert.IsType<NotFoundObjectResult>(result.Result);

        Assert.Equal(
            StatusCodes.Status404NotFound,
            notFoundResult.StatusCode);
    }

    [Fact]
    public async Task GetCurrentUser_UserFound_ReturnsOk()
    {
        Guid userId = Guid.NewGuid();

        UserDto user = new UserDto
        {
            Id = userId,
            Name = "testuser",
            Email = "test@example.com"
        };

        _authService
            .Setup(service => service.GetCurrentUserAsync(
                userId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        AuthController controller = CreateController(userId.ToString());

        ActionResult<UserDto> result = await controller.GetCurrentUser(
            CancellationToken.None);

        OkObjectResult okResult = Assert.IsType<OkObjectResult>(
            result.Result);

        Assert.Same(user, okResult.Value);
    }
}
