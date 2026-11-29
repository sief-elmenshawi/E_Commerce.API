using E_Commerce.API.Controllers;
using E_Commerce.Application.Common;
using E_Commerce.Application.Contracts;
using E_Commerce.Application.DTOs.Authentications;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;

namespace E_Commerce.Tests.Controllers;

public class AuthenticationControllerTests
{
    private static AuthenticationController CreateController(
        Mock<IAuthenticationService>? auth = null,
        Mock<IRefreshTokenService>? refresh = null,
        string? cookie = null)
    {
        auth ??= new Mock<IAuthenticationService>();
        refresh ??= new Mock<IRefreshTokenService>();

        var httpContext = new DefaultHttpContext();
        if (cookie is not null)
            httpContext.Request.Headers.Cookie = $"refreshToken={cookie}";

        return new AuthenticationController(auth.Object, refresh.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };
    }

    [Fact]
    public async Task RefreshToken_NoCookie_Returns204InsteadOf401()
    {
        var refresh = new Mock<IRefreshTokenService>();
        var sut = CreateController(refresh: refresh);

        var result = await sut.RefreshToken(default);

        Assert.IsType<NoContentResult>(result.Result);
        refresh.Verify(r => r.GetEmailAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RefreshToken_ExpiredCookie_Returns204InsteadOf401()
    {
        var refresh = new Mock<IRefreshTokenService>();
        refresh.Setup(r => r.GetEmailAsync("expired", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<string>.Fail(Error.Unauthorized("InvalidRefreshToken", "The RefreshToken is invalid or expired.")));
        var sut = CreateController(refresh: refresh, cookie: "expired");

        var result = await sut.RefreshToken(default);

        Assert.IsType<NoContentResult>(result.Result);
    }

    [Fact]
    public async Task RefreshToken_ValidCookie_StillReturnsNewToken()
    {
        var user = new UserDto { Id = "1", Email = "buyer@example.com", DisplayName = "Buyer", Token = "jwt" };
        var auth = new Mock<IAuthenticationService>();
        auth.Setup(a => a.GetCurrentUserAsync(user.Email, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<UserDto>.Ok(user));

        var refresh = new Mock<IRefreshTokenService>();
        refresh.Setup(r => r.GetEmailAsync("valid", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<string>.Ok(user.Email));
        refresh.Setup(r => r.CreateAsync(user.Email, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<string>.Ok("new-refresh-token"));

        var sut = CreateController(auth, refresh, cookie: "valid");

        var result = await sut.RefreshToken(default);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        Assert.Same(user, ok.Value);
        refresh.Verify(r => r.CreateAsync(user.Email, It.IsAny<CancellationToken>()), Times.Once);
        Assert.Contains("refreshToken=new-refresh-token", sut.Response.Headers.SetCookie.ToString());
    }

    [Fact]
    public void InvalidCredentials_AreMappedTo401InsteadOf500()
    {
        var result = AuthenticationController.ToActionResult(
            Result<bool>.Fail(Error.InValidCreadntials()));

        var problem = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(StatusCodes.Status401Unauthorized, problem.StatusCode);
    }
}
