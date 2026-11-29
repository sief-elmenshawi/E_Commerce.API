using E_Commerce.Domain.Contracts;
using E_Commerce.Infrastructure.Identity.Data;
using E_Commerce.Infrastructure.Identity.Entities;
using E_Commerce.Infrastructure.Options;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace E_Commerce.Infrastructure.DataSeeding
{
    internal class IdentityDataSeeder : IDataSeeder
    {
        private readonly StoreIdentityDbContext dbContext;
        private readonly UserManager<ApplicationUser> userManager;
        private readonly RoleManager<IdentityRole> roleManager;
        private readonly IHostEnvironment environment;
        private readonly DemoAdminSeedOptions demoAdmin;
        private readonly ILogger<IdentityDataSeeder> logger;

        public IdentityDataSeeder(
            StoreIdentityDbContext dbContext,
            UserManager<ApplicationUser> userManager,
            RoleManager<IdentityRole> roleManager,
            IHostEnvironment environment,
            IOptions<DemoAdminSeedOptions> demoAdminOptions,
            ILogger<IdentityDataSeeder> logger)
        {
            this.dbContext = dbContext;
            this.userManager = userManager;
            this.roleManager = roleManager;
            this.environment = environment;
            this.demoAdmin = demoAdminOptions.Value;
            this.logger = logger;
        }

        public async Task SeedDataAsync(CancellationToken ct = default)
        {
            try
            {
                if (dbContext.Database.IsRelational())
                {
                    var pendingMigrations = await dbContext.Database.GetPendingMigrationsAsync(ct);
                    if (pendingMigrations.Any())
                        await dbContext.Database.MigrateAsync(ct);
                }

                // Roles are part of the application contract and must exist in every environment.
                if (!await roleManager.Roles.AnyAsync(ct))
                {
                    await roleManager.CreateAsync(new IdentityRole("Customer"));
                    await roleManager.CreateAsync(new IdentityRole("Admin"));
                    await roleManager.CreateAsync(new IdentityRole("SuperAdmin"));
                }

                // The well-known demo administrator is a development convenience only.
                if (!environment.IsDevelopment() || !demoAdmin.Enabled)
                {
                    logger.LogInformation(
                        "Demo administrator seeding is disabled for {Environment} environment.",
                        environment.EnvironmentName);
                    return;
                }

                if (string.IsNullOrWhiteSpace(demoAdmin.Email) ||
                    string.IsNullOrWhiteSpace(demoAdmin.UserName) ||
                    string.IsNullOrWhiteSpace(demoAdmin.Password))
                {
                    logger.LogWarning(
                        "Demo administrator seeding is enabled but Seed:DemoAdmin configuration is incomplete; skipping.");
                    return;
                }

                if (!await userManager.Users.AnyAsync(ct))
                {
                    var admin = new ApplicationUser()
                    {
                        DisplayName = demoAdmin.DisplayName,
                        Email = demoAdmin.Email,
                        UserName = demoAdmin.UserName,
                    };

                    var result = await userManager.CreateAsync(admin, demoAdmin.Password);
                    if (result.Succeeded)
                    {
                        await userManager.AddToRoleAsync(admin, "SuperAdmin");
                    }
                    else
                    {
                        var errors = string.Join(";", result.Errors.Select(e => e.Description));
                        logger.LogWarning("The User did not Create: {Errors}", errors);
                    }
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "An error occurred while seeding identity data.");
                return;
            }
        }
    }
}
