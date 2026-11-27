using System.ComponentModel.DataAnnotations;

namespace Shared.Infrastructure.Sharding;

public class ShardingOptions : IValidatableObject
{
    public const string SectionName = "Sharding";

    /// <summary>How many points each shard gets on the hash ring. More points = smoother distribution.</summary>
    [Range(1, 10_000)]
    public int VirtualNodesPerShard { get; set; } = 150;

    public List<ShardNode> Shards { get; set; } = new();

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Shards.Count == 0)
        {
            yield return new ValidationResult("At least one shard must be configured.", new[] { nameof(Shards) });
        }

        foreach (var shard in Shards)
        {
            if (string.IsNullOrWhiteSpace(shard.Name))
                yield return new ValidationResult("Every shard needs a Name.", new[] { nameof(Shards) });

            if (string.IsNullOrWhiteSpace(shard.ConnectionString))
                yield return new ValidationResult($"Shard '{shard.Name}' needs a ConnectionString.", new[] { nameof(Shards) });
        }

        foreach (var duplicate in Shards.GroupBy(s => s.Name).Where(g => g.Count() > 1))
        {
            yield return new ValidationResult($"Shard name '{duplicate.Key}' is used more than once.", new[] { nameof(Shards) });
        }
    }
}

public class ShardNode
{
    /// <summary>
    /// Stable shard name. It is what gets hashed onto the ring, so renaming a shard moves its keys.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    public string ConnectionString { get; set; } = string.Empty;
}
