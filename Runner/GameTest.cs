using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using SlTest.Protocol;

namespace SlTest.Runner;

/// <summary>
/// A test found by NUnit, xUnit or MSTest, to run in the server.
/// </summary>
public sealed class GameTest(Type type, MethodInfo method)
{
    /// <summary>
    /// With its arguments, as shown to the user.
    /// </summary>
    public string Name { get; set; } = method.Name;

    public object[] Arguments { get; set; } = [];
    public object[] ConstructorArguments { get; set; } = [];

    /// <summary>
    /// Called before the test, in this order, on the same instance.
    /// </summary>
    public IEnumerable<MethodInfo> SetUp { get; set; } = [];

    /// <summary>
    /// Called after it, even if it failed.
    /// </summary>
    public IEnumerable<MethodInfo> TearDown { get; set; } = [];

    /// <summary>
    /// For each of these methods.
    /// </summary>
    public double TimeoutSeconds { get; set; } = 60;

    /// <summary>
    /// In-game tests of the test DLL, for the progress bar of the server's window; 0 if unknown.
    /// </summary>
    public int Total { get; set; }

    internal bool NeedsNewClient
        => method.IsDefined(typeof(NewClientAttribute), inherit: true) || type.IsDefined(typeof(NewClientAttribute), inherit: true);

    internal Assembly Assembly => type.Assembly;

    internal SessionRequest CreateRequest(bool isClientNew) => new()
    {
        Name = Name,
        Class = type.FullName,
        ConstructorArguments = ConstructorArguments ?? [],
        SetUp = SetUp.Select(step => CreateCall(step, [])).ToList(),
        Test = CreateCall(method, Arguments ?? []),
        TearDown = TearDown.Select(step => CreateCall(step, [])).ToList(),
        TimeoutSeconds = TimeoutSeconds,
        Total = Total,
        NewClient = isClientNew,
    };

    private static SessionCall CreateCall(MethodInfo method, object[] arguments)
        => method.IsGenericMethod || method.DeclaringType.IsGenericType
            ? throw new NotSupportedException($"{method.DeclaringType}.{method.Name}: a generic test cannot run in the game.")
            : new SessionCall
            {
                Assembly = method.Module.Assembly.GetName().Name,
                Class = method.DeclaringType.FullName,
                Method = method.Name,
                Parameters = SessionCall.ReadParameters(method),
                Arguments = arguments,
            };
}

public enum GameTestOutcome
{
    Passed,
    Failed,
    Skipped,
}

/// <summary>
/// What happened in the server.
/// </summary>
public sealed class GameTestResult
{
    public GameTestOutcome Outcome { get; }
    public string Message { get; }

    /// <summary>
    /// With the files and lines of the test.
    /// </summary>
    public string StackTrace { get; }

    /// <summary>
    /// The checks made with TestContext, one per line.
    /// </summary>
    public string Output { get; }

    internal GameTestResult(SessionReply reply, string log)
    {
        Outcome = reply.Outcome switch
        {
            SessionOutcome.Passed => GameTestOutcome.Passed,
            SessionOutcome.Skipped => GameTestOutcome.Skipped,
            _ => GameTestOutcome.Failed,
        };
        Message = reply.Message;
        StackTrace = reply.StackTrace;
        Output = log + reply.Output;
    }
}
