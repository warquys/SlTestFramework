using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SlTest.Runner;

namespace SlTest;

/// <summary>
/// In place of [TestMethod], also with [DataRow]: the test runs inside the server, with the [TestInitialize] and [TestCleanup]
/// methods of its class. [ClassInitialize] stays in the test process, without the game.
/// </summary>
public sealed class GameTestMethodAttribute(
    [CallerFilePath] string file = "",
    [CallerLineNumber] int line = -1) : TestMethodAttribute(file, line)
{
    /// <summary>
    /// Seconds given to the test, and to each [TestInitialize] and [TestCleanup].
    /// </summary>
    public double Timeout { get; set; } = 60;

    public override Task<TestResult[]> ExecuteAsync(ITestMethod testMethod)
    {
        var watch = Stopwatch.StartNew();
        Type type = testMethod.MethodInfo.ReflectedType;
        GameTestResult result = GameSession.Run(new GameTest(type, testMethod.MethodInfo)
        {
            Name = testMethod.TestMethodName,
            Arguments = testMethod.Arguments,
            SetUp = FindMethods<TestInitializeAttribute>(type).Reverse(),
            TearDown = FindMethods<TestCleanupAttribute>(type),
            TimeoutSeconds = Timeout,
        });
        UnitTestOutcome outcome = result.Outcome switch
        {
            GameTestOutcome.Passed => UnitTestOutcome.Passed,
            GameTestOutcome.Skipped => UnitTestOutcome.Inconclusive,
            _ => UnitTestOutcome.Failed,
        };
        var report = new TestResult
        {
            Outcome = outcome,
            Duration = watch.Elapsed,
            LogOutput = result.Output,
            TestFailureException = outcome == UnitTestOutcome.Passed ? null : new GameTestException(result),
        };
        return Task.FromResult<TestResult[]>([report]);
    }

    /// <summary>
    /// Those of the class first, then those of its base classes.
    /// </summary>
    private static IEnumerable<MethodInfo> FindMethods<TAttribute>(Type type) where TAttribute : Attribute
    {
        for (Type current = type; current != null; current = current.BaseType)
        {
            foreach (MethodInfo method in current.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                if (method.GetCustomAttribute<TAttribute>(inherit: false) != null) yield return method;
            }
        }
    }
}
