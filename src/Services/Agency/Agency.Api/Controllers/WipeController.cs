using Agency.Infrastructure.Data;
using Shared.Application.Security;
using Shared.Infrastructure.Data;
using Shared.Infrastructure.Sharding;
using Shared.Web.Controllers;

namespace Agency.Api.Controllers;

/// <summary>Wipes every shard, one after another.</summary>
public class WipeController : WipeControllerBase
{
    private readonly AgencyDbContextFactory _dbFactory;
    private readonly IShardResolver _shards;
    private readonly ICurrentUser _currentUser;
    private readonly DatabaseWiper _wipe;

    public WipeController(AgencyDbContextFactory dbFactory, IShardResolver shards, ICurrentUser currentUser, DatabaseWiper wipe)
    {
        _dbFactory = dbFactory;
        _shards = shards;
        _currentUser = currentUser;
        _wipe = wipe;
    }

    protected override async Task WipeAsync()
    {
        foreach (var shard in _shards.AllShards)
        {
            await using var db = _dbFactory.Create(shard, _currentUser);
            await _wipe(db);
        }
    }
}
