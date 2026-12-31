using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using LabApi.Features.Wrappers;
using NetworkManagerUtils.Dummies;
using SlTest.Protocol;
using UnityEngine;
using Logger = LabApi.Features.Console.Logger;

namespace SlTest;

/// <summary>
/// The run of this server: waits until the game is ready, then lets <see cref="TestSession"/> run the tests.
/// </summary>
internal sealed class TestRun : MonoBehaviour
{
    #region Properties & Variables

    private const float ServerTimeout = 30f;
    private const float ClientTimeout = 240f;
    private const float ClientDataTimeout = 60f;
    /// <summary>
    /// Assert.Ignore, Assert.Inconclusive and Assert.Skip of NUnit, MSTest and xUnit: by name, none of them is referenced.
    /// </summary>
    private static readonly HashSet<string> SkipExceptions
        = ["IgnoreException", "InconclusiveException", "AssertInconclusiveException", "SkipException"];

    public static TestRun Current { get; private set; }

    internal readonly Dictionary<int, TestReply> Replies = [];

    /// <summary>
    /// Null until the server is ready.
    /// </summary>
    internal TestContext Context { get; private set; }

    /// <summary>
    /// Why no test can run, if the preparation failed.
    /// </summary>
    internal Exception SetupError { get; private set; }

    internal IReadOnlyList<CheckResult> Results => _results;

    private readonly List<CheckResult> _results = [];
    private readonly List<TestFixture> _fixtures = [];

    #endregion

    #region Methods

    public static void Begin()
    {
        SessionCleanup.WatchTestProcess();
        var owner = new GameObject("SlTest.Run");
        DontDestroyOnLoad(owner);
        TestRun run = owner.AddComponent<TestRun>();
        Current = run;
        run.StartCoroutine(run.Play());
    }

    internal void Check(string name, bool isOk, string detail, string file = "", int line = 0)
    {
        var result = new CheckResult(name, isOk ? CheckOutcome.Passed : CheckOutcome.Failed, detail, file, line);
        _results.Add(result);
        if (isOk) Logger.Info($"[sltest] {result}");
        else Logger.Error($"[sltest] {result}");
    }

    internal void Skip(string name, string why)
    {
        var result = new CheckResult(name, CheckOutcome.Skipped, why);
        _results.Add(result);
        Logger.Warn($"[sltest] {result}");
    }

    internal bool IsClientReady(Player client) => _fixtures.All(fixture => fixture.IsClientReady(client));

    private void Update() => ClientRegistry.Ping();

    private IEnumerator Play()
    {
        // The other plugins finish loading before the test DLL is touched.
        yield return TestContext.WaitUntil(() => FrameworkPlugin.ServerReady, ServerTimeout, 0.5f);
        // A server without players slows down to one frame per second.
        IdleMode.PauseIdleMode = true;
        CreateFixtures();
        yield return WaitForServer();

        Context = new TestContext(this);
        PrepareActors();
        yield return new WaitForSeconds(1.5f);

        yield return new TestSession(this, Context).Serve();

        CleanUp();
        // The test process that started this server has gone.
        SessionCleanup.Run();
        Application.Quit();
    }

    private void PrepareActors()
    {
        Prepare("actors", () =>
        {
            Context.Actor(nameof(TestContext.Target));
            Context.Actor(nameof(TestContext.Plain));
        });
        foreach (TestFixture fixture in _fixtures)
            Prepare(fixture.GetType().Name, () => fixture.BeforeRun(Context));
    }

