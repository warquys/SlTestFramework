using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using SlTest.Protocol;

namespace SlTest.Runner;

/// <summary>
/// The real modded game, connected to the server of the session. Its folder is put back as it was with this object.
/// </summary>
internal sealed class GameClient : IDisposable
{
    #region Properties & Variables

    /// <summary>
    /// The game sometimes crashes while it loads its mods.
    /// </summary>
    private const int MaxStarts = 4;

    /// <summary>
    /// Drawn by the processor, without a window: neither a screen nor a graphics card is needed. Never "-nographics": the game
    /// takes it for a dedicated server and closes the client.
    /// </summary>
    private const string HiddenArguments = " -batchmode -force-driver-type-warp";

    /// <summary>
    /// A test run must not change the mod loader installed in the game.
    /// </summary>
    private const string LauncherArguments = "--modlaunch-cli --modlaunch-no-check-updates";

    private readonly string _directory;
    private readonly string _mods;
    private readonly string _output;
    private readonly string _launcherPath;
    private readonly string _arguments;
    private readonly string _window;
    private int _serverPort;
    private readonly ClientTurn _turn;
    private Process _launcher;
    private Process _game;
    private int _starts;
    private readonly StringBuilder _launcherOutput = new();

    #endregion

    #region Constructor & Destructor

    public GameClient(TestSettings settings)
    {
        _directory = settings.Client;
        _output = settings.Output;
        _mods = Path.Combine(_directory, "Mods");
        _launcherPath = Path.Combine(_directory, "SCPSL-ModLaunch.exe");
        _window = settings.ShowsClient ? "" : ", without a window (SLTEST_SHOW_CLIENT=1 shows it)";
        _arguments = LauncherArguments + (settings.ShowsClient ? "" : HiddenArguments);
        if (!File.Exists(_launcherPath)) throw new FileNotFoundException($"No modded game in \"{_directory}\": set SlTestClientDir.", _launcherPath);
        _turn = new ClientTurn(settings);

        try
        {
            InstallMods(settings);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        SessionCleanup.CleanClient(_directory);
        _turn.Dispose();
    }

    #endregion

    #region Methods

    public void Start(int serverPort)
    {
        _serverPort = serverPort;
        Start();
    }

    public void Restart()
    {
        SessionLog.Write("this test needs a new client: closing the modded game");
        GameServer.Kill(_game);
        WaitForLauncher();
        _starts = 0;
        Start();
    }

    /// <summary>
    /// To call while the server waits for this client.
    /// </summary>
    public void RestartIfGone()
    {
        if (!_game.HasExited || _starts >= MaxStarts) return;

        WaitForLauncher();
        Start();
    }

    /// <summary>
    /// It puts the files of the game back.
    /// </summary>
    private void WaitForLauncher()
    {
        if (!_launcher.WaitForExit(30_000)) GameServer.Kill(_launcher);
    }

    private void Start()
    {
        _starts++;
        SessionLog.Write(_starts == 1 ? $"starting the modded game{_window}" : $"the modded game stopped: starting it again ({_starts}/{MaxStarts})");
        var start = new ProcessStartInfo(_launcherPath, _arguments)
        {
            WorkingDirectory = _directory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        // Where the test client connects by itself.
        start.Environment["SLTEST_SERVER"] = $"127.0.0.1:{_serverPort}";
        start.Environment["SLTEST_OUTPUT"] = _output;
        _launcher = Process.Start(start);
        _launcher.OutputDataReceived += OnOutput;
        _launcher.ErrorDataReceived += OnOutput;
        _launcher.BeginOutputReadLine();
        _launcher.BeginErrorReadLine();
        _game = null;
        DateTime end = DateTime.UtcNow.AddSeconds(60);
        while (DateTime.UtcNow < end && !_launcher.HasExited)
        {
            _game = FindGame();
            if (_game != null) return;

            Thread.Sleep(500);
        }

        if (!_launcher.HasExited) GameServer.Kill(_launcher);
        if (_starts >= MaxStarts) throw new InvalidOperationException($"The modded game did not start:\n{_launcherOutput}");

        Start();
    }

    private Process FindGame() => SessionCleanup.FindProcesses(_directory, "SCPSL").FirstOrDefault();

    private void InstallMods(TestSettings settings)
    {
        // Left by a test process that was killed.
        SessionCleanup.RestoreMods(_directory);
        var added = settings.ClientMods.Select(Path.GetFileName).ToList();
        string disabled = Path.Combine(_mods, SessionCleanup.DisabledModsFolder);
        Directory.CreateDirectory(disabled);
        foreach (string name in settings.DisabledClientMods.Concat(added).Where(name => File.Exists(Path.Combine(_mods, name))))
            File.Move(Path.Combine(_mods, name), Path.Combine(disabled, name));
        // Before the copies: whatever happens next, a session knows what to remove.
        File.WriteAllLines(Path.Combine(disabled, SessionCleanup.AddedModsFile), added);
        foreach (string mod in settings.ClientMods)
            File.Copy(mod, Path.Combine(_mods, Path.GetFileName(mod)));
    }

    #endregion

    #region Handlers

    private void OnOutput(object sender, DataReceivedEventArgs ev)
    {
        lock (_launcherOutput)
            _launcherOutput.AppendLine(ev.Data);
    }

    #endregion
}
