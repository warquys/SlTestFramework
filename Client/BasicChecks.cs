using SlTest.Protocol;
using UnityEngine;

namespace SlTest;

/// <summary>
/// Questions about the client itself: "reconnect", "firstfailed", "shot".
/// </summary>
[ClientCheckClass]
public static class BasicChecks
{
    #region Properties & Variables

    private const double FadeSeconds = 2.0;

    /// <summary>
    /// Preparing a screenshot: "shot" with "name:mode" calls ShotModes[mode] (to open a menu, for example), waits 2 s,
    /// takes the picture, then calls the returned action.
    /// </summary>
    public static readonly Dictionary<string, Func<Action>> ShotModes = [];

    private static string ShotsDirectory
    {
        get
        {
            string directory = TestPaths.Output("screenshots");
            Directory.CreateDirectory(directory);
            return directory;
        }
    }

    #endregion

    #region Methods

    /// <summary>
    /// Screenshot without a question from the server (client in the menu, for example): sltest\screenshots\name-view.png.
    /// </summary>
    public static void Capture(string name) => WindowCapture.Save(Path.Combine(ShotsDirectory, name + "-view.png"));

    /// <summary>
    /// Disconnects, then comes back. Arg "retry": the first attempt is expected to be refused (see "firstfailed"), a second
    /// follows.
    /// </summary>
    [ClientCheck("reconnect")]
    private static bool? Reconnect(ClientRequest request)
    {
        TestClient.DisconnectSoon(request.Arg == "retry");
        request.Detail = "disconnecting in 1 s";
        return true;
    }

    [ClientCheck("firstfailed")]
    private static bool? FirstFailed(ClientRequest request)
    {
        request.Detail = TestClient.FirstAttemptFailed ? "first attempt refused" : "the first attempt got in";
        return TestClient.FirstAttemptFailed;
    }

    /// <summary>
    /// Arg = "name:mode" (free-form mode, "view" by default): sltest\screenshots\name-mode.png, next to the test DLL.
    /// </summary>
    [ClientCheck("shot")]
    private static bool? Screenshot(ClientRequest request)
    {
        double now = Time.realtimeSinceStartupAsDouble;
        if (request.First)
        {
            request.State = PrepareShot(request.Arg, now);
            return null;
        }

        var shot = (Shot)request.State;
        if (now < shot.Next) return null;

        string error = WindowCapture.Save(shot.File);
        try
        {
            shot.Restore?.Invoke();
        }
        catch (Exception exception)
        {
            return request.Fail($"the screen could not be restored: {exception.Message}");
        }
        if (error != null) return request.Fail(error);

        request.Detail = shot.File;
        return true;
    }

    private static Shot PrepareShot(string arg, double now)
    {
        string[] parts = arg.Split(':');
        string mode = parts.Length > 1 ? parts[1] : "view";
        var shot = new Shot { File = Path.Combine(ShotsDirectory, $"{parts[0]}-{mode}.png"), Next = now + 0.2 };
        if (ShotModes.TryGetValue(mode, out Func<Action> prepare))
        {
            shot.Restore = prepare();
            shot.Next = now + FadeSeconds;
        }
        return shot;
    }

    #endregion

    #region Nested

    private sealed class Shot
    {
        public string File;
        public Action Restore;
        public double Next;
    }

    #endregion
}
