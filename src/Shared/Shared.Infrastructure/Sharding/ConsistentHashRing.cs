using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Shared.Infrastructure.Sharding;

/// <summary>
/// Consistent-hash ring ("clockwise" sharding). Each node is placed on the ring many times
/// (virtual nodes); a key is hashed onto the ring and served by the first node found walking clockwise.
/// Adding or removing a node only moves the keys between it and its neighbours (~1/N of all keys).
/// </summary>
public sealed class ConsistentHashRing<TNode>
{
    private readonly ulong[] _positions;
    private readonly TNode[] _owners;

    public ConsistentHashRing(IEnumerable<TNode> nodes, Func<TNode, string> nodeKey, int virtualNodesPerNode)
    {
        if (virtualNodesPerNode < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(virtualNodesPerNode), "At least one virtual node per node is required.");
        }

        var nodeList = nodes.ToList();
        if (nodeList.Count == 0)
        {
            throw new ArgumentException("At least one node is required.", nameof(nodes));
        }

        var duplicateKey = nodeList.GroupBy(nodeKey).FirstOrDefault(g => g.Count() > 1)?.Key;
        if (duplicateKey != null)
        {
            throw new ArgumentException($"Node key '{duplicateKey}' is used more than once.", nameof(nodes));
        }

        var ring = new SortedDictionary<ulong, TNode>();
        foreach (var node in nodeList)
        {
            var key = nodeKey(node);
            for (int i = 0; i < virtualNodesPerNode; i++)
            {
                // A 64-bit collision is practically impossible; if it happens the first node keeps the point.
                ring.TryAdd(Hash($"{key}#{i}"), node);
            }
        }

        _positions = ring.Keys.ToArray();
        _owners = ring.Values.ToArray();
        Nodes = nodeList;
    }

    public IReadOnlyList<TNode> Nodes { get; }

    public TNode GetNode(string key)
    {
        ulong hash = Hash(key);

        int index = Array.BinarySearch(_positions, hash);
        if (index < 0)
        {
            // Not an exact hit: take the next point clockwise.
            index = ~index;
        }

        if (index == _positions.Length)
        {
            // Past the last point: wrap around to the start of the ring.
            index = 0;
        }

        return _owners[index];
    }

    /// <summary>
    /// Stable 64-bit hash (process-independent, unlike <see cref="string.GetHashCode()"/>).
    /// </summary>
    public static ulong Hash(string key)
    {
        Span<byte> digest = stackalloc byte[MD5.HashSizeInBytes];
        MD5.HashData(Encoding.UTF8.GetBytes(key), digest);
        return BinaryPrimitives.ReadUInt64BigEndian(digest);
    }
}
