using System.IO;

namespace SlTest;

internal enum CheckOutcome
{
    Passed,
    Failed,
    Skipped,
}

/// <summary>
/// One line of the output of a test.
/// </summary>
internal readonly struct CheckResult(string name, CheckOutcome outcome, string detail, string file = "", int line = 0)
{
    public readonly CheckOutcome Outcome = outcome;

    /// <summary>
    /// Where the test made the check.
    /// </summary>
    public readonly string File = file;
    public readonly int Line = line;

    public override string ToString()
    {
        string text = Outcome switch
        {
            CheckOutcome.Passed => $"PASS  {name}",
            CheckOutcome.Failed => $"FAIL  {name}",
            _ => $"SKIP  {name}",
        };
        if (!string.IsNullOrEmpty(detail)) text += $"  ({detail})";
        if (Outcome == CheckOutcome.Failed && Line > 0) text += $"  [{Path.GetFileName(File)}:{Line}]";
        return text;
    }
}
