using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Verus.Companies.Domain.Entities;
using Verus.Companies.Domain.ValueObjects;

namespace Verus.Companies.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps the <see cref="Company"/> aggregate. The value objects are persisted through
/// converters, which lets the domain keep rich types while the table stays a plain
/// set of columns that any relational provider can handle.
/// </summary>
public sealed class CompanyConfiguration : IEntityTypeConfiguration<Company>
{
    public void Configure(EntityTypeBuilder<Company> builder)
    {
        builder.ToTable("Companies");

        builder.HasKey(c => c.Id);

        builder.Property(c => c.Id)
            .ValueGeneratedNever();

        // CompanyName round-trips through its single string value. Create() is not
        // used on the way back: data already in the store was validated on the way in,
        // and re-validating during materialisation would make a tightened rule
        // retroactively break the ability to read existing rows.
        // The explicit ValueComparer matters: for a converted reference type EF
        // otherwise falls back to reference equality, and a changed value object
        // would not be detected as a modification.
        builder.Property(c => c.Name)
            .HasConversion(
                name => name.Value,
                value => CompanyName.Create(value),
                new ValueComparer<CompanyName>(
                    (left, right) => left!.Value == right!.Value,
                    name => name.Value.GetHashCode(),
                    name => CompanyName.Create(name.Value)))
            .HasColumnName("Name")
            .HasMaxLength(CompanyName.MaxLength)
            .IsRequired();

        builder.Property(c => c.Website)
            .HasConversion(
                website => website.Value,
                value => WebsiteUrl.Create(value),
                new ValueComparer<WebsiteUrl>(
                    (left, right) => left!.Value == right!.Value,
                    website => website.Value.GetHashCode(),
                    website => WebsiteUrl.Create(website.Value)))
            .HasColumnName("WebsiteUrl")
            .HasMaxLength(WebsiteUrl.MaxLength)
            .IsRequired();

        builder.Property(c => c.NormalizedName)
            .HasMaxLength(CompanyName.MaxLength)
            .IsRequired();

        builder.Property(c => c.RegistrableDomain)
            .HasMaxLength(255)
            .IsRequired();

        builder.Property(c => c.RelevanceScore)
            .IsRequired();

        builder.Property(c => c.CreatedAtUtc)
            .IsRequired();

        builder.Property(c => c.UpdatedAtUtc)
            .IsRequired();

        // One company per site: enforced by the store as well as by the service,
        // so a race between two concurrent submissions cannot create a duplicate.
        builder.HasIndex(c => c.RegistrableDomain)
            .IsUnique()
            .HasDatabaseName("IX_Companies_RegistrableDomain");

        // Supports name search and name ordering without a table scan.
        builder.HasIndex(c => c.NormalizedName)
            .HasDatabaseName("IX_Companies_NormalizedName");

        // Supports the default relevance-ordered listing.
        builder.HasIndex(c => c.RelevanceScore)
            .HasDatabaseName("IX_Companies_RelevanceScore");
    }
}
