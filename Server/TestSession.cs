using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading.Tasks;
using LabApi.Features.Wrappers;
using SlTest.Protocol;
using Logger = LabApi.Features.Console.Logger;

namespace SlTest;

/// <summary>
/// Runs, one by one, the tests that the test process of NUnit, xUnit or MSTest sends, until it disconnects.
/// </summary>
internal sealed class TestSession(TestRun run, TestContext context)
{
    #region Properties & Variables

    /// <summary>
    /// The test process waits for the server and connects at once: without a connection, it is gone.
    /// </summary>
    private const float ConnectionTimeout = 60f;

    private const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>
    /// The port, when a test process started this server.
    /// </summary>
    public static int? Port
        => int.TryParse(Environment.GetEnvironmentVariable(SessionVariables.Port), out int port) ? port : null;

    private readonly ConcurrentQueue<SessionRequest> _requests = new();
    private readonly List<Exception> _errors = [];

    private int _done;
    private int _failed;
    private int _skipped;
    private volatile bool _isConnected;
    private volatile bool _isOver;
    private BinaryWriter _writer;

    #endregion

    #region Methods

    public IEnumerator Serve()
    {
        var listener = new TcpListener(IPAddress.Loopback, Port.Value);
        listener.Start();
        _ = Task.Run(() => Receive(listener));
        Logger.Info("[sltest] waiting for the test process.");
        yield return TestContext.WaitUntil(() => _isConnected || _isOver, ConnectionTimeout);
        while (_isConnected && !_isOver)
        {
            if (_requests.TryDequeue(out SessionRequest request)) yield return Execute(request);
            else yield return null;
        }
        listener.Stop();
    }

    /// <summary>
    /// On its own thread: the main one never waits for the network.
    /// </summary>
    private void Receive(TcpListener listener)
    {
        try
        {
            using TcpClient client = listener.AcceptTcpClient();
            client.NoDelay = true;
            using var reader = new BinaryReader(client.GetStream());
            _writer = new BinaryWriter(client.GetStream());
            // Whoever connects can run code here: only the process that started this server knows the token.
            bool isKnown = reader.ReadString() == Environment.GetEnvironmentVariable(SessionVariables.Token);
            _writer.Write(isKnown);
            if (!isKnown) return;

            _isConnected = true;
            while (true)
                _requests.Enqueue(SessionRequest.Read(reader));
        }
        catch (Exception exception) when (exception is IOException or SocketException or ObjectDisposedException)
        {
            // The test process has finished.
        }
        catch (Exception exception)
        {
            Logger.Error($"[sltest] unreadable request: {exception}");
        }
        finally
        {
            _isOver = true;
        }
    }

    private IEnumerator Execute(SessionRequest request)
    {
        _errors.Clear();
        int firstCheck = run.Results.Count;
        TestRun.ForgetAssertions();
        Logger.Info($"[sltest] test: {request.Name}");
        ConsoleWindow.DrawTests(_done, request.Total, _failed, _skipped, request.Name);
        if (run.SetupError != null) _errors.Add(run.SetupError);
        if (request.NewClient)
        {
            ReferenceHub previous = TestContext.RealClient(out Player client) ? client.ReferenceHub : null;
            yield return run.WaitForClient(previous, _errors.Add);
        }
        yield return run.ResetPlayers(context);

        object instance = null;
        if (_errors.Count == 0) Attempt(() => instance = CreateInstance(request));
        foreach (SessionCall call in request.SetUp.Append(request.Test))
        {
            if (_errors.Count == 0) yield return Invoke(call, instance, request.TimeoutSeconds);
        }
        // Even after a failure, as the test frameworks do.
        if (instance != null)
        {
            foreach (SessionCall call in request.TearDown)
                yield return Invoke(call, instance, request.TimeoutSeconds);
        }
        yield return context.RemoveExtras();

        Attempt(FrameworkPlugin.FlushCoverage);
        SessionReply reply = CreateReply(request, run.Results.Skip(firstCheck).ToList());
        Logger.Info($"[sltest] {reply.Outcome}: {request.Name}");
        _done++;
        if (reply.Outcome == SessionOutcome.Failed) _failed++;
        if (reply.Outcome == SessionOutcome.Skipped) _skipped++;
        ConsoleWindow.DrawTests(_done, request.Total, _failed, _skipped, "");
        try
        {
            reply.Write(_writer);
            _writer.Flush();
        }
        catch (IOException)
        {
            _isOver = true;
        }
    }

    private object CreateInstance(SessionRequest request)
    {
        Type type = Assembly.Load(request.Test.Assembly).GetType(request.Class, throwOnError: true);
        return Activator.CreateInstance(type, AnyInstance, null, request.ConstructorArguments, null);
    }

    /// <summary>
    /// Calls a method and waits for the Task or the coroutine it returns.
    /// </summary>
    private IEnumerator Invoke(SessionCall call, object instance, double timeout)
    {
        Task task = null;
        Attempt(() =>
        {
            MethodInfo method = call.Find();
            task = ToTask(method.Invoke(method.IsStatic ? null : instance, call.Arguments));
        });
        if (task == null) yield break;

        yield return TestContext.WaitUntil(() => task.IsCompleted, (float)timeout, 0f);
        if (!task.IsCompleted) _errors.Add(new TimeoutException($"Not finished after {timeout} s."));
        else Attempt(() => task.GetAwaiter().GetResult());
    }

    private Task ToTask(object returned) => returned switch
    {
        null => null,
        Task task => task,
        IEnumerator coroutine => run.RunAsTask(coroutine),
        // ValueTask: not the same type for the game and for a .NET Framework DLL.
        _ => returned.GetType().GetMethod("AsTask", Type.EmptyTypes)?.Invoke(returned, null) as Task,
    };

    private void Attempt(Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            _errors.Add(TestRun.Unwrap(exception));
        }
    }

    private SessionReply CreateReply(SessionRequest request, List<CheckResult> checks)
    {
        var failures = _errors.Where(error => !TestRun.IsSkip(error) && !TestRun.IsSuccess(error)).ToList();
        Exception skip = _errors.FirstOrDefault(TestRun.IsSkip);
        var failedChecks = checks.Where(check => check.Outcome == CheckOutcome.Failed).ToList();
        var reply = new SessionReply { Output = string.Join(Environment.NewLine, checks) };
        if (failures.Count > 0 || failedChecks.Count > 0)
        {
            string test = $"{request.Class}.{request.Name}";
            reply.Outcome = SessionOutcome.Failed;
            reply.Message = string.Join(Environment.NewLine, failures.Select(Describe).Concat(failedChecks.Select(check => $"{check}")));
            reply.StackTrace = string.Join(
                Environment.NewLine,
                failures.SelectMany(StackLines.Read).Concat(failedChecks.Select(check => StackLines.Format(test, check.File, check.Line))));
        }
        else if (skip != null || (checks.Count > 0 && checks.All(check => check.Outcome == CheckOutcome.Skipped)))
        {
            reply.Outcome = SessionOutcome.Skipped;
            reply.Message = skip?.Message ?? string.Join(Environment.NewLine, checks);
        }
        return reply;
    }

    /// <summary>
    /// The type says nothing more for an assertion.
    /// </summary>
    private static string Describe(Exception exception)
    {
        string type = exception.GetType().Name;
        bool isAssertion = type.Contains("Assert") || type.StartsWith("Xunit", StringComparison.Ordinal)
            || exception.GetType().Namespace?.StartsWith("Xunit", StringComparison.Ordinal) == true;
        return isAssertion ? exception.Message : $"{exception.GetType().FullName}: {exception.Message}";
    }

    #endregion
}
