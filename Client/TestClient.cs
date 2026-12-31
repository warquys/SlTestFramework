using System.Diagnostics;
using System.Reflection;
using System.Text;
using Anomaly.Client.Api.Events.Args;
using Anomaly.Client.Api.Events.Handlers;
using Anomaly.Client.Api.Networking;
using Anomaly.Shared.Networking;
using Il2CppMirror;
using MelonLoader;
using SlTest.Protocol;
using UnityEngine;
using ApiClient = Anomaly.Client.Api.Features.Client;

[assembly: MelonInfo(typeof(SlTest.TestClient), "SlTest.Client", "0.0.1", "VT", null)]
[assembly: MelonID("sltest.client")]
[assembly: MelonGame("Northwood", "SCPSL")]
[assembly: MelonAdditionalDependencies("Anomaly.Client")]

namespace SlTest;

/// <summary>
/// Test client mod: connects to the test server and answers its questions through the [ClientCheck] methods.
/// </summary>
public sealed class TestClient : MelonMod
{
    #region Properties & Variables

    private const double CoverageFlushSeconds = 1;
    private const double PollSeconds = 0.2;
    private const double MaxSeconds = 120;
    private const double HitchMilliseconds = 800;
    private const double FirstAttemptSeconds = 10;
    private const double MenuSeconds = 4;
    private const double SecondAttemptSeconds = 5;
    private const double LostConnectionSeconds = 6;
    private const double GameStartSeconds = 15;
    private const double ConnectionWarningSeconds = 90;

    /// <summary>
    /// Just before the disconnection requested by a test ("reconnect" question).
    /// </summary>
    public static event Action Disconnecting;

    /// <summary>
    /// Back in the menu, just before reconnecting.
    /// </summary>
    public static event Action BackAtMenu;

    /// <summary>
    /// With "reconnect retry": the attempt did not succeed after 10 s (the client is in the menu), another will follow.
    /// </summary>
    public static event Action AttemptFailed;

    internal static bool FirstAttemptFailed { get; private set; }

    private static double _disconnectAt;
    private static bool _isRetryExpected;

    private readonly List<Pending> _pending = [];

    /// <summary>
    /// Set by the test process ("ip:port"): automatic connection from the menu.
    /// </summary>
    private readonly string _server = Environment.GetEnvironmentVariable("SLTEST_SERVER");

    private Dictionary<string, Check> _checks;
    private double _retryCheckAt;
    private double _reconnectAt;
    private double _nextCoverageFlush;
    private double _connectAt;
    private double _menuSince;
    private bool _hasWarned;
    private long _lastUpdateTicks;

    #endregion

    #region Methods

    public override void OnInitializeMelon()
    {
        AnomalyMessageRegistry.Register(TestRequest.Name, () => new TestRequest());
        AnomalyMessageRegistry.Register(TestReply.Name, () => new TestReply());
        NetworkMessageEvents.AnomalyMessageReceived += OnMessage;
        LoggerInstance.Msg("SlTest.Client loaded: ready to answer the server.");
    }

    public override void OnUpdate()
    {
        ReportHitch();
        FrameStats.Frame();
        double now = Time.realtimeSinceStartupAsDouble;
        RunPending(now);
        if (string.IsNullOrEmpty(_server)) return;

        UpdateConnection(now);
        if (now >= _nextCoverageFlush) FlushCoverage(now);
    }

    /// <summary>
    /// The game is killed at the end of the tests.
    /// </summary>
    private void FlushCoverage(double now)
    {
        _nextCoverageFlush = now + CoverageFlushSeconds;
        CoverageCounters.Flush(MelonBase.RegisteredMelons.Select(melon => melon.MelonAssembly.Assembly));
    }

    internal static void DisconnectSoon(bool isRetryExpected)
    {
        _isRetryExpected = isRetryExpected;
        _disconnectAt = Time.realtimeSinceStartupAsDouble + 1;
    }

    /// <summary>
    /// Anomaly's integrity guard drops the connection if the main thread stops running for about 5 s.
    /// </summary>
    private void ReportHitch()
    {
        long ticks = Stopwatch.GetTimestamp();
        double milliseconds = (ticks - _lastUpdateTicks) * 1000.0 / Stopwatch.Frequency;
        if (_lastUpdateTicks != 0 && milliseconds > HitchMilliseconds)
            LoggerInstance.Warning($"[hitch] {milliseconds:0} ms between two frames");
        _lastUpdateTicks = ticks;
    }

    private void UpdateConnection(double now)
    {
        if (_disconnectAt > 0 && now >= _disconnectAt)
        {
            _disconnectAt = 0;
            _reconnectAt = now + MenuSeconds;
            Raise(Disconnecting);
            LoggerInstance.Msg("[autotest] disconnecting");
            ApiClient.Disconnect();
        }

        if (_reconnectAt > 0) Reconnect(now);
        else if (_retryCheckAt > 0) CheckFirstAttempt(now);
        else if (_connectAt == 0) ConnectFromMenu(now);
        else
        {
            RetryFromMenu(now);
            WarnWhenNotConnected(now);
        }
    }

