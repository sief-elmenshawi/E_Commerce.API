using System.Text.Json;
using Xunit;

namespace E_Commerce.Tests.DataSeed;

public class CatalogSeedTests
{
    [Fact]
    public void ProductsSeed_EveryProduct_HasPositiveStock()
    {
        var path = FindProductsSeedPath();
        using var document = JsonDocument.Parse(File.ReadAllText(path));

        var products = document.RootElement.EnumerateArray().ToList();
        Assert.NotEmpty(products);

        foreach (var product in products)
        {
            var name = product.TryGetProperty("Name", out var nameElement)
                ? nameElement.GetString()
                : "<unknown>";

            Assert.True(
                product.TryGetProperty("QuantityInStock", out var stock),
                $"Product '{name}' is missing QuantityInStock in products.json.");
            Assert.True(
                stock.GetInt32() > 0,
                $"Product '{name}' must have positive stock so orders can be created.");
        }
    }

    private static string FindProductsSeedPath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null &&
               !File.Exists(Path.Combine(directory.FullName, "E_Commerce.API.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return Path.Combine(directory.FullName, "E_Commerce.API", "DataSeed", "products.json");
    }
}
