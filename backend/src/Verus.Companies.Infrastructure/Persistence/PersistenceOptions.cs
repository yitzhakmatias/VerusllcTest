namespace Verus.Companies.Infrastructure.Persistence;

/// <summary>Which storage adapter to activate at startup.</summary>
public enum PersistenceProvider
{
    /// <summary>
    /// EF Core in-memory provider. The default, because the exercise specifies
    /// in-memory storage with no database.
    /// </summary>
    InMemory,

    /// <summary>SQLite via a real relational provider and real migrations.</summary>
    Sqlite,

    /// <summary>SQL Server via a real relational provider and real migrations.</summary>
    SqlServer
}

/// <summary>
/// Persistence configuration. The point of this type is that switching from the
/// in-memory store to a real database is a configuration change, not a code change:
/// the repository, the unit of work and every consumer above them are untouched.
/// </summary>
public sealed class PersistenceOptions
{
    public const string SectionName = "Persistence";

    public PersistenceProvider Provider { get; set; } = PersistenceProvider.InMemory;

    /// <summary>Ignored when <see cref="Provider"/> is <see cref="PersistenceProvider.InMemory"/>.</summary>
    public string? ConnectionString { get; set; }

    /// <summary>Name of the in-memory database instance; distinct names give isolated stores.</summary>
    public string InMemoryDatabaseName { get; set; } = "verus-companies";

    /// <summary>Applies pending migrations on startup. Convenient for demos; usually off in production.</summary>
    public bool ApplyMigrationsOnStartup { get; set; } = true;

    /// <summary>Inserts a handful of example companies on startup so the UI is not empty on first run.</summary>
    public bool SeedSampleData { get; set; } = true;
}
