using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;
using NUnit.Framework.Internal.Commands;
using SlTest.Runner;

namespace SlTest;

/// <summary>
/// Runs a [Test] or [TestCase] inside the server, with the [SetUp] and [TearDown] methods of its class. What the class does once
/// for all its tests ([OneTimeSetUp]) stays in the test process, without the game.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class InGameAttribute : NUnitAttribute, IWrapSetUpTearDown
{
    /// <summary>
    /// Seconds given to the test, and to each [SetUp] and [TearDown].
    /// </summary>
    public double Timeout { get; set; } = 60;

    public TestCommand Wrap(TestCommand command) => new InGameCommand(command.Test, Timeout);

    private sealed class InGameCommand(Test test, double timeout) : TestCommand(test)
    {
        public override TestResult Execute(TestExecutionContext context)
        {
            SessionLog.Output = NUnit.Framework.TestContext.Progress.WriteLine;
            Type type = Test.TypeInfo.Type;
            GameTestResult result = GameSession.Run(new GameTest(type, Test.Method.MethodInfo)
            {
                Name = Test.Name,
                Arguments = Test.Arguments,
                ConstructorArguments = FindFixture()?.Arguments,
                SetUp = FindMethods<SetUpAttribute>(type),
                TearDown = FindMethods<TearDownAttribute>(type).Reverse(),
                TimeoutSeconds = timeout,
                Total = CountInGameTests(),
            });
            context.CurrentResult.OutWriter.Write(result.Output);
            ResultState state = result.Outcome switch
            {
                GameTestOutcome.Passed => ResultState.Success,
                GameTestOutcome.Skipped => ResultState.Skipped,
                _ => ResultState.Failure,
            };
            context.CurrentResult.SetResult(state, result.Message, result.StackTrace);
            return context.CurrentResult;
        }

        /// <summary>
        /// In the whole DLL: the filter of the run is not known here.
        /// </summary>
        private int CountInGameTests()
        {
            ITest root = Test;
            while (root.Parent != null)
                root = root.Parent;
            return Count(root);
        }

        private static int Count(ITest test)
            => test.HasChildren
                ? test.Tests.Sum(Count)
                : test.Method?.MethodInfo.IsDefined(typeof(InGameAttribute), inherit: true) == true ? 1 : 0;

        private Test FindFixture()
        {
            ITest parent = Test.Parent;
            while (parent is not (null or NUnit.Framework.Internal.TestFixture))
                parent = parent.Parent;
            return parent as Test;
        }

        /// <summary>
        /// Those of the base classes first.
        /// </summary>
        private static IEnumerable<MethodInfo> FindMethods<TAttribute>(Type type) where TAttribute : Attribute
        {
            var types = new Stack<Type>();
            for (Type current = type; current != null && current != typeof(object); current = current.BaseType)
                types.Push(current);
            return types.SelectMany(current => current.GetMethods(
                    BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                .Where(method => method.GetCustomAttribute<TAttribute>(inherit: false) != null);
        }
    }
}
