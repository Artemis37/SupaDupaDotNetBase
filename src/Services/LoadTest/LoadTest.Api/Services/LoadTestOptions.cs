namespace LoadTest.Api.Services;

public class LoadTestOptions
{
    public const string SectionName = "LoadTest";

    /// <summary>Folder with one JSON file per load test.</summary>
    public string DataPath { get; set; } = "/data";

    /// <summary>The repository's docker folder, which holds both stacks.</summary>
    public string StacksPath { get; set; } = "/stacks";

    /// <summary>Folder with load-test.js and stress.js.</summary>
    public string ScriptsPath { get; set; } = "/app/scripts";

    /// <summary>How often a running load test is checked.</summary>
    public TimeSpan MonitorInterval { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>How long the APIs get to answer after a restart.</summary>
    public TimeSpan AnswerWait { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>How long the load generator gets to stop before it is stopped by force.</summary>
    public TimeSpan StopWait { get; set; } = TimeSpan.FromSeconds(5);
}
