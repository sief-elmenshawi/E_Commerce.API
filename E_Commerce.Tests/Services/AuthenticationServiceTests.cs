using E_Commerce.Application.Common;
using E_Commerce.Application.Contracts;
using E_Commerce.Application.Services;
using Moq;
using Xunit;

namespace E_Commerce.Tests.Services;

public class AuthenticationServiceTests
{
    [Fact]
    public async Task GetCurrentUserAsync_RoleLookupFails_ReturnsFailureInsteadOfThrowing()
    {
        var identity = new Mock<IIdentityService>();
        identity.Setup(s => s.FindUserByEmailAsync("buyer@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IdentityUserResult>.Ok(
                new IdentityUserResult("user-1", "Buyer", "buyer@example.com", "buyer")));
        identity.Setup(s => s.GetUserRoles("buyer@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<string>>.Fail(Error.NotFound("RoleLookupFailed")));

        var tokenService = new Mock<ITokenService>();
        var sut = new AuthenticationService(identity.Object, tokenService.Object);

        var result = await sut.GetCurrentUserAsync("buyer@example.com");

        Assert.False(result.IsSuccess);
        Assert.Equal("RoleLookupFailed", result.Errors[0].Code);
        tokenService.Verify(t => t.CreateToken(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>()), Times.Never);
    }

    [Fact]
    public async Task GetCurrentUserAsync_RoleLookupSucceeds_ReturnsUserWithToken()
    {
        var identity = new Mock<IIdentityService>();
        identity.Setup(s => s.FindUserByEmailAsync("buyer@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IdentityUserResult>.Ok(
                new IdentityUserResult("user-1", "Buyer", "buyer@example.com", "buyer")));
        identity.Setup(s => s.GetUserRoles("buyer@example.com", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<string>>.Ok(new[] { "Customer" }));

        var tokenService = new Mock<ITokenService>();
        tokenService.Setup(t => t.CreateToken("user-1", "buyer", "buyer@example.com", It.IsAny<IReadOnlyList<string>>()))
            .Returns("jwt");

        var sut = new AuthenticationService(identity.Object, tokenService.Object);

        var result = await sut.GetCurrentUserAsync("buyer@example.com");

        Assert.True(result.IsSuccess);
        Assert.Equal("jwt", result.data.Token);
        Assert.Equal("user-1", result.data.Id);
    }
}
