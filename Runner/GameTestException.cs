using System;

namespace SlTest.Runner;

/// <summary>
/// A failure that happened in the server, with its stack trace: the test frameworks show it as if the test had run here.
/// </summary>
public sealed class GameTestException(GameTestResult result) : Exception(result.Message)
{
    public override string StackTrace { get; } = result.StackTrace;

    public override string ToString() => Message + Environment.NewLine + StackTrace;
}
