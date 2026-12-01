using Babimeh.Application.Identity;
using Babimeh.Domain.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace Babimeh.Api.IntegrationTests;

/// <summary>FR-AUTH-003: rotation, replay detection and revocation of staff refresh tokens.</summary>
public sealed class StaffRefreshTokenTests
{
    [Fact]
    public async Task RotationReturnsNewTokenAndRejectsTheOldOne()
    {
        using var factory = new BabimehWebApplicationFactory();
        var user = await CreateUserAsync(factory);
        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IStaffRefreshTokenService>();

        var issued = await service.IssueAsync(user);
        var rotated = await service.RotateAsync(issued.Token);

        Assert.True(rotated.Succeeded);
        Assert.NotNull(rotated.Token);
        Assert.NotEqual(issued.Token, rotated.Token);
        Assert.Equal(user.Id, rotated.User?.Id);

        var replay = await service.RotateAsync(issued.Token);
        Assert.False(replay.Succeeded);
        Assert.Equal("STAFF_REFRESH_REUSED", replay.ErrorCode);

        // Replay revokes the whole family, including the most recently rotated token.
        var afterReplay = await service.RotateAsync(rotated.Token!);
        Assert.False(afterReplay.Succeeded);
    }

    [Fact]
    public async Task RevokeAllForUserInvalidatesEverySession()
    {
        using var factory = new BabimehWebApplicationFactory();
        var user = await CreateUserAsync(factory);
        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IStaffRefreshTokenService>();

        var first = await service.IssueAsync(user);
        var second = await service.IssueAsync(user);

        await service.RevokeAllForUserAsync(user.Id);

        Assert.False((await service.RotateAsync(first.Token)).Succeeded);
        Assert.False((await service.RotateAsync(second.Token)).Succeeded);
    }

    [Fact]
    public async Task LogoutRevokesTheSuppliedToken()
    {
        using var factory = new BabimehWebApplicationFactory();
        var user = await CreateUserAsync(factory);
        await using var scope = factory.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IStaffRefreshTokenService>();

        var issued = await service.IssueAsync(user);
        await service.RevokeAsync(issued.Token);

        var rotated = await service.RotateAsync(issued.Token);
        Assert.False(rotated.Succeeded);
    }

    private static async Task<StaffUser> CreateUserAsync(BabimehWebApplicationFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var directory = scope.ServiceProvider.GetRequiredService<IStaffDirectory>();
        var hasher = scope.ServiceProvider.GetRequiredService<IStaffPasswordHasher>();
        var user = StaffUser.Create(
            $"refresh.{Guid.NewGuid():N}@babimeh.local",
            "کاربر آزمون توکن",
            hasher.Hash("Refresh!23456"),
            StaffRoles.PlatformAdmin,
            tenantCode: null,
            StaffUserStatus.Active);
        await directory.AddAsync(user);
        return user;
    }
}
