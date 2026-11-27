using Microsoft.Extensions.Options;
using Shared.Infrastructure.Sharding;

namespace Shared.Tests.Sharding;

[TestFixture]
public class ConsistentHashRingTests
{
    private static readonly string[] Keys = Enumerable.Range(0, 20_000).Select(_ => Guid.NewGuid().ToString()).ToArray();

    private static ConsistentHashRing<string> Ring(params string[] nodes) => new(nodes, n => n, virtualNodesPerNode: 150);

    [Test]
    public void GetNode_IsDeterministic_AcrossRingInstances()
    {
        var first = Ring("shard-1", "shard-2", "shard-3");
        var second = Ring("shard-3", "shard-1", "shard-2");

        foreach (var key in Keys.Take(1000))
        {
            Assert.That(second.GetNode(key), Is.EqualTo(first.GetNode(key)));
        }
    }

    [Test]
    public void GetNode_SpreadsKeysEvenly()
    {
        var ring = Ring("shard-1", "shard-2", "shard-3", "shard-4");

        var counts = Keys.GroupBy(ring.GetNode).ToDictionary(g => g.Key, g => g.Count());

        Assert.That(counts.Keys, Is.EquivalentTo(new[] { "shard-1", "shard-2", "shard-3", "shard-4" }));
        foreach (var share in counts.Values.Select(c => (double)c / Keys.Length))
        {
            // Ideal is 25%; virtual nodes keep every shard close to it.
            Assert.That(share, Is.InRange(0.18, 0.32));
        }
    }

    [Test]
    public void AddingANode_OnlyMovesKeysToTheNewNode()
    {
        var before = Ring("shard-1", "shard-2", "shard-3");
        var after = Ring("shard-1", "shard-2", "shard-3", "shard-4");

        var moved = Keys.Where(k => before.GetNode(k) != after.GetNode(k)).ToList();

        Assert.That(moved.All(k => after.GetNode(k) == "shard-4"), Is.True, "Keys may only move to the new shard");
        // Roughly 1/4 of the keys should move (a modulo-N scheme would move ~3/4).
        Assert.That((double)moved.Count / Keys.Length, Is.InRange(0.15, 0.35));
    }

    [Test]
    public void RemovingANode_OnlyMovesThatNodesKeys()
    {
        var before = Ring("shard-1", "shard-2", "shard-3");
        var after = Ring("shard-1", "shard-2");

        foreach (var key in Keys.Where(k => before.GetNode(k) != "shard-3"))
        {
            Assert.That(after.GetNode(key), Is.EqualTo(before.GetNode(key)));
        }
    }

    [Test]
    public void SingleNode_ServesEveryKey()
    {
        var ring = Ring("only");

        Assert.That(Keys.Take(100).All(k => ring.GetNode(k) == "only"), Is.True);
    }

    [Test]
    public void Constructor_RejectsInvalidInput()
    {
        Assert.Throws<ArgumentException>(() => Ring());
        Assert.Throws<ArgumentException>(() => Ring("a", "a"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ConsistentHashRing<string>(new[] { "a" }, n => n, 0));
    }

    [Test]
    public void Hash_IsStable()
    {
        // The hash must never change between processes/versions, or agencies would move shards.
        // Pinned value: first 8 bytes (big-endian) of MD5("agency").
        Assert.That(ConsistentHashRing<string>.Hash("agency"), Is.EqualTo(ExpectedMd5Prefix("agency")));
        Assert.That(ConsistentHashRing<string>.Hash("agency"), Is.Not.EqualTo(ConsistentHashRing<string>.Hash("agency2")));
    }

    private static ulong ExpectedMd5Prefix(string key)
    {
        var digest = System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(key));
        return digest.Take(8).Aggregate(0UL, (acc, b) => (acc << 8) | b);
    }

    [Test]
    public void ShardResolver_MapsTenantsByShardName_RegardlessOfConfigurationOrder()
    {
        var shards = new[]
        {
            new ShardNode { Name = "agency-shard-1", ConnectionString = "a" },
            new ShardNode { Name = "agency-shard-2", ConnectionString = "b" }
        };

        var resolver = new ShardResolver(Options.Create(new ShardingOptions { Shards = shards.ToList() }));
        var reversed = new ShardResolver(Options.Create(new ShardingOptions { Shards = shards.Reverse().ToList() }));

        var tenants = Enumerable.Range(0, 200).Select(_ => Guid.NewGuid()).ToList();

        foreach (var tenant in tenants)
        {
            Assert.That(reversed.Resolve(tenant).Name, Is.EqualTo(resolver.Resolve(tenant).Name));
        }

        Assert.That(tenants.Select(t => resolver.Resolve(t).Name).Distinct().Count(), Is.EqualTo(2));
    }
}
