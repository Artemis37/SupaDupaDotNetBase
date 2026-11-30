using System.Diagnostics;

namespace Database.Seeder;

/// <summary>Thread-safe console output with the elapsed time, since several databases are written in parallel.</summary>
internal static class Log
{
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static readonly object Gate = new();

    public static void Info(string label, string message) => Write(label, message, null);

    public static void Warn(string label, string message) => Write(label, message, ConsoleColor.Yellow);

    public static void Error(string label, string message) => Write(label, message, ConsoleColor.Red);

    private static void Write(string label, string message, ConsoleColor? color)
    {
        lock (Gate)
        {
            if (color.HasValue) Console.ForegroundColor = color.Value;
            Console.WriteLine($"[{Clock.Elapsed:hh\\:mm\\:ss}] {label,-14} {message}");
            if (color.HasValue) Console.ResetColor();
        }
    }
}