    /// <summary>
    /// What fails here fails every test: they would not run in the state they expect.
    /// </summary>
    private void Prepare(string step, Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            Exception cause = Unwrap(exception);
            Logger.Error($"[sltest] {step}: {cause}");
            SetupError ??= new InvalidOperationException($"{step}: {cause.Message}", cause);
        }
    }

    private void CleanUp()
    {
        foreach (TestFixture fixture in _fixtures)
            WarnOnError("cleanup", fixture.AfterRun);
        WarnOnError("cleanup", DummyUtils.DestroyAllDummies);
    }

    private void CreateFixtures() => Prepare("test DLL", () =>
    {
        IEnumerable<Type> types = FrameworkPlugin.LoadTests()
            .Where(type => !type.IsAbstract && typeof(TestFixture).IsAssignableFrom(type));
        foreach (Type type in types)
            _fixtures.Add((TestFixture)Activator.CreateInstance(type, nonPublic: true));
        if (_fixtures.Count == 0) _fixtures.Add(new DefaultFixture());
    });

    /// <summary>
    /// Server ready, then (optionally) a test client, then the round.
    /// </summary>
    private IEnumerator WaitForServer()
    {
        yield return TestContext.WaitUntil(() => _fixtures.All(fixture => fixture.IsServerReady), ServerTimeout, 0.5f);
        yield return new WaitForSeconds(1f);
        if (Environment.GetEnvironmentVariable("SLTEST_CLIENT") == "1") yield return WaitForClient(null, error => Prepare("client", () => throw error));

        // Dummies count as players: without the lock, the round could end during the tests.
        Round.IsLocked = true;
        if (!Round.IsRoundStarted)
        {
            Round.Start();
            yield return TestContext.WaitUntil(() => Round.IsRoundStarted, 5f, 0.25f);
            yield return new WaitForSeconds(1.5f);
        }
        Logger.Info("[sltest] the server is ready.");
    }

    /// <summary>
    /// <paramref name="previous"/>: the client that has just been closed, which the server may not have noticed yet.
    /// </summary>
    internal IEnumerator WaitForClient(ReferenceHub previous, Action<Exception> onError)
    {
        Player client = null;
        Logger.Info("[sltest] waiting for the modded game.");
        float start = Time.realtimeSinceStartup;
        yield return TestContext.WaitUntil(
            () =>
            {
                ConsoleWindow.DrawWait("Waiting for the modded game", Time.realtimeSinceStartup - start, ClientTimeout);
                return TestContext.RealClient(out client) && client.ReferenceHub != previous;
            },
            ClientTimeout,
            1f);
        if (client == null || client.ReferenceHub == previous)
        {
            onError(new TimeoutException(
                $"not connected after {ClientTimeout} s. The first time, run a test with the property SlTestShowClient and accept the "
                + "server in the game. Its log: MelonLoader/Latest.log, in the folder of the game."));
            yield break;
        }

        yield return TestContext.WaitUntil(
            () => IsClientReady(client),
            ClientDataTimeout,
            0.5f);
        // The client finishes loading.
        yield return new WaitForSeconds(2f);
    }

    /// <summary>
    /// Every test starts from the same state.
    /// </summary>
    internal IEnumerator ResetPlayers(TestContext context)
    {
        var players = context.Actors.ToList();
        if (TestContext.RealClient(out Player client)) players.Add(client);
        foreach (Player player in players)
        {
            foreach (TestFixture fixture in _fixtures)
                WarnOnError("reset", () => fixture.Reset(player));
        }

        yield return new WaitForSeconds(0.5f);
    }

    /// <summary>
    /// Runs a coroutine and those it chains; an exception ends them without stopping the run.
    /// </summary>
    private static IEnumerator Drive(Func<IEnumerator> start, Action<Exception> onError)
    {
        var stack = new Stack<IEnumerator>();
        try
        {
            stack.Push(start());
        }
        catch (Exception exception)
        {
            onError(exception);
        }

        while (stack.Count > 0)
        {
            object step;
            try
            {
                if (!stack.Peek().MoveNext())
                {
                    stack.Pop();
                    continue;
                }
                step = stack.Peek().Current;
            }
            catch (Exception exception)
            {
                onError(exception);
                DisposeAll(stack);
                yield break;
            }

            if (step is IEnumerator nested) stack.Push(nested);
            else yield return step;
        }
    }

    /// <summary>
    /// The finally blocks of the coroutines that were waiting for the one that failed.
    /// </summary>
    private static void DisposeAll(Stack<IEnumerator> coroutines)
    {
        foreach (IDisposable coroutine in coroutines.OfType<IDisposable>())
            WarnOnError("cleanup", coroutine.Dispose);
    }

    /// <summary>
    /// A coroutine that async code can await.
    /// </summary>
    internal Task RunAsTask(IEnumerator coroutine)
    {
        var completion = new TaskCompletionSource<bool>();
        StartCoroutine(Complete());
        return completion.Task;

        IEnumerator Complete()
        {
            yield return Drive(() => coroutine, exception => completion.TrySetException(exception));
            completion.TrySetResult(true);
        }
    }

    /// <summary>
    /// Outside its own runner, NUnit keeps the failures of all the previous tests and repeats them in the next one.
    /// </summary>
    internal static void ForgetAssertions()
    {
        Type type = AppDomain.CurrentDomain.GetAssemblies()
            .FirstOrDefault(assembly => assembly.GetName().Name == "nunit.framework")?
            .GetType("NUnit.Framework.Internal.TestExecutionContext");
        if (type == null) return;

        WarnOnError("NUnit", () =>
        {
            object context = type.GetProperty("CurrentContext").GetValue(null);
            object test = type.GetProperty("CurrentTest").GetValue(context);
            object result = test.GetType().GetMethod("MakeTestResult").Invoke(test, null);
            type.GetProperty("CurrentResult").SetValue(context, result);
        });
    }

    internal static Exception Unwrap(Exception exception)
        => exception is TargetInvocationException { InnerException: { } inner } ? inner : exception;

    internal static bool IsSkip(Exception exception) => SkipExceptions.Contains(exception.GetType().Name);

    /// <summary>
    /// Assert.Pass of NUnit.
    /// </summary>
    internal static bool IsSuccess(Exception exception) => exception.GetType().Name == "SuccessException";

    private static void WarnOnError(string step, Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            Logger.Warn($"[sltest] {step}: {exception.Message}");
        }
    }

    #endregion
}
