using System;
using System.IO;
using System.Threading;
using SlTest.Protocol;

namespace SlTest.Runner;

/// <summary>
/// The modded game exists once on the machine: a test process that needs it waits for the others (an editor and a console, for
/// example), then for the game to close.
/// </summary>
internal sealed class ClientTurn : IDisposable
{
    #region Properties & Variables

    private const string LockFile = "client.lock";

    private static readonly TimeSpan OthersTimeout = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan GameTimeout = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Released by the system if the test process is killed.
    /// </summary>
    private FileStream _lock;

    #endregion

    #region Constructor & Destructor

    public ClientTurn(TestSettings settings)
    {
        Directory.CreateDirectory(settings.Home);
        string path = Path.Combine(settings.Home, LockFile);
        if (!Wait(() => TryLock(path), OthersTimeout, "waiting for the other tests that use the modded game"))
            throw new TimeoutException($"Other tests still use the modded game after {OthersTimeout.TotalMinutes} minutes.");

        // The previous session may still be cleaning up, or the player may be playing.
        if (Wait(() => IsClosed(settings), GameTimeout, "waiting for the modded game, already running, to close")) return;

        Dispose();
        throw new TimeoutException(
            $"The modded game is still running after {GameTimeout.TotalMinutes} minutes, or a server uses the port {settings.ClientPort}: "
            + "close it.");
    }

    public void Dispose() => _lock?.Dispose();

    #endregion

    #region Methods

    private bool TryLock(string path)
    {
        try
        {
            _lock = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static bool IsClosed(TestSettings settings)
        => SessionCleanup.FindProcesses(settings.Client, "SCPSL").Count == 0
            && SessionCleanup.FindProcesses(settings.Client, "SCPSL-ModLaunch").Count == 0
            && GameServer.IsFree(settings.ClientPort);

    private static bool Wait(Func<bool> condition, TimeSpan timeout, string step)
    {
        if (condition()) return true;

        SessionLog.Write(step);
        DateTime end = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < end)
        {
            Thread.Sleep(500);
            if (condition()) return true;
        }
        return false;
    }

    #endregion
}
