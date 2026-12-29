namespace MedCore.Application.Repositories;

/// <summary>
/// The write/read surface every aggregate repository shares. Reads are exposed
/// as IQueryable so a service can compose filters, projections and paging
/// without the repository growing a method per screen.
/// </summary>
public interface IRepository<TEntity> where TEntity : class
{
    IQueryable<TEntity> Query();

    Task<TEntity?> FindAsync(Guid id, CancellationToken ct = default);

    Task AddAsync(TEntity entity, CancellationToken ct = default);

    void Update(TEntity entity);

    void Remove(TEntity entity);
}
