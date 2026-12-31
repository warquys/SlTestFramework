using System;
using System.Text;

namespace SlTest.Runner;

/// <summary>
/// What the test process is doing before the first test, which can take a minute. Shown at once if the test framework allows it, and
/// in the output of the first test.
/// </summary>
public static class SessionLog
{
    #region Properties & Variables

    /// <summary>
    /// Set by the package of each test framework.
    /// </summary>
    public static Action<string> Output { get; set; }

    private static readonly StringBuilder Lines = new();

    #endregion

    #region Methods

    internal static void Write(string text)
    {
        string line = $"[sltest] {DateTime.Now:HH:mm:ss}  {text}";
        Lines.AppendLine(line);
        Output?.Invoke(line);
    }

    /// <summary>
    /// What was written since the last call.
    /// </summary>
    internal static string Take()
    {
        string lines = Lines.ToString();
        Lines.Clear();
        return lines;
    }

    #endregion
}
