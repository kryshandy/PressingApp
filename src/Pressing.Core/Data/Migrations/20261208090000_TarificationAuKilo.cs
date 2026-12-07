using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pressing.Core.Data.Migrations
{
    /// <summary>Tarification au kilo : mode de facturation et poids minimum par catégorie, poids pesé et facturé par article.</summary>
    public partial class TarificationAuKilo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "MinimumKg",
                table: "Categories",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<string>(
                name: "PricingUnit",
                table: "Categories",
                type: "TEXT",
                maxLength: 20,
                nullable: false,
                defaultValue: "Piece");

            migrationBuilder.AddColumn<long>(
                name: "BilledWeightKg",
                table: "OrderItems",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "WeightKg",
                table: "OrderItems",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MinimumKg",
                table: "Categories");

            migrationBuilder.DropColumn(
                name: "PricingUnit",
                table: "Categories");

            migrationBuilder.DropColumn(
                name: "BilledWeightKg",
                table: "OrderItems");

            migrationBuilder.DropColumn(
                name: "WeightKg",
                table: "OrderItems");
        }
    }
}
