using Microsoft.Extensions.Options;

namespace Shared.Infrastructure.Sharding;

public interface IShardResolver
{
    IReadOnlyList<ShardNode> AllShards { get; }

    ShardNode Resolve(Guid tenantId);
}

/// <summary>
/// Maps a tenant to its shard with a consistent-hash ring. No lookup table / master database is needed:
/// the shard is computed from the tenant id every time.
/// </summary>
public sealed class ShardResolver : IShardResolver
{
    private readonly ConsistentHashRing<ShardNode> _ring;

    public ShardResolver(IOptions<ShardingOptions> options)
    {
        var settings = options.Value;
        _ring = new ConsistentHashRing<ShardNode>(settings.Shards, shard => shard.Name, settings.VirtualNodesPerShard);
    }

    public IReadOnlyList<ShardNode> AllShards => _ring.Nodes;

    public ShardNode Resolve(Guid tenantId)
    {
        return _ring.GetNode(tenantId.ToString("D"));
    }
}
