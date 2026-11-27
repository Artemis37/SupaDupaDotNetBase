namespace Shared.Application.Interfaces;

/// <summary>
/// Basic persistence operations shared by every repository.
/// </summary>
public interface IRepository<T> where T : class
{
    /// <summary>Finds an entity by primary key (honours global query filters such as soft delete).</summary>
    Task<T?> GetByIdAsync(object id);

    Task<T> AddAsync(T entity);

    Task UpdateAsync(T entity);

    /// <summary>Deletes an entity. Auditable entities are soft deleted.</summary>
    Task DeleteAsync(T entity);

    Task<int> SaveChangesAsync();
}
