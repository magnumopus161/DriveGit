using ConsoleAppFramework;
using DriveGit.Core;
using Spectre.Console;

namespace DriveGit.Commands;

/// <summary>Manage the configured remote (currently a single remote named origin).</summary>
public static class RemoteCommands
{
    /// <param name="path">-p, Repository folder. Defaults to current folder.</param>
    /// <param name="verbose">-v, Show remote URLs.</param>
    /// <param name="subcommand">Subcommand: add, remove, or set-url.</param>
    /// <param name="args">Subcommand arguments (name and URL where required).</param>
    public static int Remote(
        string path = ".",
        bool verbose = false,
        [Argument] string? subcommand = null,
        [Argument] params string[] args)
    {
        var root = Path.GetFullPath(path);
        var driveGitDir = Path.Combine(root, ".drivegit");
        if (!Directory.Exists(driveGitDir))
        {
            AnsiConsole.MarkupLine($"[red]No DriveGit repository found in {Markup.Escape(root)}[/]");
            return 1;
        }

        try
        {
            var config = RepositoryConfig.Load(driveGitDir);
            var action = (subcommand ?? string.Empty).Trim().ToLowerInvariant();
            switch (action)
            {
                case "":
                    return ListRemote(config, verbose);
                case "add":
                    return AddRemote(config, driveGitDir, args);
                case "remove":
                    return RemoveRemote(config, driveGitDir, args);
                case "set-url":
                    return SetRemoteUrl(config, driveGitDir, args);
                default:
                    AnsiConsole.MarkupLine($"[red]Unknown remote subcommand '{Markup.Escape(action)}'. Use add, remove, or set-url.[/]");
                    return 1;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            AnsiConsole.MarkupLine($"[red]Failed to update remote: {Markup.Escape(ex.Message)}[/]");
            return 1;
        }
    }

    private static int ListRemote(RepositoryConfig config, bool verbose)
    {
        var remote = RemoteUrl.FromConfig(config);
        if (remote is null)
        {
            AnsiConsole.MarkupLine("[yellow]No remote configured. Add one with: drivegit remote add origin drive:<folder-name>[/]");
            return 1;
        }

        if (verbose)
        {
            AnsiConsole.WriteLine($"origin  {remote.CanonicalUrl} (push)");
            AnsiConsole.WriteLine($"origin  {remote.CanonicalUrl} (pull)");
        }
        else
        {
            AnsiConsole.WriteLine("origin");
        }

        return 0;
    }

    private static int AddRemote(RepositoryConfig config, string driveGitDir, string[] args)
    {
        if (args.Length != 2)
        {
            AnsiConsole.MarkupLine("[red]Usage: drivegit remote add <name> <url>[/]");
            return 1;
        }

        if (!IsOrigin(args[0]))
        {
            return 1;
        }

        if (RemoteUrl.FromConfig(config) is not null)
        {
            AnsiConsole.MarkupLine("[red]Remote 'origin' already exists. Use 'drivegit remote set-url origin <url>' to change it.[/]");
            return 1;
        }

        if (!TryParseRemoteUrl(args[1], out var remote))
        {
            return 1;
        }

        config.WithRemote(remote!).Save(driveGitDir);
        AnsiConsole.MarkupLine($"[green]Added remote 'origin' ({Markup.Escape(remote!.CanonicalUrl)})[/]");
        return 0;
    }

    private static int RemoveRemote(RepositoryConfig config, string driveGitDir, string[] args)
    {
        if (args.Length != 1)
        {
            AnsiConsole.MarkupLine("[red]Usage: drivegit remote remove <name>[/]");
            return 1;
        }

        if (!IsOrigin(args[0]))
        {
            return 1;
        }

        if (RemoteUrl.FromConfig(config) is null)
        {
            AnsiConsole.MarkupLine("[red]No remote named 'origin' is configured.[/]");
            return 1;
        }

        var cleared = config with
        {
            LocalRemotePath = null,
            RemoteFolderId = null,
            RemoteFolderName = null,
        };
        cleared.Save(driveGitDir);
        AnsiConsole.MarkupLine("[green]Removed remote 'origin'[/]");
        return 0;
    }

    private static int SetRemoteUrl(RepositoryConfig config, string driveGitDir, string[] args)
    {
        if (args.Length != 2)
        {
            AnsiConsole.MarkupLine("[red]Usage: drivegit remote set-url <name> <url>[/]");
            return 1;
        }

        if (!IsOrigin(args[0]))
        {
            return 1;
        }

        if (RemoteUrl.FromConfig(config) is null)
        {
            AnsiConsole.MarkupLine("[red]No remote named 'origin' is configured. Add it first with 'drivegit remote add'.[/]");
            return 1;
        }

        if (!TryParseRemoteUrl(args[1], out var remote))
        {
            return 1;
        }

        config.WithRemote(remote!).Save(driveGitDir);
        AnsiConsole.MarkupLine($"[green]Updated remote 'origin' ({Markup.Escape(remote!.CanonicalUrl)})[/]");
        return 0;
    }

    private static bool IsOrigin(string name)
    {
        if (name == "origin")
        {
            return true;
        }

        AnsiConsole.MarkupLine("[red]DriveGit currently supports a single remote named 'origin'.[/]");
        return false;
    }

    private static bool TryParseRemoteUrl(string value, out RemoteUrl? remote)
    {
        try
        {
            remote = RemoteUrl.Parse(value);
            return true;
        }
        catch (ArgumentException ex)
        {
            AnsiConsole.MarkupLine($"[red]{Markup.Escape(ex.Message)}[/]");
            remote = null;
            return false;
        }
    }
}
