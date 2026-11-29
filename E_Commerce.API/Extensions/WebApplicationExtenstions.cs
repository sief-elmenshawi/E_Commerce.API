using E_Commerce.Domain.Contracts;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;

namespace E_Commerce.API.Extensions
{
    public static class WebApplicationExtenstions
    {
        public static async Task<WebApplication> SeedAndMigrateDataAsync(this WebApplication app)
        {
            using var scope = app.Services.CreateScope();

            var seeder = scope.ServiceProvider.GetRequiredKeyedService<IDataSeeder>("Catalog");
            await seeder.SeedDataAsync();

            var IdentitySeeder = scope.ServiceProvider.GetRequiredKeyedService<IDataSeeder>("Identity");
            await IdentitySeeder.SeedDataAsync();


            return app;
        }
        public static WebApplication UseApiHealthChecks(this WebApplication app)
        {
            app.MapHealthChecks("/health", new HealthCheckOptions
            {
                // Do not expose connection strings, stack traces or exception messages publicly.
                ResponseWriter = async (context, report) =>
                {
                    context.Response.ContentType = "application/json";
                    var payload = new
                    {
                        status = report.Status.ToString(),
                        checks = report.Entries.Select(entry => new
                        {
                            name = entry.Key,
                            status = entry.Value.Status.ToString(),
                        }),
                    };
                    await context.Response.WriteAsJsonAsync(payload);
                }
            });
            return app;
        }
    }
}
