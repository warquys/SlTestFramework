using System.Globalization;
using System.IO;
using System.Net.Http;
using SlTest.Tool;
using SlTest.Tool.Commands;
using Spectre.Console;
using Spectre.Console.Cli;

var app = new CommandApp();
app.Configure(config =>
{
    config.SetApplicationName("sltest");
    // The help is in English only: its titles too.
    config.SetApplicationCulture(CultureInfo.InvariantCulture);
    config.AddCommand<InstallCommand>("install")
        .WithDescription("Installs or updates the server and Anomaly, where the test projects look for them. The server comes from Steam: running it means accepting the EULA in its folder.")
        .WithExample("install")
        .WithExample("install", "--server", "C:\\scpsl-server")
        .WithExample("install", "--client", "C:\\scpsl-modded");
    config.AddCommand<PathsCommand>("paths").WithDescription("Shows what is installed, and where.");
    config.SetExceptionHandler((exception, _) =>
    {
        // What the user can act on is a sentence; the rest is a bug, with its stack trace.
        if (exception is InstallationException or HttpRequestException or IOException or CommandAppException)
            AnsiConsole.MarkupLineInterpolated($"[red]{exception.Message}[/]");
        else
            AnsiConsole.WriteException(exception, ExceptionFormats.ShortenPaths);
        return 1;
    });
});
return await app.RunAsync(args);
