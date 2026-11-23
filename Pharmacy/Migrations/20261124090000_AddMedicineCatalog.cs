using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Pharmacy.Context;

#nullable disable

namespace Pharmacy.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(PharmacyDbContext))]
    [Migration("20261124090000_AddMedicineCatalog")]
    public partial class AddMedicineCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Manufacturers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Manufacturers", x => x.Id);
                });

            migrationBuilder.AddColumn<string>(name: "Barcode", table: "medicines", type: "nvarchar(50)", maxLength: 50, nullable: true);
            migrationBuilder.AddColumn<string>(name: "DosageForm", table: "medicines", type: "nvarchar(50)", maxLength: 50, nullable: true);
            migrationBuilder.AddColumn<string>(name: "GenericName", table: "medicines", type: "nvarchar(200)", maxLength: 200, nullable: true);
            migrationBuilder.AddColumn<bool>(name: "IsActive", table: "medicines", type: "bit", nullable: false, defaultValue: true);
            migrationBuilder.AddColumn<int>(name: "ManufacturerId", table: "medicines", type: "int", nullable: true);
            migrationBuilder.AddColumn<string>(name: "PackSize", table: "medicines", type: "nvarchar(50)", maxLength: 50, nullable: true);
            migrationBuilder.AddColumn<string>(name: "Strength", table: "medicines", type: "nvarchar(50)", maxLength: 50, nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_medicines_Barcode",
                table: "medicines",
                column: "Barcode",
                unique: true,
                filter: "[Barcode] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_medicines_ManufacturerId",
                table: "medicines",
                column: "ManufacturerId");

            migrationBuilder.CreateIndex(
                name: "IX_Manufacturers_Name",
                table: "Manufacturers",
                column: "Name",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_medicines_Manufacturers_ManufacturerId",
                table: "medicines",
                column: "ManufacturerId",
                principalTable: "Manufacturers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(name: "FK_medicines_Manufacturers_ManufacturerId", table: "medicines");
            migrationBuilder.DropIndex(name: "IX_medicines_Barcode", table: "medicines");
            migrationBuilder.DropIndex(name: "IX_medicines_ManufacturerId", table: "medicines");
            migrationBuilder.DropTable(name: "Manufacturers");

            migrationBuilder.DropColumn(name: "Barcode", table: "medicines");
            migrationBuilder.DropColumn(name: "DosageForm", table: "medicines");
            migrationBuilder.DropColumn(name: "GenericName", table: "medicines");
            migrationBuilder.DropColumn(name: "IsActive", table: "medicines");
            migrationBuilder.DropColumn(name: "ManufacturerId", table: "medicines");
            migrationBuilder.DropColumn(name: "PackSize", table: "medicines");
            migrationBuilder.DropColumn(name: "Strength", table: "medicines");
        }
    }
}
