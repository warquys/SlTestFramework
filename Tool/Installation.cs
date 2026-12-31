using System;
using System.Diagnostics;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using Spectre.Console;

namespace SlTest.Tool;

internal sealed class InstallationException(string message) : Exception(message);

/// <summary>
/// The ~/.sltest folder: the server, Anomaly, and paths.props, which the test projects read.
/// </summary>
internal static class Installation
{
    #region Properties & Variables

    private const string ServerApp = "996560";
    private const int SteamCmdAttempts = 3;

    private static readonly string Home = Environment.GetEnvironmentVariable("SLTEST_HOME")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".sltest");

    private static readonly string PathsFile = Path.Combine(Home, "paths.props");

    #endregion

    #region Methods

    public static async Task InstallAsync(string server, string client, string branch, string anomalyVersion, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Home);
        server ??= await InstallServerAsync(branch, cancellationToken);
        string anomaly = await InstallAnomalyAsync(anomalyVersion, cancellationToken);
        client ??= ReadPath("SlTestClientDir");
        new XDocument(new XElement(
            "Project",
            new XComment(" Written by \"sltest install\". "),
            new XElement(
                "PropertyGroup",
                CreatePath("SlTestServerDir", server),
                CreatePath("SlTestAnomalyDir", anomaly),
                client == null ? null : CreatePath("SlTestClientDir", client)))).Save(PathsFile);
    }

    public static void Show()
    {
        AnsiConsole.MarkupLine("[bold]Used by the tests[/]");
        foreach (string name in new[] { "SlTestServerDir", "SlTestAnomalyDir", "SlTestClientDir" })
            ShowPath(name, ReadPath(name) ?? "(none)");
        ShowPath("Written in", PathsFile);
    }

    /// <summary>
    /// Not in a table: a path cut in two cannot be copied.
    /// </summary>
    private static void ShowPath(string name, string path)
    {
        AnsiConsole.MarkupInterpolated($"  [blue]{name,-17}[/]");
        Console.WriteLine(path);
    }

    /// <summary>
    /// Only when the csproj and the environment say nothing.
    /// </summary>
    private static XElement CreatePath(string name, string path)
        => new(name, new XAttribute("Condition", $"'$({name})' == ''"), Path.GetFullPath(path));

    private static string ReadPath(string name)
        => File.Exists(PathsFile) ? XDocument.Load(PathsFile).Descendants(name).FirstOrDefault()?.Value : null;

    private static async Task<string> InstallServerAsync(string branch, CancellationToken cancellationToken)
    {
        string target = Path.Combine(Home, branch == "public" ? "server" : $"server-{branch}");
        string steamCmd = await InstallSteamCmdAsync(cancellationToken);
        string beta = branch == "public" ? "" : $"-beta {branch} ";
        string arguments = $"+force_install_dir \"{target}\" +login anonymous +app_update {ServerApp} {beta}validate +quit";
        string executable = Path.Combine(target, OperatingSystem.IsWindows() ? "SCPSL.exe" : "SCPSL.x86_64");
        int exitCode = 0;
        // SteamCMD updates itself on its first start, then often fails once.
        for (int attempt = 1; attempt <= SteamCmdAttempts; attempt++)
        {
            using var process = Process.Start(new ProcessStartInfo(steamCmd, arguments) { UseShellExecute = false });
            await process.WaitForExitAsync(cancellationToken);
            exitCode = process.ExitCode;
            if (exitCode == 0 && File.Exists(executable)) return target;
        }
        throw new InstallationException(
            $"SteamCMD could not install the server (exit code {exitCode}). In Docker 29.4.2 and later, \"needs to be online\" means that "
            + "the container cuts 32-bit programs from the network: install with --security-opt seccomp=unconfined.");
    }

    private static async Task<string> InstallSteamCmdAsync(CancellationToken cancellationToken)
    {
        string folder = Path.Combine(Home, "steamcmd");
        string executable = Path.Combine(folder, OperatingSystem.IsWindows() ? "steamcmd.exe" : "steamcmd.sh");
        if (File.Exists(executable)) return executable;

        const string Address = "https://steamcdn-a.akamaihd.net/client/installer/";
        Directory.CreateDirectory(folder);
        if (OperatingSystem.IsWindows())
        {
            using MemoryStream zip = await DownloadAsync(Address + "steamcmd.zip", cancellationToken);
            ZipFile.ExtractToDirectory(zip, folder, overwriteFiles: true);
        }
        else
        {
            using MemoryStream archive = await DownloadAsync(Address + "steamcmd_linux.tar.gz", cancellationToken);
            using var tar = new GZipStream(archive, CompressionMode.Decompress);
            await TarFile.ExtractToDirectoryAsync(tar, folder, overwriteFiles: true, cancellationToken);
        }
        return executable;
    }

    private static async Task<string> InstallAnomalyAsync(string version, CancellationToken cancellationToken)
    {
        string target = Path.Combine(Home, $"anomaly-{version}");
        if (Directory.Exists(target)) return target;

        using MemoryStream zip = await DownloadAsync(
            $"https://github.com/AnomalyLabsIO/Anomaly/releases/download/v{version}/anomaly-server-{version}.zip",
            cancellationToken);
        // Extracted next to its place, then moved: an interruption does not leave half a folder.
        string partial = target + ".partial";
        if (Directory.Exists(partial)) Directory.Delete(partial, recursive: true);
        ZipFile.ExtractToDirectory(zip, partial);
        Directory.Move(partial, target);
        return target;
    }

    private static Task<MemoryStream> DownloadAsync(string address, CancellationToken cancellationToken)
        => AnsiConsole.Progress()
            .Columns(new TaskDescriptionColumn(), new ProgressBarColumn(), new PercentageColumn(), new DownloadedColumn())
            .StartAsync(async progress =>
            {
                ProgressTask task = progress.AddTask(Path.GetFileName(address));
                using var http = new HttpClient();
                http.DefaultRequestHeaders.UserAgent.ParseAdd("sltest");
                using HttpResponseMessage response = await http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                response.EnsureSuccessStatusCode();
                if (response.Content.Headers.ContentLength is { } length) task.MaxValue = length;
                else task.IsIndeterminate = true;

                var content = new MemoryStream();
                await using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                byte[] buffer = new byte[81920];
                int count;
                while ((count = await stream.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    content.Write(buffer, 0, count);
                    task.Increment(count);
                }
                content.Position = 0;
                return content;
            });

    #endregion
}
