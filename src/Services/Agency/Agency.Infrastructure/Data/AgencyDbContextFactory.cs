using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Shared.Application.Security;
using Shared.Infrastructure.Data;
using Shared.Infrastructure.Sharding;

namespace Agency.Infrastructure.Data;

/// <summary>
/// Creates <see cref="AgencyDbContext"/> instances for a shard. The shard of a request is chosen
/// from the calling agency's id with the consistent-hash ring (<see cref="IShardResolver"/>).
/// </summary>
public sealed class AgencyDbContextFactory
{
    private readonly IShardResolver _shardResolver;
    private readonly DbProviderConfigurator _configureProvider;
    private readonly ILoggerFactory _loggerFactory;

    public AgencyDbContextFactory(IShardResolver shardResolver, DbProviderConfigurator configureProvider, ILoggerFactory loggerFactory)
    {
        _shardResolver = shardResolver;
        _configureProvider = configureProvider;
        _loggerFactory = loggerFactory;
    }

    public AgencyDbContext CreateForAgency(Guid agencyId, ICurrentUser currentUser)
    {
        return Create(_shardResolver.Resolve(agencyId), currentUser);
    }

    public AgencyDbContext Create(ShardNode shard, ICurrentUser currentUser)
    {
        var builder = new DbContextOptionsBuilder<AgencyDbContext>();
        builder.UseLoggerFactory(_loggerFactory);
        _configureProvider(builder, shard.ConnectionString);

        return new AgencyDbContext(builder.Options, currentUser);
    }
}
