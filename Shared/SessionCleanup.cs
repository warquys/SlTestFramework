using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace SlTest.Protocol;

/// <summary>
/// Puts everything back at the end of a session. The server does it: test explorers often kill the test process as soon as they have
/// the results. The test process does it too, for a server that crashed; and the next session, when both were killed.
/// </summary>
internal static class SessionCleanup
{
    #region Properties & Variables

    /// <summary>
    /// The variables that tell the server what to clean.
    /// </summary>
    public const string Profile = "SLTEST_PROFILE";
    public const string ClientDirectory = "SLTEST_CLIENT_DIR";

    /// <summary>
    /// Holds the mods set aside, and the list of those that were added.
    /// </summary>
    public const string DisabledModsFolder = "_sltest_disabled";
    public const string AddedModsFile = "added.txt";

    private const int LauncherTimeout = 30_000;

    #endregion

    #region Methods

    /// <summary>
    /// In the server.
    /// </summary>
    public static void Run()
    {
        string client = Environment.GetEnvironmentVariable(ClientDirectory);
        if (!string.IsNullOrEmpty(client)) CleanClient(client);

        string profile = Environment.GetEnvironmentVariable(Profile);
        if (!string.IsNullOrEmpty(profile)) TryDelete(profile);
    }

    /// <summary>
    /// In the server: closes it when the test process is gone, whatever the server is doing (loading, waiting for the client...).
    /// </summary>
    public static void WatchTestProcess()
    {
        if (!int.TryParse(Environment.GetEnvironmentVariable(SessionVariables.TestProcess), out int id)) return;

        var watcher = new Thread(() =>
        {
            while (IsRunning(id))
                Thread.Sleep(1000);
            Run();
            Process.GetCurrentProcess().Kill();
        });
        watcher.IsBackground = true;
        watcher.Start();
    }

    public static bool IsRunning(int id)
    {
        try
        {
            using var process = Process.GetProcessById(id);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    public static void CleanClient(string directory)
    {
        KillGame(directory);
        // The launcher puts the files of the game back when it sees it close: never the first to stop.
        foreach (Process launcher in FindProcesses(directory, "SCPSL-ModLaunch"))
        {
            Attempt(() =>
            {
                DateTime end = DateTime.UtcNow.AddMilliseconds(LauncherTimeout);
                // It may be about to start the game.
                while (!launcher.WaitForExit(500) && DateTime.UtcNow < end)
                    KillGame(directory);
                if (!launcher.HasExited) launcher.Kill();
            });
        }
        RestoreMods(directory);
    }

    public static void RestoreMods(string directory)
    {
        string mods = Path.Combine(directory, "Mods");
        string disabled = Path.Combine(mods, DisabledModsFolder);
        if (!Directory.Exists(disabled)) return;

        string list = Path.Combine(disabled, AddedModsFile);
        Attempt(() =>
        {
            if (!File.Exists(list)) return;

            foreach (string name in File.ReadAllLines(list))
                File.Delete(Path.Combine(mods, name));
            File.Delete(list);
        });
        foreach (string file in Directory.GetFiles(disabled).Where(file => file != list))
        {
            string target = Path.Combine(mods, Path.GetFileName(file));
            if (!File.Exists(target)) Attempt(() => File.Move(file, target));
        }
        // Only if it is empty.
        Attempt(() => Directory.Delete(disabled));
    }

    public static List<Process> FindProcesses(string directory, string name)
        => Process.GetProcessesByName(name).Where(process => IsIn(process, directory)).ToList();

    private static void KillGame(string directory)
    {
        foreach (Process game in FindProcesses(directory, "SCPSL"))
            Attempt(game.Kill);
    }

    public static void TryDelete(string directory) => Attempt(() => Directory.Delete(directory, recursive: true));

    private static bool IsIn(Process process, string directory)
    {
        bool isIn = false;
        // Processes of other users refuse to answer.
        Attempt(() => isIn = process.MainModule.FileName.StartsWith(Path.GetFullPath(directory), StringComparison.OrdinalIgnoreCase));
        return isIn;
    }

    /// <summary>
    /// The server and the test process may do the same thing at the same time.
    /// </summary>
    private static void Attempt(Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
            when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or Win32Exception)
        {
            // Already done, or not possible yet.
        }
    }

    #endregion
}