    private void Reconnect(double now)
    {
        if (now < _reconnectAt || ApiClient.MainMenu == null) return;

        _reconnectAt = 0;
        _menuSince = now;
        Raise(BackAtMenu);
        LoggerInstance.Msg($"[autotest] reconnecting to {_server}");
        Connect();
        if (!_isRetryExpected) return;

        _isRetryExpected = false;
        _retryCheckAt = now + FirstAttemptSeconds;
    }

    private void CheckFirstAttempt(double now)
    {
        if (now < _retryCheckAt) return;

        _retryCheckAt = 0;
        FirstAttemptFailed = !ApiClient.IsClientReady;
        LoggerInstance.Msg($"[autotest] after the first attempt: connected={ApiClient.IsClientReady}");
        if (!FirstAttemptFailed) return;

        Raise(AttemptFailed);
        _reconnectAt = now + SecondAttemptSeconds;
    }

    private void ConnectFromMenu(double now)
    {
        if (ApiClient.MainMenu == null)
        {
            _menuSince = 0;
            return;
        }

        if (_menuSince == 0) _menuSince = now;
        if (now < GameStartSeconds || now - _menuSince < MenuSeconds) return;

        _connectAt = now;
        LoggerInstance.Msg($"[autotest] connecting to {_server}");
        Connect();
    }

    /// <summary>
    /// Anomaly gives up when the map takes more than 30 s to load, which happens when the processor draws the game. With a window, the
    /// player may be reading the trust prompt: left alone.
    /// </summary>
    private void RetryFromMenu(double now)
    {
        if (!Application.isBatchMode || ApiClient.IsClientReady || ApiClient.MainMenu == null || NetworkClient.active)
        {
            _menuSince = now;
            return;
        }

        if (now - _menuSince < LostConnectionSeconds) return;

        _menuSince = now;
        LoggerInstance.Msg($"[autotest] not connected: connecting to {_server} again");
        Connect();
    }

    private void WarnWhenNotConnected(double now)
    {
        if (_hasWarned || now - _connectAt <= ConnectionWarningSeconds || ApiClient.IsClientReady) return;

        _hasWarned = true;
        LoggerInstance.Warning(
            $"[autotest] not connected after {ConnectionWarningSeconds} s (server trust prompt to accept?)");
    }

    private void Connect()
    {
        ApiClient.MainMenu.ChangeMenu(0);
        ApiClient.Connect(_server);
    }

    private void Raise(Action handlers)
    {
        try
        {
            handlers?.Invoke();
        }
        catch (Exception exception)
        {
            LoggerInstance.Error($"[autotest] {exception.Message}");
        }
    }

