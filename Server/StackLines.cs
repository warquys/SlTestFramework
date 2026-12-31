using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;

namespace SlTest;

/// <summary>
/// Stack traces as .NET writes them ("at method in file:line 12"), which editors turn into links; Mono has its own format.
/// </summary>
internal static class StackLines
{
    #region Properties & Variables

    /// <summary>
    /// Coroutines and async methods: "&lt;Method&gt;d__3.MoveNext".
    /// </summary>
    private static readonly Regex StateMachine = new(@"^<(?<method>[^>]+)>d", RegexOptions.CultureInvariant);

    private static readonly string[] Plumbing = ["System", "Mono", "NUnit", "Xunit", "Microsoft.VisualStudio.TestTools"];

    #endregion

    #region Methods

    /// <summary>
    /// The calls that led to an exception, without those of the test frameworks and of .NET.
    /// </summary>
    public static IEnumerable<string> Read(Exception exception)
        => (new StackTrace(exception, true).GetFrames() ?? [])
            .Where(frame => IsUseful(frame.GetMethod()))
            .Select(frame => Format(ReadName(frame.GetMethod()), frame.GetFileName(), frame.GetFileLineNumber()));

    public static string Format(string method, string file, int line)
        => string.IsNullOrEmpty(file) || line == 0 ? $"   at {method}()" : $"   at {method}() in {file}:line {line}";

    private static bool IsUseful(MethodBase method)
    {
        Type type = method?.DeclaringType;
        if (type == null || type.Assembly == typeof(StackLines).Assembly) return false;

        string space = type.Namespace ?? "";
        return !Plumbing.Any(root => space == root || space.StartsWith(root + ".", StringComparison.Ordinal));
    }

    private static string ReadName(MethodBase method)
    {
        Type type = method.DeclaringType;
        Match machine = StateMachine.Match(type.Name);
        return machine.Success && type.DeclaringType != null
            ? $"{type.DeclaringType.FullName}.{machine.Groups["method"].Value}"
            : $"{type.FullName}.{method.Name}";
    }

    #endregion
}
