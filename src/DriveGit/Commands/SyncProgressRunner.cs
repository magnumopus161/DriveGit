using DriveGit.Core;
using Spectre.Console;

namespace DriveGit.Commands;

/// <summary>
/// Runs a sync operation with a live Spectre progress bar in interactive
/// terminals, and falls back to plain per-file lines when output is redirected.
/// </summary>
internal static class SyncProgressRunner
{
    public static async Task<T> RunAsync<T>(
        string label,
        Func<IProgress<SyncProgress>, Task<T>> operation)
    {
        if (!AnsiConsole.Profile.Capabilities.Interactive)
        {
            return await operation(new ConsoleProgress());
        }

        T result = default!;
        await AnsiConsole.Progress()
            .AutoClear(true)
            .Columns(
                new TaskDescriptionColumn(),
                new ProgressBarColumn(),
                new PercentageColumn(),
                new SpinnerColumn())
            .StartAsync(async context =>
            {
                var task = context.AddTask($"[green]{Markup.Escape(label)}[/]", maxValue: 1);
                result = await operation(new SpectreProgress(task));
                task.Value = task.MaxValue;
            });
        return result;
    }

    private sealed class SpectreProgress : IProgress<SyncProgress>
    {
        private readonly ProgressTask _task;

        public SpectreProgress(ProgressTask task)
        {
            _task = task;
        }

        public void Report(SyncProgress value)
        {
            _task.MaxValue = value.Total;
            _task.Value = value.Current;
            var direction = value.Direction == SyncDirection.Push ? "push" : "pull";
            _task.Description = $"[green]{direction}[/] {Markup.Escape(value.RelativePath)}";
        }
    }
}
