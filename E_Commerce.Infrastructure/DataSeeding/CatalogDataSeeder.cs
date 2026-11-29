using E_Commerce.Domain.Common;
using E_Commerce.Domain.Contracts;
using E_Commerce.Domain.Entities.Orders;
using E_Commerce.Domain.Entities.Products;
using E_Commerce.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace E_Commerce.Infrastructure.DataSeeding
{
    internal class CatalogDataSeeder(StoreDbContext dbContext, ILogger<CatalogDataSeeder> logger) : IDataSeeder
    {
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

                var seedRoot = Path.Combine(AppContext.BaseDirectory, "DataSeed");

                await SeedIfEmptyAsync<ProductBrand, int>(seedRoot, "brands.json", ct);
                await SeedIfEmptyAsync<ProductType, int>(seedRoot, "types.json", ct);
                await SeedIfEmptyAsync<Product, int>(seedRoot, "products.json", ct);
                await SeedIfEmptyAsync<DeliveryMethod, int>(seedRoot, "delivery.json", ct);

                var result = await dbContext.SaveChangesAsync(ct);
                if (result > 0)
                    logger.LogInformation("{Rows} rows added", result);
                else
                    logger.LogInformation("Database already seeded");
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to seed catalog data");
                // A broken schema or seed must fail startup instead of leaving a half-working API.
                throw;
            }
        }

        private async Task SeedIfEmptyAsync<T, TKey>(string rootPath, string fileName, CancellationToken ct)
            where T : BaseEntity<TKey>
        {
            if (await dbContext.Set<T>().AnyAsync(ct))
            {
                logger.LogInformation("Table {Table} already seeded", typeof(T).Name);
                return;
            }

            var filePath = Path.Combine(rootPath, fileName);
            if (!File.Exists(filePath))
            {
                logger.LogWarning("Seed file {FileName} is missing", fileName);
                return;
            }

            using var fileStream = File.OpenRead(filePath);
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var items = await JsonSerializer.DeserializeAsync<List<T>>(fileStream, options, ct);

            if (items is { Count: > 0 })
                dbContext.Set<T>().AddRange(items);
        }
    }
}
