using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace SlTest.Protocol;

/// <summary>
/// Code coverage of the plugins and mods. The tool of Microsoft (Visual Studio) keeps its counters in memory shared with every process:
/// nothing to do. Coverlet only writes them when a process ends normally, which the game never does: written here instead.
/// </summary>
internal static class CoverageCounters
{
    #region Properties & Variables

    /// <summary>
    /// Coverlet adds a class of this namespace to each DLL it instruments.
    /// </summary>
    private const string TrackerNamespace = "Coverlet.Core.Instrumentation.Tracker";
    private const string FlushMethod = "UnloadModule";

    /// <summary>
    /// Coverlet expects a single end: it turns this off after the first one.
    /// </summary>
    private const string FlushSwitch = "FlushHitFile";
    private const string Hits = "HitsArray";

    private static readonly HashSet<Assembly> Known = [];
    private static readonly List<Type> Trackers = [];

    #endregion

    #region Methods

    /// <summary>
    /// Adds what ran since the last call to the files that Coverlet reads at the end. Those of the plugins or mods only: reading the
    /// types of the game would take seconds.
    /// </summary>
    public static void Flush(IEnumerable<Assembly> assemblies)
    {
        // A copy: reading the types of a DLL may load another one.
        foreach (Assembly assembly in assemblies.ToList())
        {
            if (Known.Add(assembly) && FindTracker(assembly) is { } tracker) Trackers.Add(tracker);
        }
        foreach (Type tracker in Trackers)
        {
            if (!((int[])tracker.GetField(Hits).GetValue(null)).Any(count => count > 0)) continue;

            tracker.GetField(FlushSwitch).SetValue(null, true);
            tracker.GetMethod(FlushMethod).Invoke(null, [null, EventArgs.Empty]);
        }
    }

    private static Type FindTracker(Assembly assembly)
    {
        Type[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            types = exception.Types;
        }
        return types.FirstOrDefault(type => type?.Namespace == TrackerNamespace);
    }

    #endregion
}
