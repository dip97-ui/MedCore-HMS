using System.Data;
using MedCore.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace MedCore.Infrastructure.Persistence;

public class UnitOfWork(MedCoreDbContext db) : IUnitOfWork
{
    public Task<int> SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);

    public async Task<T> ExecuteInTransactionAsync<T>(
        Func<Task<T>> work,
        IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
        CancellationToken ct = default)
    {
        // SQLite (used by the test suite) has no real isolation levels; it
        // serialises writers anyway, so the level is simply not requested there.
        var supportsIsolation = db.Database.IsSqlServer();
        await using var transaction = supportsIsolation
            ? await db.Database.BeginTransactionAsync(isolationLevel, ct)
            : await db.Database.BeginTransactionAsync(ct);

        var result = await work();
        await transaction.CommitAsync(ct);
        return result;
    }

    public Task ExecuteInTransactionAsync(
        Func<Task> work,
        IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
        CancellationToken ct = default) =>
        ExecuteInTransactionAsync(async () =>
        {
            await work();
            return true;
        }, isolationLevel, ct);
}

/// <summary>
/// Recognises SQL Server duplicate key errors (2601/2627) and SQLite's
/// UNIQUE constraint failure so the application can answer with a domain code.
/// </summary>
public class DbExceptionTranslator : IDbExceptionTranslator
{
    public bool IsUniqueViolation(Exception exception)
    {
        var current = exception;
        while (current is not null)
        {
            var name = current.GetType().Name;
            if (name == "SqlException" && current.Message.Contains("duplicate key", StringComparison.OrdinalIgnoreCase)) return true;
            if (name == "SqliteException" && current.Message.Contains("UNIQUE constraint failed", StringComparison.OrdinalIgnoreCase)) return true;
            if (current is DbUpdateException && current.InnerException is null && current.Message.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase)) return true;
            current = current.InnerException;
        }
        return false;
    }

    public bool IsConcurrencyConflict(Exception exception) =>
        exception is DbUpdateConcurrencyException;
}
