
using Microsoft.EntityFrameworkCore;
using PollingSystem.Data;
using PollingSystem.Data.DTOs;
using PollingSystem.Data.Entities;
using PollingSystem.Data.Repositories;

namespace PollingSystem.Tests;

public class UserRepositoryTests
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
    public async Task AddAsync_NullDto_ThrowsArgumentNullException()
    {
        await using AppDbContext context = CreateContext();
        UserRepository repository = new(context);

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => repository.AddAsync(null!));
    }

    [Fact]
    public async Task AddAsync_ValidDto_CreatesUserWithTrimmedValues()
    {
        await using AppDbContext context = CreateContext();
        UserRepository repository = new(context);

        CreateUserDto dto = new()
        {
            Login = "  testuser  ",
            Email = "  test@example.com  ",
            PasswordHash = "hashed-password"
        };

        User result = await repository.AddAsync(dto);

        Assert.Equal("testuser", result.Login);
        Assert.Equal("test@example.com", result.Email);
        Assert.Equal("TEST@EXAMPLE.COM", result.NormalizedEmail);
        Assert.Equal("hashed-password", result.PasswordHash);
        Assert.Equal(1, await context.Users.CountAsync());
    }

    [Fact]
    public async Task GetByEmailAsync_ExistingEmail_ReturnsUserIgnoringCase()
    {
        await using AppDbContext context = CreateContext();

        User user = new()
        {
            Login = "testuser",
            Email = "test@example.com",
            NormalizedEmail = "TEST@EXAMPLE.COM",
            PasswordHash = "hashed-password"
        };

        context.Users.Add(user);
        await context.SaveChangesAsync();

        UserRepository repository = new(context);

        User? result = await repository.GetByEmailAsync("  test@example.com  ");

        Assert.NotNull(result);
        Assert.Equal(user.Id, result.Id);
    }

    [Fact]
    public async Task GetByEmailAsync_NonExistingEmail_ReturnsNull()
    {
        await using AppDbContext context = CreateContext();
        UserRepository repository = new(context);

        User? result = await repository.GetByEmailAsync("missing@example.com");

        Assert.Null(result);
    }

    [Fact]
    public async Task GetByEmailAsync_NullEmail_ThrowsArgumentNullException()
    {
        await using AppDbContext context = CreateContext();
        UserRepository repository = new(context);

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => repository.GetByEmailAsync(null!));
    }

    [Fact]
    public async Task GetByLoginAsync_ExistingLogin_ReturnsUserIgnoringCase()
    {
        await using AppDbContext context = CreateContext();

        User user = new()
        {
            Login = "TestUser",
            Email = "test@example.com",
            NormalizedEmail = "TEST@EXAMPLE.COM",
            PasswordHash = "hashed-password"
        };

        context.Users.Add(user);
        await context.SaveChangesAsync();

        UserRepository repository = new(context);

        User? result = await repository.GetByLoginAsync("  testuser  ");

        Assert.NotNull(result);
        Assert.Equal(user.Id, result.Id);
    }

    [Fact]
    public async Task GetByLoginAsync_NonExistingLogin_ReturnsNull()
    {
        await using AppDbContext context = CreateContext();
        UserRepository repository = new(context);

        User? result = await repository.GetByLoginAsync("missing");

        Assert.Null(result);
    }

    [Fact]
    public async Task GetByLoginAsync_NullLogin_ThrowsArgumentNullException()
    {
        await using AppDbContext context = CreateContext();
        UserRepository repository = new(context);

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => repository.GetByLoginAsync(null!));
    }

    [Fact]
    public async Task GetByIdAsync_ExistingId_ReturnsUser()
    {
        await using AppDbContext context = CreateContext();

        User user = new()
        {
            Login = "testuser",
            Email = "test@example.com",
            NormalizedEmail = "TEST@EXAMPLE.COM",
            PasswordHash = "hashed-password"
        };

        context.Users.Add(user);
        await context.SaveChangesAsync();

        UserRepository repository = new(context);

        User? result = await repository.GetByIdAsync(user.Id);

        Assert.NotNull(result);
        Assert.Equal(user.Id, result.Id);
    }

    [Fact]
    public async Task GetByIdAsync_NonExistingId_ReturnsNull()
    {
        await using AppDbContext context = CreateContext();
        UserRepository repository = new(context);

        User? result = await repository.GetByIdAsync(Guid.NewGuid());

        Assert.Null(result);
    }
}
