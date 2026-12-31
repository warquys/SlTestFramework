using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;
using SlTest.Protocol;

namespace SlTest.Runner;

/// <summary>
/// The server of this test process: started by the first test, it runs them one by one and stops with the process.
/// </summary>
public sealed class GameSession : IDisposable
{
    #region Properties & Variables

    private static readonly TimeSpan ReportInterval = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan StartTimeout = TimeSpan.FromMinutes(6);
    private const int AttemptsPerLogCheck = 10;
    private static readonly object Sync = new();
    private static readonly Dictionary<Assembly, Lazy<GameSession>> Sessions = [];

    private readonly GameServer _server = new();
    private readonly GameClient _client;
    private bool _hasRunTests;
    private readonly TcpClient _connection;
    private readonly BinaryReader _reader;
    private readonly BinaryWriter _writer;

    #endregion

    #region Constructor & Destructor

    private GameSession(string testAssembly)
    {
        try
        {
            var settings = TestSettings.Load(testAssembly);
            int port = FindFreePort();
            string token = Guid.NewGuid().ToString("N");
            var variables = new Dictionary<string, string>
            {
                [SessionVariables.Port] = port.ToString(),
                [SessionVariables.Token] = token,
                [SessionVariables.TestProcess] = Process.GetCurrentProcess().Id.ToString(),
                [SessionVariables.TestAssembly] = settings.Tests,
                ["SLTEST_CLIENT"] = settings.UsesClient ? "1" : "0",
                [SessionVariables.ShowServer] = settings.ShowsServer ? "1" : "0",
            };
            if (settings.UsesClient)
            {
                _client = new GameClient(settings);
                variables[SessionCleanup.ClientDirectory] = settings.Client;
            }
            if (settings.IsCoverageBlind)
            {
                SessionLog.Write("the code coverage will miss the plugins and the mods. In Visual Studio: Tools > Options > Test > Code Coverage, "
                    + "turn on \"Override .runsettings file\" and \"Enable static managed instrumentation\"");
            }
            SessionLog.Write($"starting the server{(settings.ShowsServer ? "" : " (SLTEST_SHOW_SERVER=1 shows its console)")}");
            _server.Start(settings, variables);
            SessionLog.Write($"its log: {Path.Combine(settings.Output, "server.log")}");
            _client?.Start(_server.Port);
            _connection = Connect(port);
            _server.Profile.KeepIdentity();
            _reader = new BinaryReader(_connection.GetStream());
            _writer = new BinaryWriter(_connection.GetStream());
            _writer.Write(token);
            if (!_reader.ReadBoolean()) throw new InvalidOperationException("The server refused the test process.");

            CheckPlugins();
            SessionLog.Write("ready");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        // The server then cleans everything and leaves; what follows is for the case where it could not.
        _connection?.Dispose();
        if (_connection == null) _server.Stop();
        _server.WaitForExit();
        _client?.Dispose();
        _server.Dispose();
    }

    #endregion

    #region Methods

    /// <summary>
    /// Runs a test in the server and waits for its result.
    /// </summary>
    public static GameTestResult Run(GameTest test)
    {
        // The server has a single world: one test at a time, even if the test framework runs several.
        lock (Sync)
        {
            if (!Sessions.TryGetValue(test.Assembly, out Lazy<GameSession> session))
            {
                if (Sessions.Count == 0)
                {
                    AppDomain.CurrentDomain.ProcessExit += OnExit;
                    AppDomain.CurrentDomain.DomainUnload += OnExit;
                }
                // A server that cannot start is not tried again for each test: Lazy keeps the exception.
                session = new Lazy<GameSession>(() => new GameSession(test.Assembly.Location));
                Sessions[test.Assembly] = session;
            }
            return session.Value.Send(test);
        }
    }

    private GameTestResult Send(GameTest test)
    {
        try
        {
            // The first test has a new one anyway.
            bool isClientNew = _client != null && _hasRunTests && test.NeedsNewClient;
            _hasRunTests = true;
            if (isClientNew) _client.Restart();
            test.CreateRequest(isClientNew).Write(_writer);
            _writer.Flush();
            if (isClientNew) WatchClientUntilReply();
            return new GameTestResult(SessionReply.Read(_reader), SessionLog.Take());
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            throw new InvalidOperationException($"The server stopped during the tests. End of its log:\n{_server.ReadLogEnd()}", exception);
        }
    }

    private void WatchClientUntilReply()
    {
        NetworkStream stream = _connection.GetStream();
        while (!stream.DataAvailable && !_server.HasExited)
        {
            _client.RestartIfGone();
            Thread.Sleep(200);
        }
    }

    private TcpClient Connect(int port)
    {
        string step = _client == null ? "waiting for the server" : "waiting for the server and the modded game";
        SessionLog.Write(step);
        var watch = Stopwatch.StartNew();
        TimeSpan nextReport = ReportInterval;
        DateTime end = DateTime.UtcNow + StartTimeout;
        for (int attempt = 1; DateTime.UtcNow < end && !_server.HasExited; attempt++)
        {
            if (attempt % AttemptsPerLogCheck == 0) CheckPlugins();
            var client = new TcpClient();
            try
            {
                client.Connect(IPAddress.Loopback, port);
                client.NoDelay = true;
                return client;
            }
            catch (SocketException)
            {
                client.Dispose();
                _client?.RestartIfGone();
                Thread.Sleep(200);
                if (watch.Elapsed < nextReport) continue;

                SessionLog.Write($"{step}: {nextReport.TotalSeconds} s");
                nextReport += ReportInterval;
            }
        }

        string reason = _server.HasExited ? "The server stopped before the tests." : "The server is not ready in time.";
        throw new InvalidOperationException($"{reason} End of its log:\n{_server.ReadLogEnd()}");
    }

    private void CheckPlugins()
    {
        string error = _server.FindLoadError();
        if (error != null) throw new InvalidOperationException(error);
    }

    private static int FindFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    #endregion

    #region Handlers

    private static void OnExit(object sender, EventArgs ev)
    {
        lock (Sync)
        {
            foreach (Lazy<GameSession> session in Sessions.Values)
            {
                if (session.IsValueCreated) session.Value.Dispose();
            }
            Sessions.Clear();
        }
    }

    #endregion
}
