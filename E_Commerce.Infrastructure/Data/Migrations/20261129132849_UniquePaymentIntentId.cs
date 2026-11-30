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
            // Some local databases had the earlier AddColumn migration recorded in
            // __EFMigrationsHistory while the column itself was missing. Make this migration
            // self-healing so it works on both clean and partially-migrated databases.
            migrationBuilder.Sql(@"
IF COL_LENGTH(N'[Payments]', N'PaymentIntentId') IS NULL
    ALTER TABLE [Payments] ADD [PaymentIntentId] nvarchar(max) NULL;");

            // Old concurrent payment attempts may have written the same intent more than once.
            // Keep the most authoritative row and detach the duplicates before indexing.
            migrationBuilder.Sql(@"
UPDATE [Payments]
SET [PaymentIntentId] = NULL
WHERE [PaymentIntentId] IS NOT NULL AND LEN([PaymentIntentId]) > 200;

WITH Ranked AS (
    SELECT [Id],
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
