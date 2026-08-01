using Microsoft.EntityFrameworkCore;
using Verus.Companies.Domain.Entities;

namespace Verus.Companies.Infrastructure.Persistence;

/// <summary>
/// The EF Core context. It lives in Infrastructure and is never referenced by the
/// Application or Domain layers — those depend on <c>ICompanyRepository</c> and
/// <c>IUnitOfWork</c> instead, which is what keeps EF a replaceable detail.
/// </summary>
public sealed class CompaniesDbContext : DbContext
{
    public CompaniesDbContext(DbContextOptions<CompaniesDbContext> options)
        : base(options)
    {
    }

    public DbSet<Company> Companies => Set<Company>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Configurations are discovered from this assembly rather than written
        // inline, so each aggregate's mapping stays in its own file.
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CompaniesDbContext).Assembly);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);

        // SQLite has no native DateTimeOffset; a consistent conversion avoids
        // provider-specific surprises when the store is switched.
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<DateTimeOffsetConverter>();
    }
}
