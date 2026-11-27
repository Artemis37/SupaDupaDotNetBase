using Microsoft.EntityFrameworkCore;
using Shared.Application.Interfaces;

namespace Shared.Infrastructure.Data
{
    public abstract class EfRepository<TEntity, TContext> : IRepository<TEntity>
        where TEntity : class
        where TContext : DbContext
    {
        protected EfRepository(TContext context)
        {
            Context = context;
        }

        protected TContext Context { get; }

        protected DbSet<TEntity> Set => Context.Set<TEntity>();

        public virtual async Task<TEntity?> GetByIdAsync(object id)
        {
            return await Set.FindAsync(id);
        }

        public virtual async Task<TEntity> AddAsync(TEntity entity)
        {
            await Set.AddAsync(entity);
            return entity;
        }

        public virtual Task UpdateAsync(TEntity entity)
        {
            Set.Update(entity);
            return Task.CompletedTask;
        }

        public virtual Task DeleteAsync(TEntity entity)
        {
            Set.Remove(entity);
            return Task.CompletedTask;
        }

        public virtual Task<int> SaveChangesAsync()
        {
            return Context.SaveChangesAsync();
        }
    }
}
