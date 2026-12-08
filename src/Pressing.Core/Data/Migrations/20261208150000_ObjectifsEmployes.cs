using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pressing.Core.Data.Migrations
{
    /// <summary>Objectifs mensuels par employé : dépôts et chiffre d'affaires (0 = aucun objectif).</summary>
    public partial class ObjectifsEmployes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MonthlyOrderTarget",
                table: "StaffUsers",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<long>(
                name: "MonthlySalesTarget",
                table: "StaffUsers",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "MonthlyOrderTarget", table: "StaffUsers");
            migrationBuilder.DropColumn(name: "MonthlySalesTarget", table: "StaffUsers");
        }
    }
}
