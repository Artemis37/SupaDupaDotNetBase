using System.Text.Json;
using Microsoft.Extensions.Options;
using Shared.Web.Extensions;

namespace LoadTest.Api.Services;

/// <summary>Keeps the latest load tests, one JSON file each.</summary>
// @ADR-admin-load-test-007 — files, because both database servers are part of what is being tested.
public sealed class LoadTestStore
{
    private const int Kept = 10;

    private readonly Lock _lock = new();
    private readonly string _folder;
    private readonly SortedDictionary<int, LoadTestRecord> _tests = new();

    public LoadTestStore(IOptions<LoadTestOptions> options, ILogger<LoadTestStore> logger)
    {
        _folder = options.Value.DataPath;
        Directory.CreateDirectory(_folder);
        foreach (var file in Directory.GetFiles(_folder, "*.json"))
        {
            try
            {
                var test = JsonSerializer.Deserialize<LoadTestRecord>(File.ReadAllText(file), ServiceDefaultsExtensions.JsonOptions)!;
                _tests[test.Id] = test;
            }
            catch (JsonException ex)
            {
                // For example empty after a power cut. One lost result is better than a service that can't start.
                logger.LogWarning(ex, "Skipped {File}: it can't be read", file);
            }
        }
    }

    /// <summary>Newest first.</summary>
    public IReadOnlyList<LoadTestRecord> All
    {
        get { lock (_lock) { return _tests.Values.Reverse().ToList(); } }
    }

    public LoadTestRecord? Active => All.FirstOrDefault(t => t.IsActive);

    public LoadTestRecord Add(LoadTestRecord test)
    {
        lock (_lock)
        {
            test = test with { Id = _tests.Count == 0 ? 1 : _tests.Keys.Max() + 1 };
            Write(test);
            return test;
        }
    }

    public void Update(LoadTestRecord test)
    {
        lock (_lock)
        {
            Write(test);

            // @BR-admin-load-test-027 — an 11th finished test pushes out the oldest.
            var finished = _tests.Values.Where(t => !t.IsActive).ToList();
            foreach (var old in finished.Take(finished.Count - Kept))
            {
                _tests.Remove(old.Id);
                File.Delete(PathOf(old.Id));
            }
        }
    }

    private void Write(LoadTestRecord test)
    {
        // Written next to the target first, so a crash halfway never leaves half a file.
        var temporary = PathOf(test.Id) + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(test, ServiceDefaultsExtensions.JsonOptions));
        File.Move(temporary, PathOf(test.Id), overwrite: true);
        _tests[test.Id] = test;
    }

    private string PathOf(int id) => Path.Combine(_folder, $"{id}.json");
}
