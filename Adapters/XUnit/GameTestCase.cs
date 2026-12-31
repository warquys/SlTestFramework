using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using SlTest.Runner;
using Xunit;
using Xunit.Sdk;
using Xunit.v3;

namespace SlTest;

/// <summary>
/// Created by xUnit.
/// </summary>
public sealed class GameFactDiscoverer : FactDiscoverer
{
    protected override IXunitTestCase CreateTestCase(
        ITestFrameworkDiscoveryOptions discoveryOptions,
        IXunitTestMethod testMethod,
        IFactAttribute factAttribute)
        => GameTestCase.From(base.CreateTestCase(discoveryOptions, testMethod, factAttribute));
}

/// <summary>
/// Created by xUnit.
/// </summary>
public sealed class GameTheoryDiscoverer : TheoryDiscoverer
{
    protected override async ValueTask<IReadOnlyCollection<IXunitTestCase>> CreateTestCasesForDataRow(
        ITestFrameworkDiscoveryOptions discoveryOptions,
        IXunitTestMethod testMethod,
        ITheoryAttribute theoryAttribute,
        ITheoryDataRow dataRow,
        object[] testMethodArguments)
    {
        IReadOnlyCollection<IXunitTestCase> cases = await base.CreateTestCasesForDataRow(
            discoveryOptions,
            testMethod,
            theoryAttribute,
            dataRow,
            testMethodArguments);
        return cases.Select(GameTestCase.From).ToList();
    }
}

/// <summary>
/// A test case of xUnit whose method runs in the server.
/// </summary>
public sealed class GameTestCase : XunitTestCase, ISelfExecutingXunitTestCase
{
    #region Constructor & Destructor

    /// <summary>
    /// For the deserializer of xUnit.
    /// </summary>
    [Obsolete("Called by the deserializer; should only be called by deriving classes for deserialization purposes")]
    [EditorBrowsable(EditorBrowsableState.Never)]
    public GameTestCase()
    {
    }

    private GameTestCase(XunitTestCase source) : base(
        source.TestMethod,
        source.TestCaseDisplayName,
        source.UniqueID,
        source.Explicit,
        source.SkipExceptions,
        source.SkipReason,
        source.SkipType,
        source.SkipUnless,
        source.SkipWhen,
        source.Traits,
        source.TestMethodArguments,
        source.SourceFilePath,
        source.SourceLineNumber,
        source.Timeout)
    {
    }

    #endregion

    #region Methods

    /// <summary>
    /// Leaves the cases that only report an error of discovery.
    /// </summary>
    internal static IXunitTestCase From(IXunitTestCase source)
        => source.GetType() == typeof(XunitTestCase) ? new GameTestCase((XunitTestCase)source) : source;

    public async ValueTask<RunSummary> Run(
        ExplicitOption explicitOption,
        IMessageBus messageBus,
        object[] constructorArguments,
        ExceptionAggregator aggregator,
        CancellationTokenSource cancellationTokenSource)
    {
        IReadOnlyCollection<IXunitTest> tests = await aggregator.RunAsync(CreateTests, []);
        return await GameTestCaseRunner.Instance.Run(
            this,
            tests,
            messageBus,
            aggregator,
            cancellationTokenSource,
            TestCaseDisplayName,
            SkipReason,
            explicitOption,
            constructorArguments);
    }

    #endregion

    #region Nested

    private sealed class GameTestCaseRunner : XunitTestCaseRunner
    {
        public static new GameTestCaseRunner Instance { get; } = new();

        protected override ValueTask<RunSummary> RunTest(XunitTestCaseRunnerContext ctxt, IXunitTest test)
            => new GameTestRunner().Run(
                test,
                ctxt.MessageBus,
                ctxt.ConstructorArguments,
                ctxt.ExplicitOption,
                ctxt.Aggregator.Clone(),
                ctxt.CancellationTokenSource,
                ctxt.BeforeAfterTestAttributes);
    }

    private sealed class GameTestRunner : XunitTestRunner
    {
        private const double DefaultTimeout = 60;

        /// <summary>
        /// Put by xUnit in the message of its exception, and put again here.
        /// </summary>
        private const string SkipPrefix = "$XunitDynamicSkip$";

        /// <summary>
        /// The class is created in the server.
        /// </summary>
        protected override bool IsTestClassCreatable(XunitTestRunnerContext ctxt) => false;

        protected override ValueTask<TimeSpan> InvokeTest(XunitTestRunnerContext ctxt, object testClassInstance)
            => ExecutionTimer.MeasureAsync(() => ctxt.Aggregator.RunAsync(() =>
            {
                RunInServer(ctxt);
                return default;
            }));

        private static void RunInServer(XunitTestRunnerContext ctxt)
        {
            SessionLog.Output = Xunit.TestContext.Current.SendDiagnosticMessage;
            Type type = ctxt.Test.TestMethod.TestClass.Class;
            GameTestResult result = GameSession.Run(new GameTest(type, ctxt.TestMethod)
            {
                Name = ctxt.Test.TestDisplayName,
                Arguments = ctxt.TestMethodArguments,
                ConstructorArguments = ctxt.ConstructorArguments,
                SetUp = FindImplementations(type, (typeof(IAsyncLifetime), nameof(IAsyncLifetime.InitializeAsync))),
                TearDown = FindImplementations(
                    type,
                    (typeof(IAsyncDisposable), nameof(IAsyncDisposable.DisposeAsync)),
                    (typeof(IDisposable), nameof(IDisposable.Dispose))).Take(1),
                TimeoutSeconds = ctxt.Test.Timeout > 0 ? ctxt.Test.Timeout / 1000.0 : DefaultTimeout,
            });
            if (result.Output.Length > 0) Xunit.TestContext.Current.TestOutputHelper?.WriteLine(result.Output);
            if (result.Outcome == GameTestOutcome.Skipped) Assert.Skip(result.Message.Replace(SkipPrefix, ""));
            if (result.Outcome == GameTestOutcome.Failed) throw new GameTestException(result);
        }

        private static IEnumerable<MethodInfo> FindImplementations(Type type, params (Type Interface, string Method)[] members)
            => members
                .Where(member => member.Interface.IsAssignableFrom(type))
                .Select(member => type.GetInterfaceMap(member.Interface))
                .SelectMany(map => map.TargetMethods.Where((_, i) => members.Any(member => member.Method == map.InterfaceMethods[i].Name)));
    }

    #endregion
}
