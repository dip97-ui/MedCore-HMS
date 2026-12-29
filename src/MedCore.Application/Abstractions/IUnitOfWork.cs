using System.Data;

namespace MedCore.Application.Abstractions;

public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken ct = default);

    /// <summary>
    /// Runs the work inside a database transaction. The repository pattern hides
    /// EF Core, so transaction scope is expressed here rather than leaking
    /// DbContext/DbTransaction into services.
    /// </summary>
    Task<T> ExecuteInTransactionAsync<T>(
        Func<Task<T>> work,
        IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
        CancellationToken ct = default);

    Task ExecuteInTransactionAsync(
        Func<Task> work,
        IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
        CancellationToken ct = default);
}

/// <summary>
/// Translates provider specific failures into facts the application cares about.
/// </summary>
public interface IDbExceptionTranslator
{
    bool IsUniqueViolation(Exception exception);
    bool IsConcurrencyConflict(Exception exception);
}
