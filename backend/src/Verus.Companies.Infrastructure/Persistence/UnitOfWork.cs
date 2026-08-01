using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Verus.Companies.Application.Ports;

namespace Verus.Companies.Infrastructure.Persistence;

/// <summary>
/// EF Core adapter for <see cref="IUnitOfWork"/>. The DbContext already implements
/// the pattern — this type exposes it through the application's own interface so
/// that nothing above Infrastructure has to reference EF Core to commit work.
/// </summary>
public sealed class UnitOfWork : IUnitOfWork
{
    private readonly CompaniesDbContext _context;
    private readonly ILogger<UnitOfWork> _logger;

    public UnitOfWork(
        CompaniesDbContext context,
        ICompanyRepository companyRepository,
        ILogger<UnitOfWork> logger)
    {
        _context = context;
        Companies = companyRepository;
        _logger = logger;
    }

    /// <summary>
    /// Injected rather than constructed here so both share the same scoped
    /// DbContext, and so the repository can be substituted in tests.
    /// </summary>
    public ICompanyRepository Companies { get; }

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var affected = await _context
            .SaveChangesAsync(cancellationToken)
            .ConfigureAwait(false);

        _logger.LogDebug("Unit of work committed {AffectedRows} change(s)", affected);

        return affected;
    }

    public async Task<IAsyncDisposable> BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        // The in-memory provider has no transaction support. Rather than throw and
        // make callers branch on the provider, hand back a no-op scope — but say so
        // in the log, so nobody assumes rollback protection they do not have.
        if (_context.Database.IsInMemory())
        {
            _logger.LogDebug("In-memory provider in use; transaction scope is a no-op.");
            return NullTransaction.Instance;
        }

        var transaction = await _context.Database
            .BeginTransactionAsync(cancellationToken)
            .ConfigureAwait(false);

        return new TransactionScope(transaction, _logger);
    }

    /// <summary>Commits on clean disposal, rolls back if disposed after a failure.</summary>
    private sealed class TransactionScope : IAsyncDisposable
    {
        private readonly IDbContextTransaction _transaction;
        private readonly ILogger _logger;

        public TransactionScope(IDbContextTransaction transaction, ILogger logger)
        {
            _transaction = transaction;
            _logger = logger;
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                await _transaction.CommitAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Transaction commit failed; rolling back.");
                await _transaction.RollbackAsync().ConfigureAwait(false);
                throw;
            }
            finally
            {
                await _transaction.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private sealed class NullTransaction : IAsyncDisposable
    {
        public static readonly NullTransaction Instance = new();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
