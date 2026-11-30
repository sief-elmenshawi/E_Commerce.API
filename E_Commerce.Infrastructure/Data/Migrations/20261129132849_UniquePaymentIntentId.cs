using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace E_Commerce.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class UniquePaymentIntentId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Old concurrent payment attempts may have written the same intent more than once.
            // Keep the most authoritative row and detach the duplicates before indexing.
            // The CTE must project PaymentIntentId itself: SQL Server cannot update a column
            // through a CTE unless that column is part of the CTE result set.
            migrationBuilder.Sql(@"
UPDATE [Payments]
SET [PaymentIntentId] = NULL
WHERE [PaymentIntentId] IS NOT NULL AND LEN([PaymentIntentId]) > 200;

WITH Ranked AS (
    SELECT [Id],
           [PaymentIntentId],
           ROW_NUMBER() OVER (
               PARTITION BY [PaymentIntentId]
               ORDER BY CASE [Status]
                            WHEN 'Succeeded' THEN 0
                            WHEN 'RequiresReview' THEN 1
                            WHEN 'Pending' THEN 2
                            ELSE 3
                        END,
                        [CreatedAt] DESC,
                        [Id] DESC) AS Rank
    FROM [Payments]
    WHERE [PaymentIntentId] IS NOT NULL
)
UPDATE Ranked SET [PaymentIntentId] = NULL WHERE Rank > 1;");

            migrationBuilder.AlterColumn<string>(
                name: "PaymentIntentId",
                table: "Payments",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(max)",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Payments_PaymentIntentId",
                table: "Payments",
                column: "PaymentIntentId",
                unique: true,
                filter: "[PaymentIntentId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Payments_PaymentIntentId",
                table: "Payments");

            migrationBuilder.AlterColumn<string>(
                name: "PaymentIntentId",
                table: "Payments",
                type: "nvarchar(max)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(200)",
                oldMaxLength: 200,
                oldNullable: true);
        }
    }
}
