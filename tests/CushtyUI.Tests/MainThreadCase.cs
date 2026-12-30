using System.Diagnostics;

namespace CushtyUI.Tests;

/// <summary>
/// A case that needs a real window's loop on the main thread, which AppKit asks for and the test runner keeps: the
/// test starts this executable again, and the case runs there, on the thread that runs Main, as the module loads. The
/// module is still loading while it runs, so a case keeps what it does to that thread: another one that comes to the
/// tests' code may wait for it for good.
/// </summary>
internal static class MainThreadCase
{
    private const string Variable = "CUSHTY_TEST_MAIN_THREAD_CASE";

    /// <summary>The case this process was started for; null in the test runner's own.</summary>
    internal static string? Asked { get; } = Environment.GetEnvironmentVariable(Variable);

    /// <summary>Runs <paramref name="run"/> and ends the process with its exit code, if it's the case asked for.
    /// </summary>
    internal static void Answer(string name, Func<int> run)
    {
        if (Asked == name)
        {
            Environment.Exit(run());
        }
    }

    /// <summary>Runs the case in a process of its own: whether it ended by itself in time, well, and what it printed.
    /// </summary>
    internal static async Task<(bool Ended, string Printed)> Run(string name, double seconds)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.Environment[Variable] = name;
        using Process process = Process.Start(start)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> errors = process.StandardError.ReadToEndAsync();
        bool inTime = true;
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        try
        {
            await process.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException)
        {
            inTime = false;
            process.Kill(true);
            await process.WaitForExitAsync();
        }

        string printed = await output + await errors;
        Console.WriteLine(printed);
        return (inTime && process.ExitCode == 0, printed);
    }
}
