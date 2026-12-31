using System;
using System.Collections;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace SlTest;

/// <summary>
/// For the tests of NUnit, xUnit and MSTest marked to run in the game, which receive no parameter.
/// </summary>
public static class Game
{
    /// <summary>
    /// False in the test process, true in the server.
    /// </summary>
    public static bool IsRunning => TestRun.Current != null;

    /// <summary>
    /// The dummies, the checks and the questions to the real client.
    /// </summary>
    public static TestContext Test => Run.Context;

    private static TestRun Run => TestRun.Current ?? throw new InvalidOperationException(
        "This code runs outside the game. Mark the test with [InGame] (NUnit), [GameFact] (xUnit) or [GameTestMethod] (MSTest), "
        + "and keep the ordinary tests in another class: they share its set-up methods.");

    /// <summary>
    /// Makes "await" accept what a coroutine would "yield return", such as <see cref="TestContext.SetRole"/>.
    /// </summary>
    public static TaskAwaiter GetAwaiter(this IEnumerator coroutine) => Run.RunAsTask(coroutine).GetAwaiter();

    /// <summary>
    /// The same for WaitForSeconds and the other instructions of Unity.
    /// </summary>
    public static TaskAwaiter GetAwaiter(this YieldInstruction instruction) => Wait(instruction).GetAwaiter();

    private static IEnumerator Wait(YieldInstruction instruction)
    {
        yield return instruction;
    }
}
