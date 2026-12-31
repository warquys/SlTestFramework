using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Exporters;
using BenchmarkDotNet.Exporters.Json;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Loggers;
using BenchmarkDotNet.Reports;
using BenchmarkDotNet.Running;
using BenchmarkDotNet.Toolchains;
using BenchmarkDotNet.Toolchains.InProcess.NoEmit;
using SlTest.Protocol;

namespace SlTest;

/// <summary>
/// BenchmarkDotNet classes, run by a test inside the real server.
/// </summary>
public static class BenchmarkExtensions
{
    /// <summary>
    /// Unity objects refuse any other thread.
    /// </summary>
    private static readonly IToolchain MainThread
        = InProcessNoEmitToolchain.From(new InProcessNoEmitSettings { ExecuteOnSeparateThread = false });

    /// <summary>
    /// Runs the [Benchmark] methods of a class on the main thread, where they can use the game. The server does nothing else
    /// meanwhile: a connected client would time out. Passes when every method was measured; the reports are written in
    /// sltest/benchmarks, next to the test DLL.
    /// </summary>
    /// <param name="test">The current test.</param>
    /// <param name="name">Name of the check.</param>
    /// <param name="verify">Further checks on the results, such as a time that must not be exceeded.</param>
    /// <param name="config">Added to the attributes of the class (jobs, columns, exporters).</param>
    /// <param name="file">Given by the compiler: the place shown for a failure.</param>
    /// <param name="line">The same.</param>
    public static IEnumerator Benchmark<TBenchmarks>(
        this TestContext test,
        string name,
        Action<Summary> verify = null,
        IConfig config = null,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0)
    {
        // The results of the previous checks are written before the server stops answering.
        yield return null;
        Summary summary = BenchmarkRunner.Run<TBenchmarks>(CreateConfig(config));
        var reports = summary.Reports.ToList();
        bool isMeasured = reports.Count > 0 && reports.All(report => report.Success && report.ResultStatistics != null);
        IEnumerable<string> details = isMeasured
            ? reports.Select(Describe)
            : summary.ValidationErrors.Select(error => error.Message).DefaultIfEmpty("not measured, see the reports");
        test.Check(name, isMeasured, string.Join("; ", details), file, line);
        if (isMeasured) verify?.Invoke(summary);
    }

    /// <summary>
    /// Mean time of a [Benchmark] method, in nanoseconds (the slowest one when it has parameters or several jobs).
    /// </summary>
    public static double MeanOf(this Summary summary, string method)
        => summary.Reports
            .Where(report => report.BenchmarkCase.Descriptor.WorkloadMethod.Name == method)
            .Max(report => report.ResultStatistics.Mean);

    /// <summary>
    /// The mutator changes every job, those of the attributes included: a separate process would not have the game.
    /// </summary>
    private static IConfig CreateConfig(IConfig added)
    {
        ManualConfig config = ManualConfig.CreateEmpty()
            .AddColumnProvider(DefaultColumnProviders.Instance)
            .AddLogger(NullLogger.Instance)
            .AddExporter(MarkdownExporter.GitHub, JsonExporter.Full)
            .AddJob(new Job().WithToolchain(MainThread).AsMutator())
            .WithArtifactsPath(TestPaths.Output("benchmarks"));
        if (added != null) config.Add(added);
        return config;
    }

    private static string Describe(BenchmarkReport report)
    {
        FormattableString text
            = $"{report.BenchmarkCase.Descriptor.WorkloadMethodDisplayInfo} {report.ResultStatistics.Mean:0.0} ns";
        return text.ToString(CultureInfo.InvariantCulture);
    }
}
