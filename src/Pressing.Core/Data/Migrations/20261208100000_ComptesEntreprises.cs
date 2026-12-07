using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Pressing.Core.Data.Migrations
{
    /// <summary>
    /// Comptes entreprises : comptes et factures groupées (nouvelles tables), rattachement des clients et dépôts
    /// sur compte (colonnes indexées ajoutées aux tables existantes, sans reconstruction).
    /// </summary>
    public partial class ComptesEntreprises : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "AccountDiscount",
                table: "Orders",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<int>(
                name: "CorporateAccountId",
                table: "Orders",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CorporateInvoiceId",
                table: "Orders",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CorporateAccountId",
                table: "Clients",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CorporateAccounts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    ContactName = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    Phone = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    Email = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    BillingAddress = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    TaxId = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    DiscountPercent = table.Column<long>(type: "INTEGER", nullable: false),
                    PaymentTermsDays = table.Column<int>(type: "INTEGER", nullable: false),
                    CreditLimit = table.Column<long>(type: "INTEGER", nullable: false),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    Notes = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CorporateAccounts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CorporateInvoices",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Number = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    CorporateAccountId = table.Column<int>(type: "INTEGER", nullable: false),
                    PeriodStart = table.Column<DateTime>(type: "TEXT", nullable: false),
                    PeriodEnd = table.Column<DateTime>(type: "TEXT", nullable: false),
                    IssuedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    DueDate = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Total = table.Column<long>(type: "INTEGER", nullable: false),
                    PaidAmount = table.Column<long>(type: "INTEGER", nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    PaidAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    CancelledAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Notes = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: true),
                    CreatedByStaffId = table.Column<int>(type: "INTEGER", nullable: true),
                    CreatedByName = table.Column<string>(type: "TEXT", maxLength: 4000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CorporateInvoices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CorporateInvoices_CorporateAccounts_CorporateAccountId",
                        column: x => x.CorporateAccountId,
                        principalTable: "CorporateAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Orders_CorporateAccountId",
                table: "Orders",
                column: "CorporateAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_Orders_CorporateInvoiceId",
                table: "Orders",
                column: "CorporateInvoiceId");

            migrationBuilder.CreateIndex(
                name: "IX_Clients_CorporateAccountId",
                table: "Clients",
                column: "CorporateAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_CorporateAccounts_Name",
                table: "CorporateAccounts",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CorporateInvoices_CorporateAccountId_IssuedAt",
                table: "CorporateInvoices",
                columns: new[] { "CorporateAccountId", "IssuedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_CorporateInvoices_Number",
                table: "CorporateInvoices",
                column: "Number",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CorporateInvoices");

            migrationBuilder.DropTable(
                name: "CorporateAccounts");

            migrationBuilder.DropIndex(
                name: "IX_Orders_CorporateAccountId",
                table: "Orders");

            migrationBuilder.DropIndex(
                name: "IX_Orders_CorporateInvoiceId",
                table: "Orders");

            migrationBuilder.DropIndex(
                name: "IX_Clients_CorporateAccountId",
                table: "Clients");

            migrationBuilder.DropColumn(
                name: "AccountDiscount",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "CorporateAccountId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "CorporateInvoiceId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "CorporateAccountId",
                table: "Clients");
        }
    }
}
