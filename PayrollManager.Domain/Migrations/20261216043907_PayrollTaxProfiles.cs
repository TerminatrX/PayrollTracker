using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PayrollManager.Domain.Migrations
{
    /// <inheritdoc />
    public partial class PayrollTaxProfiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "StatementSnapshot",
                table: "PayStubs",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "BirthYear",
                table: "Employees",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "IlExtraWithholding",
                table: "Employees",
                type: "TEXT",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateTime>(
                name: "IlReciprocityFrom",
                table: "Employees",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PreTaxCatchUpYear",
                table: "Employees",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WorkState",
                table: "Employees",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "SuiRateYear",
                table: "CompanySettings",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "StatementSnapshot",
                table: "PayStubs");

            migrationBuilder.DropColumn(
                name: "BirthYear",
                table: "Employees");

            migrationBuilder.DropColumn(
                name: "IlExtraWithholding",
                table: "Employees");

            migrationBuilder.DropColumn(
                name: "IlReciprocityFrom",
                table: "Employees");

            migrationBuilder.DropColumn(
                name: "PreTaxCatchUpYear",
                table: "Employees");

            migrationBuilder.DropColumn(
                name: "WorkState",
                table: "Employees");

            migrationBuilder.DropColumn(
                name: "SuiRateYear",
                table: "CompanySettings");
        }
    }
}