    /// <summary>
    /// In every loaded mod that references SlTest.Client. Its own checks come first, so that a project can replace them;
    /// they also keep a name of their own, for the methods of TestContext that rely on them.
    /// </summary>
    private Dictionary<string, Check> DiscoverChecks()
    {
        var checks = new Dictionary<string, Check>();
        Assembly self = typeof(TestClient).Assembly;
        string selfName = self.GetName().Name;
        IEnumerable<Assembly> mods = AppDomain.CurrentDomain.GetAssemblies()
            .Where(assembly => assembly.GetReferencedAssemblies().Any(name => name.Name == selfName));
        foreach (Assembly assembly in mods.Prepend(self))
        {
            foreach (Type type in GetLoadableTypes(assembly))
            {
                foreach (MethodInfo method in type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                    AddCheck(checks, type, method);
            }
        }
        var names = checks.Keys.Where(kind => !kind.StartsWith(TestLimits.BuiltIn)).OrderBy(kind => kind).ToList();
        LoggerInstance.Msg($"[autotest] {names.Count} known questions: {string.Join(", ", names)}");
        return checks;
    }

    private IEnumerable<Type> GetLoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            string reason = exception.LoaderExceptions.FirstOrDefault()?.Message;
            LoggerInstance.Error($"[autotest] {assembly.GetName().Name}: {reason}");
            return exception.Types.Where(type => type != null);
        }
    }

    private void AddCheck(Dictionary<string, Check> checks, Type type, MethodInfo method)
    {
        ClientCheckAttribute info = method.GetCustomAttribute<ClientCheckAttribute>();
        if (info == null) return;

        if (type.GetCustomAttribute<ClientCheckClassAttribute>() == null)
        {
            LoggerInstance.Error($"[autotest] {type.Name}.{method.Name}: the class needs [ClientCheckClass]");
            return;
        }

        try
        {
            var check = new Check(info, method.CreateDelegate<Func<ClientRequest, bool?>>());
            checks[info.Kind] = check;
            if (type.Assembly == typeof(TestClient).Assembly) checks[TestLimits.BuiltIn + info.Kind] = check;
        }
        catch (ArgumentException)
        {
            LoggerInstance.Error(
                $"[autotest] {type.Name}.{method.Name}: expected signature 'static bool? Name(ClientRequest request)'");
        }
    }

    /// <summary>
    /// Measurements in progress run every frame; among retries, only one per frame, the most overdue first (some read
    /// textures back: a whole batch at once would freeze the game).
    /// </summary>
    private void RunPending(double now)
    {
        Pending mostOverdue = null;
        // Backwards: RunStep may remove the question it runs.
        for (int i = _pending.Count - 1; i >= 0; i--)
        {
            Pending pending = _pending[i];
            if (pending.IsRunning) RunStep(pending, now);
            else if (pending.Next <= now && (mostOverdue == null || pending.Next < mostOverdue.Next)) mostOverdue = pending;
        }
        if (mostOverdue != null) RunStep(mostOverdue, now);
    }

    private void RunStep(Pending pending, double now)
    {
        ClientRequest request = pending.Request;
        ClientCheckAttribute info = pending.Check.Info;
        if (!pending.IsRunning) request.Detail = "";
        bool? result = Run(pending.Check, request);
        request.First = false;
        pending.IsRunning = result == null;
        if (result == null)
        {
            if (now - pending.Started < MaxSeconds) return;

            result = request.Fail($"no result after {MaxSeconds} s");
        }

        bool isOk = result == true;
        if (info.Timeout > 0)
        {
            pending.Next = now + PollSeconds;
            if (!isOk) pending.OkSince = 0;
            else if (pending.OkSince == 0) pending.OkSince = now;
            if (!IsSettled(pending, now)) return;
        }

        _pending.Remove(pending);
        Answer(pending.Id, info.Kind, request.Arg, isOk, request.Detail);
    }

    private static bool? Run(Check check, ClientRequest request)
    {
        try
        {
            return check.Method(request);
        }
        catch (Exception exception)
        {
            return request.Fail($"{exception.GetType().Name}: {exception.Message}");
        }
    }

    private static bool IsSettled(Pending pending, double now)
    {
        ClientCheckAttribute info = pending.Check.Info;
        bool hasHeld = pending.OkSince > 0 && now - pending.OkSince >= info.Hold;
        return hasHeld || now - pending.Started >= info.Timeout;
    }

    private void Answer(int id, string kind, string arg, bool isOk, string detail)
    {
        LoggerInstance.Msg($"[test {id}] {kind} {arg} -> {(isOk ? "OK" : "KO")} ({detail})");
        FlushCoverage(Time.realtimeSinceStartupAsDouble);
        AnomalyMessaging.Send(new TestReply { Id = id, Ok = isOk, Detail = Shorten(detail) });
    }

    private static string Shorten(string detail)
    {
        // A character takes at least one byte: most of a very long text goes at once.
        if (detail.Length > TestLimits.MaxDetailBytes) detail = detail[..TestLimits.MaxDetailBytes];
        while (Encoding.UTF8.GetByteCount(detail) > TestLimits.MaxDetailBytes)
            detail = detail[..^1];
        return detail;
    }

    #endregion

    #region Handlers

    private void OnMessage(AnomalyMessageReceivedEventArgs ev)
    {
        if (ev.Message is not TestRequest question) return;

        if (question.Kind == "ping")
        {
            AnomalyMessaging.Send(new TestReply { Id = question.Id, Ok = true });
            return;
        }

        _checks ??= DiscoverChecks();
        if (!_checks.TryGetValue(question.Kind, out Check check))
        {
            string reason = $"unknown question: {question.Kind} (is the mod that defines it installed, and its class marked [ClientCheckClass]?)";
            Answer(question.Id, question.Kind, question.Arg, false, reason);
            return;
        }

        double now = Time.realtimeSinceStartupAsDouble;
        _pending.Add(new Pending
        {
            Id = question.Id,
            Check = check,
            Request = new ClientRequest { Arg = question.Arg },
            Started = now,
            Next = now + (check.Info.Timeout > 0 ? 0.1 : 0),
        });
    }

    #endregion

    #region Nested

    private sealed class Check
    {
        public readonly ClientCheckAttribute Info;
        public readonly Func<ClientRequest, bool?> Method;

        public Check(ClientCheckAttribute info, Func<ClientRequest, bool?> method)
        {
            Info = info;
            Method = method;
        }
    }

    private sealed class Pending
    {
        public int Id;
        public Check Check;
        public ClientRequest Request;
        public double Next;
        public double Started;
        public double OkSince;

        /// <summary>
        /// The method returned <see langword="null"/>: called again every frame.
        /// </summary>
        public bool IsRunning;
    }

    #endregion
}
