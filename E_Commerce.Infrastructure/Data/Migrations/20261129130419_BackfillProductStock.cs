using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace E_Commerce.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class BackfillProductStock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Existing databases got QuantityInStock with a default of 0. Give those rows
            // a sellable quantity so the purchase flow works immediately after upgrading.
            migrationBuilder.Sql(
                "UPDATE [Products] SET [QuantityInStock] = 50 WHERE [QuantityInStock] <= 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The previous stock values cannot be recovered.
        }
    }
}
