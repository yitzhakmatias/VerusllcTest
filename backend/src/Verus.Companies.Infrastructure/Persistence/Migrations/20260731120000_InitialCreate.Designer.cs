using System;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Verus.Companies.Infrastructure.Persistence;

#nullable disable

namespace Verus.Companies.Infrastructure.Persistence.Migrations;

/// <summary>
/// Design-time metadata for <see cref="InitialCreate"/>. The <c>[Migration]</c>
/// attribute supplies the migration id that EF records in the history table.
/// </summary>
[DbContext(typeof(CompaniesDbContext))]
[Migration("20260731120000_InitialCreate")]
partial class InitialCreate
{
    protected override void BuildTargetModel(ModelBuilder modelBuilder)
    {
        modelBuilder.HasAnnotation("ProductVersion", "10.0.0");

        modelBuilder.Entity("Verus.Companies.Domain.Entities.Company", b =>
        {
            b.Property<Guid>("Id")
                .ValueGeneratedNever()
                .HasColumnType("uniqueidentifier");

            b.Property<DateTime>("CreatedAtUtc")
                .HasColumnType("datetime2");

            b.Property<string>("Name")
                .IsRequired()
                .HasMaxLength(200)
                .HasColumnType("nvarchar(200)")
                .HasColumnName("Name");

            b.Property<string>("NormalizedName")
                .IsRequired()
                .HasMaxLength(200)
                .HasColumnType("nvarchar(200)");

            b.Property<string>("RegistrableDomain")
                .IsRequired()
                .HasMaxLength(255)
                .HasColumnType("nvarchar(255)");

            b.Property<double>("RelevanceScore")
                .HasColumnType("float");

            b.Property<DateTime>("UpdatedAtUtc")
                .HasColumnType("datetime2");

            b.Property<string>("Website")
                .IsRequired()
                .HasMaxLength(2048)
                .HasColumnType("nvarchar(2048)")
                .HasColumnName("WebsiteUrl");

            b.HasKey("Id");

            b.HasIndex("NormalizedName")
                .HasDatabaseName("IX_Companies_NormalizedName");

            b.HasIndex("RegistrableDomain")
                .IsUnique()
                .HasDatabaseName("IX_Companies_RegistrableDomain");

            b.HasIndex("RelevanceScore")
                .HasDatabaseName("IX_Companies_RelevanceScore");

            b.ToTable("Companies", (string)null);
        });
    }
}
