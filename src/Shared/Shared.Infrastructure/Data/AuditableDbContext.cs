using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage;
using Shared.Application.Interfaces;
using Shared.Application.Security;

namespace Shared.Infrastructure.Data
{
    /// <summary>
    /// Base DbContext for service databases:
    /// fills audit columns, turns deletes of <see cref="IAuditEntity"/> into soft deletes and
    /// applies a global "not deleted" query filter (combined with any filters added by derived contexts).
    /// </summary>
    public abstract class AuditableDbContext : DbContext, IUnitOfWork
    {
        private readonly ICurrentUser _currentUser;
        private IDbContextTransaction? _currentTransaction;

        protected AuditableDbContext(DbContextOptions options, ICurrentUser? currentUser)
            : base(options)
        {
            _currentUser = currentUser ?? AnonymousCurrentUser.Instance;
        }

        protected ICurrentUser CurrentUser => _currentUser;

        protected sealed override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            ConfigureModel(modelBuilder);
            ApplyQueryFilters(modelBuilder);
        }

        /// <summary>Configure entities here (instead of overriding OnModelCreating).</summary>
        protected abstract void ConfigureModel(ModelBuilder modelBuilder);

        /// <summary>
        /// Extra filter conditions for an entity type, AND-ed with the soft-delete filter.
        /// To depend on per-request state, reference a property of this context instance
        /// (<c>Expression.Property(Expression.Constant(this), ...)</c>) so EF re-evaluates it per context.
        /// </summary>
        protected virtual IEnumerable<Expression> GetAdditionalQueryFilters(Type clrType, ParameterExpression entity)
        {
            return Array.Empty<Expression>();
        }

        private void ApplyQueryFilters(ModelBuilder modelBuilder)
        {
            foreach (var entityType in modelBuilder.Model.GetEntityTypes().ToList())
            {
                if (entityType.IsOwned() || entityType.BaseType != null)
                {
                    continue;
                }

                var clrType = entityType.ClrType;
                var parameter = Expression.Parameter(clrType, "e");
                var filters = new List<Expression>();

                if (typeof(IAuditEntity).IsAssignableFrom(clrType))
                {
                    var isDeleted = Expression.Property(parameter, nameof(IAuditEntity.IsDeleted));
                    filters.Add(Expression.Equal(isDeleted, Expression.Constant(false)));
                }

                filters.AddRange(GetAdditionalQueryFilters(clrType, parameter));

                if (filters.Count == 0)
                {
                    continue;
                }

                var body = filters.Aggregate(Expression.AndAlso);
                modelBuilder.Entity(clrType).HasQueryFilter(Expression.Lambda(body, parameter));
            }
        }

        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            ApplyAuditRules();
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        {
            ApplyAuditRules();
            return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        private void ApplyAuditRules()
        {
            var accountId = _currentUser.AccountId;
            var now = DateTime.UtcNow;

            foreach (var entry in ChangeTracker.Entries())
            {
                if (entry.Entity is IAuditEntity auditEntity)
                {
                    ApplySoftDelete(entry, auditEntity, accountId, now);
                    ApplyAuditTracking(entry, auditEntity, accountId, now);
                }
            }
        }

        private static void ApplySoftDelete(EntityEntry entry, IAuditEntity auditEntity, int? accountId, DateTime now)
        {
            if (entry.State == EntityState.Deleted)
            {
                entry.State = EntityState.Modified;
                auditEntity.IsDeleted = true;
                auditEntity.UpdatedBy = accountId;
                auditEntity.UpdatedAt = now;
            }
        }

        private static void ApplyAuditTracking(EntityEntry entry, IAuditEntity auditEntity, int? accountId, DateTime now)
        {
            if (entry.State == EntityState.Added)
            {
                auditEntity.CreatedBy = accountId ?? auditEntity.CreatedBy;
                auditEntity.CreatedAt = now;
                auditEntity.IsDeleted = false;
            }
            else if (entry.State == EntityState.Modified)
            {
                auditEntity.UpdatedBy = accountId ?? auditEntity.UpdatedBy;
                auditEntity.UpdatedAt = now;
            }
        }

        public async Task BeginTransactionAsync()
        {
            if (_currentTransaction != null)
            {
                throw new InvalidOperationException("A transaction is already in progress.");
            }

            _currentTransaction = await Database.BeginTransactionAsync();
        }

        public async Task CommitTransactionAsync()
        {
            if (_currentTransaction == null)
            {
                throw new InvalidOperationException("No transaction in progress.");
            }

            try
            {
                await SaveChangesAsync();
                await _currentTransaction.CommitAsync();
            }
            catch
            {
                await RollbackTransactionAsync();
                throw;
            }
            finally
            {
                if (_currentTransaction != null)
                {
                    await _currentTransaction.DisposeAsync();
                    _currentTransaction = null;
                }
            }
        }

        public async Task RollbackTransactionAsync()
        {
            if (_currentTransaction == null)
            {
                throw new InvalidOperationException("No transaction in progress.");
            }

            try
            {
                await _currentTransaction.RollbackAsync();
            }
            finally
            {
                if (_currentTransaction != null)
                {
                    await _currentTransaction.DisposeAsync();
                    _currentTransaction = null;
                }
            }
        }
    }
}
