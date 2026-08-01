namespace Verus.Companies.Application.Ports;

/// <summary>
/// Driven port that owns the transactional boundary. Repositories record intent;
/// nothing is durable until <see cref="SaveChangesAsync"/> is called. Keeping commit
/// out of the repository is what allows a single use case to touch several
/// aggregates and still commit atomically.
/// </summary>
public interface IUnitOfWork
{
    ICompanyRepository Companies { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Explicit transaction scope for multi-step use cases. The in-memory provider
    /// implements this as a no-op, which is deliberate: callers must not depend on
    /// rollback semantics that the configured store may not offer.
    /// </summary>
    Task<IAsyncDisposable> BeginTransactionAsync(CancellationToken cancellationToken = default);
}
