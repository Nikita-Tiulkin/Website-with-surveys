
using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Moq;
using PollingSystem.Api.Models;
using PollingSystem.Api.Services;
using PollingSystem.Data.DTOs;
using PollingSystem.Data.Entities;
using PollingSystem.Data.Repositories;

namespace PollingSystem.Tests;

public class AuthServiceTests
{
    private readonly Mock<IUserRepository> _userRepository = new();
    private readonly Mock<IPasswordHasher<User>> _hasher = new();

    private readonly IConfiguration _configuration = new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["JWT_SECRET"] = "01234567890123456789012345678901",
            ["Jwt:Issuer"] = "PollingSystem",
            ["Jwt:Audience"] = "PollingSystemUsers",
            ["Jwt:ExpiresMinutes"] = "60"
        })
        .Build();

    private AuthService CreateService()
    {
        return new AuthService(
            _userRepository.Object,
            _hasher.Object,
            _configuration);
    }

    private static User CreateUser()
    {
        return new User
        {
            Id = Guid.NewGuid(),
            Login = "testuser",
            Email = "test@example.com",
            NormalizedEmail = "TEST@EXAMPLE.COM",
            PasswordHash = "hashed-password"
        };
    }

    [Fact]
    public async Task RegisterAsync_ValidRequest_ReturnsAuthResponse()
    {
        User createdUser = CreateUser();

        CreateUserDto? capturedDto = null;

        _userRepository
            .Setup(repository => repository.GetByEmailAsync(
                "test@example.com",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        _userRepository
            .Setup(repository => repository.GetByLoginAsync(
                "testuser",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        _hasher
            .Setup(hasher => hasher.HashPassword(
                It.IsAny<User>(),
                "password123"))
            .Returns("generated-hash");

        _userRepository
            .Setup(repository => repository.AddAsync(
                It.IsAny<CreateUserDto>(),
                It.IsAny<CancellationToken>()))
            .Callback<CreateUserDto, CancellationToken>(
                (dto, _) => capturedDto = dto)
            .ReturnsAsync(createdUser);

        AuthService service = CreateService();

        AuthOperationResult result = await service.RegisterAsync(
            new RegisterRequest
            {
                Name = "testuser",
                Email = "test@example.com",
                Password = "password123"
            });

        Assert.True(result.IsSuccess);
        Assert.False(result.IsConflict);
        Assert.Null(result.Error);
        Assert.NotNull(result.Response);
        Assert.Equal(createdUser.Id, result.Response.User.Id);
        Assert.Equal(createdUser.Login, result.Response.User.Name);
        Assert.Equal(createdUser.Email, result.Response.User.Email);
        Assert.False(string.IsNullOrWhiteSpace(result.Response.Token));

        Assert.NotNull(capturedDto);
        Assert.Equal("testuser", capturedDto.Login);
        Assert.Equal("test@example.com", capturedDto.Email);
        Assert.Equal("generated-hash", capturedDto.PasswordHash);

        _userRepository.Verify(
            repository => repository.AddAsync(
                It.IsAny<CreateUserDto>(),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task RegisterAsync_ExistingEmail_ReturnsConflict()
    {
        User existingUser = CreateUser();

        _userRepository
            .Setup(repository => repository.GetByEmailAsync(
                "test@example.com",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingUser);

        AuthService service = CreateService();

        AuthOperationResult result = await service.RegisterAsync(
            new RegisterRequest
            {
                Name = "anotheruser",
                Email = "test@example.com",
                Password = "password123"
            });

        Assert.False(result.IsSuccess);
        Assert.True(result.IsConflict);
        Assert.NotNull(result.Error);
        Assert.Null(result.Response);

        _userRepository.Verify(
            repository => repository.GetByLoginAsync(
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()),
            Times.Never);

        _userRepository.Verify(
            repository => repository.AddAsync(
                It.IsAny<CreateUserDto>(),
                It.IsAny<CancellationToken>()),
            Times.Never);

        _hasher.Verify(
            hasher => hasher.HashPassword(
                It.IsAny<User>(),
                It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task RegisterAsync_ExistingLogin_ReturnsConflict()
    {
        User existingUser = CreateUser();

        _userRepository
            .Setup(repository => repository.GetByEmailAsync(
                "another@example.com",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        _userRepository
            .Setup(repository => repository.GetByLoginAsync(
                "testuser",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(existingUser);

        AuthService service = CreateService();

        AuthOperationResult result = await service.RegisterAsync(
            new RegisterRequest
            {
                Name = "testuser",
                Email = "another@example.com",
                Password = "password123"
            });

        Assert.False(result.IsSuccess);
        Assert.True(result.IsConflict);
        Assert.NotNull(result.Error);
        Assert.Null(result.Response);

        _userRepository.Verify(
            repository => repository.AddAsync(
                It.IsAny<CreateUserDto>(),
                It.IsAny<CancellationToken>()),
            Times.Never);

        _hasher.Verify(
            hasher => hasher.HashPassword(
                It.IsAny<User>(),
                It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task RegisterAsync_ValuesContainSpaces_TrimsValuesBeforeSaving()
    {
        User createdUser = CreateUser();

        CreateUserDto? capturedDto = null;

        _userRepository
            .Setup(repository => repository.GetByEmailAsync(
                "test@example.com",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        _userRepository
            .Setup(repository => repository.GetByLoginAsync(
                "testuser",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        _hasher
            .Setup(hasher => hasher.HashPassword(
                It.IsAny<User>(),
                "password123"))
            .Returns("generated-hash");

        _userRepository
            .Setup(repository => repository.AddAsync(
                It.IsAny<CreateUserDto>(),
                It.IsAny<CancellationToken>()))
            .Callback<CreateUserDto, CancellationToken>(
                (dto, _) => capturedDto = dto)
            .ReturnsAsync(createdUser);

        AuthService service = CreateService();

        await service.RegisterAsync(
            new RegisterRequest
            {
                Name = "  testuser  ",
                Email = "  test@example.com  ",
                Password = "password123"
            });

        Assert.NotNull(capturedDto);
        Assert.Equal("testuser", capturedDto.Login);
        Assert.Equal("test@example.com", capturedDto.Email);
    }

    [Fact]
    public async Task LoginAsync_ValidCredentials_ReturnsAuthResponse()
    {
        User user = CreateUser();

        _userRepository
            .Setup(repository => repository.GetByEmailAsync(
                user.Email,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        _hasher
            .Setup(hasher => hasher.VerifyHashedPassword(
                user,
                user.PasswordHash,
                "password123"))
            .Returns(PasswordVerificationResult.Success);

        AuthService service = CreateService();

        AuthOperationResult result = await service.LoginAsync(
            new LoginRequest
            {
                Email = user.Email,
                Password = "password123"
            });

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Response);
        Assert.Equal(user.Id, result.Response.User.Id);
        Assert.Equal(user.Login, result.Response.User.Name);
        Assert.Equal(user.Email, result.Response.User.Email);
        Assert.False(string.IsNullOrWhiteSpace(result.Response.Token));

        _hasher.Verify(
            hasher => hasher.VerifyHashedPassword(
                user,
                user.PasswordHash,
                "password123"),
            Times.Once);
    }

    [Fact]
    public async Task LoginAsync_UserNotFound_ReturnsError()
    {
        _userRepository
            .Setup(repository => repository.GetByEmailAsync(
                "unknown@example.com",
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        AuthService service = CreateService();

        AuthOperationResult result = await service.LoginAsync(
            new LoginRequest
            {
                Email = "unknown@example.com",
                Password = "password123"
            });

        Assert.False(result.IsSuccess);
        Assert.False(result.IsConflict);
        Assert.NotNull(result.Error);
        Assert.Null(result.Response);

        _hasher.Verify(
            hasher => hasher.VerifyHashedPassword(
                It.IsAny<User>(),
                It.IsAny<string>(),
                It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task LoginAsync_WrongPassword_ReturnsError()
    {
        User user = CreateUser();

        _userRepository
            .Setup(repository => repository.GetByEmailAsync(
                user.Email,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        _hasher
            .Setup(hasher => hasher.VerifyHashedPassword(
                user,
                user.PasswordHash,
                "wrong-password"))
            .Returns(PasswordVerificationResult.Failed);

        AuthService service = CreateService();

        AuthOperationResult result = await service.LoginAsync(
            new LoginRequest
            {
                Email = user.Email,
                Password = "wrong-password"
            });

        Assert.False(result.IsSuccess);
        Assert.NotNull(result.Error);
        Assert.Null(result.Response);
    }

    [Fact]
    public async Task LoginAsync_RehashNeeded_ReturnsAuthResponse()
    {
        User user = CreateUser();

        _userRepository
            .Setup(repository => repository.GetByEmailAsync(
                user.Email,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        _hasher
            .Setup(hasher => hasher.VerifyHashedPassword(
                user,
                user.PasswordHash,
                "password123"))
            .Returns(PasswordVerificationResult.SuccessRehashNeeded);

        AuthService service = CreateService();

        AuthOperationResult result = await service.LoginAsync(
            new LoginRequest
            {
                Email = user.Email,
                Password = "password123"
            });

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Response);
        Assert.False(string.IsNullOrWhiteSpace(result.Response.Token));
    }

    [Fact]
    public async Task LoginAsync_GeneratesValidJwtToken()
    {
        User user = CreateUser();

        _userRepository
            .Setup(repository => repository.GetByEmailAsync(
                user.Email,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        _hasher
            .Setup(hasher => hasher.VerifyHashedPassword(
                user,
                user.PasswordHash,
                "password123"))
            .Returns(PasswordVerificationResult.Success);

        AuthService service = CreateService();

        AuthOperationResult result = await service.LoginAsync(
            new LoginRequest
            {
                Email = user.Email,
                Password = "password123"
            });

        Assert.NotNull(result.Response);

        JwtSecurityTokenHandler handler = new();

        JwtSecurityToken token = handler.ReadJwtToken(
            result.Response.Token);

        Assert.Equal("PollingSystem", token.Issuer);
        Assert.Contains("PollingSystemUsers", token.Audiences);
        Assert.Contains(user.Id.ToString(), token.Claims.Select(claim => claim.Value));
        Assert.Contains(user.Login, token.Claims.Select(claim => claim.Value));
        Assert.Contains(user.Email, token.Claims.Select(claim => claim.Value));
        Assert.True(token.ValidTo > DateTime.UtcNow);
    }

    [Fact]
    public async Task GetCurrentUserAsync_UserFound_ReturnsUserDto()
    {
        User user = CreateUser();

        _userRepository
            .Setup(repository => repository.GetByIdAsync(
                user.Id,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(user);

        AuthService service = CreateService();

        UserDto? result = await service.GetCurrentUserAsync(user.Id);

        Assert.NotNull(result);
        Assert.Equal(user.Id, result.Id);
        Assert.Equal(user.Login, result.Name);
        Assert.Equal(user.Email, result.Email);
    }

    [Fact]
    public async Task GetCurrentUserAsync_UserNotFound_ReturnsNull()
    {
        Guid userId = Guid.NewGuid();

        _userRepository
            .Setup(repository => repository.GetByIdAsync(
                userId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        AuthService service = CreateService();

        UserDto? result = await service.GetCurrentUserAsync(userId);

        Assert.Null(result);
    }
}
