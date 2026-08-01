using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verus.Companies.Infrastructure.Persistence.Migrations;

/// <summary>
/// Initial schema.
///
/// This migration is provider-agnostic: column types are declared through the CLR
/// type rather than pinned to a vendor-specific type name, so the same migration
/// applies against SQLite and SQL Server. It is ignored entirely when the in-memory
/// provider is selected, since that provider has no schema.
/// </summary>
public partial class InitialCreate : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Companies",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                Name = table.Column<string>(maxLength: 200, nullable: false),
                WebsiteUrl = table.Column<string>(maxLength: 2048, nullable: false),
                NormalizedName = table.Column<string>(maxLength: 200, nullable: false),
                RegistrableDomain = table.Column<string>(maxLength: 255, nullable: false),
                RelevanceScore = table.Column<double>(nullable: false),
                CreatedAtUtc = table.Column<DateTime>(nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Companies", x => x.Id);
            });

        // Enforces "one company per website" at the storage level, so two concurrent
        // submissions for the same domain cannot both pass the service-level check.
        migrationBuilder.CreateIndex(
            name: "IX_Companies_RegistrableDomain",
            table: "Companies",
            column: "RegistrableDomain",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Companies_NormalizedName",
            table: "Companies",
            column: "NormalizedName");

        migrationBuilder.CreateIndex(
            name: "IX_Companies_RelevanceScore",
            table: "Companies",
            column: "RelevanceScore");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "Companies");
    }
}
