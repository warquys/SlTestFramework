using System.Diagnostics;
using System.Globalization;
using UnityEngine;
using UnityEngine.Profiling;

namespace SlTest;

/// <summary>
/// "mark" and "fps" questions (Arg = seconds). The frame limiter is lifted during the measurement: the frame time then
/// reflects the real cost (CPU + GPU) instead of being hidden by the 60 fps cap or vertical sync.
/// </summary>
[ClientCheckClass]
public static class FrameStats
{
    #region Properties & Variables

    private const double DefaultSeconds = 5.0;
    private const double WarmUpSeconds = 1.0;
    private const double HitchMilliseconds = 33.4;
    private const double Megabyte = 1048576.0;

    /// <summary>
    /// A project's additions to the "fps" summary (e.g. number of objects on the client).
    /// </summary>
    public static readonly List<Func<string>> Extras = [];

    private static readonly List<float> Frames = [];

    private static double _warmUntil;
    private static double _end;
    private static int _oldTarget;
    private static int _oldVsync;
    private static double _worstSinceMark;
    private static double _hitchesSinceMark;

    #endregion

    #region Methods

    /// <summary>
    /// Called every frame, even outside a measurement: spawns arriving between a "mark" and an "fps" cause stutters.
    /// </summary>
    internal static void Frame()
    {
        double milliseconds = Time.unscaledDeltaTime * 1000.0;
        if (milliseconds > _worstSinceMark) _worstSinceMark = milliseconds;
        if (milliseconds > HitchMilliseconds) _hitchesSinceMark += milliseconds;
    }

    [ClientCheck("mark")]
    private static bool? Mark(ClientRequest request)
    {
        _worstSinceMark = 0;
        _hitchesSinceMark = 0;
        request.Detail = "mark set";
        return true;
    }

    [ClientCheck("fps")]
    private static bool? Measure(ClientRequest request)
    {
        double now = Time.realtimeSinceStartupAsDouble;
        if (request.First)
        {
            bool hasSeconds = double.TryParse(
                request.Arg,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out double seconds);
            Begin(now, hasSeconds ? seconds : DefaultSeconds);
            return null;
        }

        if (now >= _warmUntil) Frames.Add(Time.unscaledDeltaTime * 1000f);
        if (now < _end) return null;

        Application.targetFrameRate = _oldTarget;
        QualitySettings.vSyncCount = _oldVsync;
        request.Detail = Summarize() + DescribeExtras();
        return true;
    }

    private static void Begin(double now, double seconds)
    {
        Frames.Clear();
        _oldTarget = Application.targetFrameRate;
        _oldVsync = QualitySettings.vSyncCount;
        Application.targetFrameRate = -1;
        QualitySettings.vSyncCount = 0;
        // Changing the limiter and pending spawns distort the first second.
        _warmUntil = now + WarmUpSeconds;
        _end = _warmUntil + Math.Max(0, seconds);
    }

    private static string Summarize()
    {
        Frames.Sort();
        double average = Frames.Average();
        double framesPerSecond = average > 0 ? 1000.0 / average : 0;
        double percentile95 = Frames[(int)(Frames.Count * 0.95)];
        double worst = Frames[^1];
        double unity = Profiler.GetTotalAllocatedMemoryLong() / Megabyte;
        double heap = Profiler.GetMonoUsedSizeLong() / Megabyte;
        double process = Process.GetCurrentProcess().PrivateMemorySize64 / Megabyte;
        FormattableString summary
            = $"{average:0.00} ms/frame avg ({framesPerSecond:0} fps); p95 {percentile95:0.00}; max {worst:0.0}; since the mark: worst frame {_worstSinceMark:0} ms, {_hitchesSinceMark:0} ms lost in frames >33 ms; Unity {unity:0} MB, IL2CPP heap {heap:0} MB, process {process:0} MB";
        return summary.ToString(CultureInfo.InvariantCulture);
    }

    private static string DescribeExtras()
    {
        string text = "";
        foreach (Func<string> extra in Extras)
        {
            try
            {
                text += " ; " + extra();
            }
            catch (Exception exception)
            {
                text += " ; " + exception.Message;
            }
        }
        return text;
    }

    #endregion
}
