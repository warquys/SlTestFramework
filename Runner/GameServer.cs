using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using SlTest.Protocol;

namespace SlTest.Runner;

/// <summary>
/// A dedicated server with its own profile and its own port, stopped and erased with this object.
/// </summary>
internal sealed class GameServer : IDisposable
{
    #region Properties & Variables

    private const int ExitTimeout = 40_000;
    private const int LogLinesInError = 40;
    private const int MaxLoadErrorLength = 1500;
    private const string LoadError = "Couldn't load the plugin";

    /// <summary>
    /// UDP port of the game.
    /// </summary>
    public int Port { get; private set; }

    public ServerProfile Profile { get; } = new();
    public bool HasExited => _process == null || _process.HasExited;

    private Process _process;
    private string _log = "";

    #endregion

    #region Constructor & Destructor

    public void Dispose()
    {
        Stop();
        _process?.Dispose();
        Profile.Dispose();
    }

    #endregion

    #region Methods

    /// <summary>
    /// <paramref name="variables"/>: what the framework plugin must do, see SessionVariables.
    /// </summary>
    public void Start(TestSettings settings, IEnumerable<KeyValuePair<string, string>> variables)
    {
        bool isWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        string executable = Path.Combine(settings.Server, isWindows ? "SCPSL.exe" : "SCPSL.x86_64");
        if (!File.Exists(executable))
        {
            throw new FileNotFoundException(
                $"No dedicated server in \"{settings.Server}\". Install it with \"sltest install\", or set SlTestServerDir.");
        }
        if (!Directory.Exists(settings.Anomaly))
            throw new DirectoryNotFoundException($"Anomaly is missing in \"{settings.Anomaly}\". Install it with \"sltest install\".");

        Port = settings.UsesClient ? settings.ClientPort : FindFreeUdpPort();
        Profile.Install(settings, Port);
        if (settings.UsesClient)
        {
            Profile.InstallIdentity(settings, Port);
        }
        Directory.CreateDirectory(settings.Output);
        _log = Path.Combine(settings.Output, "server.log");
        var start = new ProcessStartInfo(executable)
        {
            Arguments = $"-batchmode -nographics -stdout -port{Port} -logFile \"{_log}\"",
            WorkingDirectory = settings.Server,
            UseShellExecute = false,
            CreateNoWindow = true,
            // Everything is also in the log file: read, so that the pipe does not fill up and block the server.
            RedirectStandardOutput = true,
        };
        foreach (KeyValuePair<string, string> variable in Profile.Variables.Concat(variables))
            start.Environment[variable.Key] = variable.Value;
        start.Environment["SLTEST_OUTPUT"] = settings.Output;
        start.Environment[SessionCleanup.Profile] = Profile.Root;
        _process = Process.Start(start);
        _process.BeginOutputReadLine();
    }

    /// <summary>
    /// It leaves by itself when the test process disconnects, after SessionCleanup.
    /// </summary>
    public void WaitForExit() => _process?.WaitForExit(ExitTimeout);

    public void Stop()
    {
        if (!HasExited) Kill(_process);
    }

    /// <summary>
    /// The end of the log, for an error message.
    /// </summary>
    public string ReadLogEnd()
    {
        string[] lines = ReadLog().Split('\n');
        return string.Join("\n", lines.Skip(Math.Max(0, lines.Length - LogLinesInError)));
    }

    public string ReadLog()
    {
        if (!File.Exists(_log)) return "";

        // The server still writes in it.
        using var stream = new FileStream(_log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// The plugins that LabAPI refused, with the reason: null if there is none. The tests would not run in the expected state.
    /// </summary>
    public string FindLoadError()
    {
        string log = ReadLog();
        int start = log.IndexOf(LoadError, StringComparison.Ordinal);
        return start < 0 ? null : log.Substring(start, Math.Min(MaxLoadErrorLength, log.Length - start));
    }

    internal static void Kill(Process process)
    {
        try
        {
            process.Kill();
            process.WaitForExit(5000);
        }
        catch (InvalidOperationException)
        {
            // It has just stopped.
        }
    }

    internal static bool IsFree(int port)
        => IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().All(listener => listener.Port != port);

    private static int FindFreeUdpPort()
    {
        using var socket = new UdpClient(new IPEndPoint(IPAddress.Any, 0));
        return ((IPEndPoint)socket.Client.LocalEndPoint).Port;
    }

    #endregion
}
