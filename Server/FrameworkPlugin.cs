using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Anomaly.Server.Api.Events.Arguments;
using Anomaly.Server.Api.Events.Handlers;
using Anomaly.Shared.Networking;
using HarmonyLib;
using LabApi.Events.Handlers;
using LabApi.Features;
using LabApi.Loader;
using LabApi.Loader.Features.Plugins;
using SlTest.Patches;
using SlTest.Protocol;
using Logger = LabApi.Features.Console.Logger;

namespace SlTest;

/// <summary>
/// Loads the test DLL and runs the tests that NUnit, xUnit or MSTest sends. Does nothing in a server they did not start.
/// </summary>
public sealed class FrameworkPlugin : Plugin
{
    #region Properties & Variables

    private const string HarmonyId = "sltest";

    public override string Name => "SlTest Framework";
    public override string Description => "Runs the tests of NUnit, xUnit and MSTest inside the server.";
    public override string Author => "VT";
    public override Version Version => new(0, 0, 1);
    public override Version RequiredApiVersion => new(LabApiProperties.CompiledVersion);

    /// <summary>
    /// Is the map ready (the server is waiting for players)?
    /// </summary>
    internal static bool ServerReady { get; private set; }

    /// <summary>
    /// The DLL whose tests NUnit, xUnit or MSTest will send, in its own output folder with all it needs.
    /// </summary>
    internal static string TestAssembly => Environment.GetEnvironmentVariable(SessionVariables.TestAssembly);

    private static readonly Dictionary<string, Assembly> LoadedAssemblies = [];

    private static FrameworkPlugin _instance;

    private readonly Harmony _harmony = new(HarmonyId);

    #endregion

    #region Methods

    public override void Enable()
    {
        if (TestSession.Port == null)
        {
            Logger.Warn("[sltest] no test process started this server: nothing to do.");
            return;
        }

        _instance = this;
        _harmony.CreateClassProcessor(typeof(ServerConsolePatch)).Patch();
        ConsoleWindow.Open();
        AnomalyMessageRegistry.Register(TestRequest.Name, () => new TestRequest());
        AnomalyMessageRegistry.Register(TestReply.Name, () => new TestReply());
        ClientEvents.MessageReceived += OnMessage;
        ServerEvents.WaitingForPlayers += OnWaitingForPlayers;
        AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;
        TestRun.Begin();
    }

    public override void Disable()
    {
        ClientEvents.MessageReceived -= OnMessage;
        ServerEvents.WaitingForPlayers -= OnWaitingForPlayers;
        AppDomain.CurrentDomain.AssemblyResolve -= OnAssemblyResolve;
        _harmony.UnpatchAll(HarmonyId);
        _instance = null;
    }

    /// <summary>
    /// The types of the test DLL; its Harmony patches (probes) are applied at that moment.
    /// </summary>
    internal static Type[] LoadTests()
    {
        Type[] types;
        try
        {
            types = Load(TestAssembly).GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            throw new InvalidOperationException(exception.LoaderExceptions.FirstOrDefault()?.Message ?? exception.Message, exception);
        }

        foreach (Type type in types)
            _instance._harmony.CreateClassProcessor(type).Patch();
        return types;
    }

    /// <summary>
    /// After each test: the test process may stop the server at any time.
    /// </summary>
    internal static void FlushCoverage()
        => CoverageCounters.Flush(PluginLoader.Plugins.Values.Concat(PluginLoader.Dependencies).Concat(LoadedAssemblies.Values));

    /// <summary>
    /// From memory (the file stays free for the next build) and only once.
    /// </summary>
    private static Assembly Load(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        if (LoadedAssemblies.TryGetValue(name, out Assembly loaded)) return loaded;

        string symbols = Path.ChangeExtension(path, ".pdb");
        Assembly assembly = File.Exists(symbols)
            ? Assembly.Load(File.ReadAllBytes(path), File.ReadAllBytes(symbols))
            : Assembly.Load(File.ReadAllBytes(path));
        LoadedAssemblies[name] = assembly;
        return assembly;
    }

    #endregion

    #region Handlers

    private static void OnWaitingForPlayers() => ServerReady = true;

    private static void OnMessage(ClientMessageReceivedEventArgs ev)
    {
        if (ev.Message is not TestReply reply || ClientRegistry.Accept(ev.Player, reply)) return;

        if (TestRun.Current != null) TestRun.Current.Replies[reply.Id] = reply;
    }

    /// <summary>
    /// The test DLL references the framework, the code under test and its packages: already loaded (by name), or next to it.
    /// </summary>
    private static Assembly OnAssemblyResolve(object sender, ResolveEventArgs ev)
    {
        string name = new AssemblyName(ev.Name).Name;
        Assembly loaded = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(assembly => assembly.GetName().Name == name);
        if (loaded != null) return loaded;

        string path = Path.Combine(Path.GetDirectoryName(TestAssembly), name + ".dll");
        if (File.Exists(path)) return Load(path);

        // The .NET Framework has a DLL per namespace that only redirects to the real one; the Mono of the game does not.
        return name.StartsWith("System.", StringComparison.Ordinal) ? Assembly.Load("netstandard") : null;
    }

    #endregion
}
