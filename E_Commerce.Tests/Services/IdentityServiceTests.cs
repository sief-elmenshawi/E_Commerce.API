using E_Commerce.Application.Common;
using E_Commerce.Application.DTOs.Authentications;
using E_Commerce.Infrastructure.Identity.Entities;
using E_Commerce.Infrastructure.Identity.Services;
using Microsoft.AspNetCore.Identity;
using Moq;
using Xunit;

namespace E_Commerce.Tests.Services;

public class IdentityServiceTests
{
    private static Mock<UserManager<ApplicationUser>> CreateMockUserManager()
    {
        var storeMock = new Mock<IUserStore<ApplicationUser>>();
        return new Mock<UserManager<ApplicationUser>>(
            storeMock.Object, null!, null!, null!, null!, null!, null!, null!, null!);
    }

    [Fact]
    public async Task CreateUserAsync_RoleAssignmentFails_DeletesCreatedUser()
    {
        var userManager = CreateMockUserManager();
        userManager.Setup(m => m.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()))
            .ReturnsAsync(IdentityResult.Success);
        userManager.Setup(m => m.AddToRoleAsync(It.IsAny<ApplicationUser>(), "Customer"))
            .ReturnsAsync(IdentityResult.Failed(new IdentityError { Code = "RoleMissing", Description = "Role missing" }));
        userManager.Setup(m => m.DeleteAsync(It.IsAny<ApplicationUser>()))
            .ReturnsAsync(IdentityResult.Success);

        var sut = new IdentityService(userManager.Object);

        var result = await sut.CreateUserAsync(new RegisterDto
        {
            Email = "buyer@example.com",
            UserName = "buyer",
            DisplayName = "Buyer",
            Password = "Passw1ord!"
        });

        Assert.False(result.IsSuccess);
        Assert.Equal("Role.AssignmentFailed", result.Errors[0].Code);
        Assert.DoesNotContain("Role missing", result.Errors[0].Description);
        userManager.Verify(m => m.DeleteAsync(It.Is<ApplicationUser>(u => u.Email == "buyer@example.com")), Times.Once);
    }

    [Fact]
    public async Task CreateUserAsync_RoleAssignmentSucceeds_DoesNotDeleteUser()
    {
        var userManager = CreateMockUserManager();
        userManager.Setup(m => m.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()))
            .ReturnsAsync(IdentityResult.Success);
        userManager.Setup(m => m.AddToRoleAsync(It.IsAny<ApplicationUser>(), "Customer"))
            .ReturnsAsync(IdentityResult.Success);

        var sut = new IdentityService(userManager.Object);

        var result = await sut.CreateUserAsync(new RegisterDto
        {
            Email = "buyer@example.com",
            UserName = "buyer",
            DisplayName = "Buyer",
            Password = "Passw1ord!"
        });

        Assert.True(result.IsSuccess);
        userManager.Verify(m => m.DeleteAsync(It.IsAny<ApplicationUser>()), Times.Never);
    }
}
