using E_Commerce.Infrastructure.DataSeeding;
using E_Commerce.Infrastructure.Identity.Data;
using E_Commerce.Infrastructure.Identity.Entities;
using E_Commerce.Infrastructure.Options;
using E_Commerce.Tests.Helpers;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace E_Commerce.Tests.DataSeed;

public class IdentityDataSeederTests
{
    [Fact]
    public async Task SeedDataAsync_Production_DoesNotCreateDemoAdmin()
    {
        var (seeder, users, createdPasswords) = CreateSeeder(
            Environments.Production,
            EnabledDemoAdmin("P@ssw0rd"));

        await seeder.SeedDataAsync();

        Assert.Empty(createdPasswords);
        users.Verify(
            u => u.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task SeedDataAsync_DevelopmentButDisabled_DoesNotCreateDemoAdmin()
    {
        var options = EnabledDemoAdmin("P@ssw0rd");
        options.Enabled = false;

        var (seeder, users, createdPasswords) = CreateSeeder(Environments.Development, options);

        await seeder.SeedDataAsync();

        Assert.Empty(createdPasswords);
        users.Verify(
            u => u.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task SeedDataAsync_DevelopmentWithIncompleteConfig_DoesNotCreateDemoAdmin()
    {
        var options = EnabledDemoAdmin(string.Empty);

        var (seeder, users, createdPasswords) = CreateSeeder(Environments.Development, options);

        await seeder.SeedDataAsync();

        Assert.Empty(createdPasswords);
        users.Verify(
            u => u.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task SeedDataAsync_DevelopmentAndEnabled_CreatesConfiguredDemoAdmin()
    {
        var options = EnabledDemoAdmin("ConfiguredP@ss123");

        var (seeder, users, createdPasswords) = CreateSeeder(Environments.Development, options);

        await seeder.SeedDataAsync();

        var password = Assert.Single(createdPasswords);
        Assert.Equal("ConfiguredP@ss123", password);
        users.Verify(
            u => u.AddToRoleAsync(It.IsAny<ApplicationUser>(), "SuperAdmin"),
            Times.Once);
    }

    private static DemoAdminSeedOptions EnabledDemoAdmin(string password) => new()
    {
        Enabled = true,
        Email = "demo@example.com",
        UserName = "demo",
        DisplayName = "Demo Admin",
        Password = password,
    };

    private static (
        IdentityDataSeeder Seeder,
        Mock<UserManager<ApplicationUser>> Users,
        List<string> CreatedPasswords) CreateSeeder(
            string environmentName,
            DemoAdminSeedOptions options)
    {
        var dbOptions = new DbContextOptionsBuilder<StoreIdentityDbContext>()
            .UseInMemoryDatabase($"identity-seeder-{Guid.NewGuid()}")
            .Options;
        var dbContext = new StoreIdentityDbContext(dbOptions);

        var users = new Mock<UserManager<ApplicationUser>>(
            Mock.Of<IUserStore<ApplicationUser>>(),
            null!, null!, null!, null!, null!, null!, null!, null!);
        users.SetupGet(u => u.Users)
            .Returns(new TestAsyncEnumerable<ApplicationUser>(Array.Empty<ApplicationUser>()));

        var createdPasswords = new List<string>();
        users.Setup(u => u.CreateAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()))
            .Callback<ApplicationUser, string>((_, password) => createdPasswords.Add(password))
            .ReturnsAsync(IdentityResult.Success);
        users.Setup(u => u.AddToRoleAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()))
            .ReturnsAsync(IdentityResult.Success);

        var roles = new Mock<RoleManager<IdentityRole>>(
            Mock.Of<IRoleStore<IdentityRole>>(),
            null!, null!, null!, null!);
        roles.SetupGet(r => r.Roles)
            .Returns(new TestAsyncEnumerable<IdentityRole>(new[] { new IdentityRole("Customer") }));

        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(e => e.EnvironmentName).Returns(environmentName);

        var seeder = new IdentityDataSeeder(
            dbContext,
            users.Object,
            roles.Object,
            environment.Object,
            Options.Create(options),
            NullLogger<IdentityDataSeeder>.Instance);

        return (seeder, users, createdPasswords);
    }
}
