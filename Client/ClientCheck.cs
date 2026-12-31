namespace SlTest;

/// <summary>
/// Required on every class that holds <see cref="ClientCheckAttribute"/> methods.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ClientCheckClassAttribute : Attribute
{
}

/// <summary>
/// Answers a question from the server: a static method "bool? Name(ClientRequest request)" in a
/// <see cref="ClientCheckClassAttribute"/> class of a mod that references SlTest.Client.
/// Returns <see langword="true"/> (passed), <see langword="false"/> (failed) or <see langword="null"/> (not finished:
/// called again on the next frame, to measure over time).
/// A project's check replaces a built-in one of the same name.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class ClientCheckAttribute : Attribute
{
    /// <summary>
    /// Name of the question: the "kind" of t.Ask on the server side.
    /// </summary>
    public string Kind { get; }

    /// <summary>
    /// If positive: a failure is retried until this delay (the game needs time). Must stay below the server's delay.
    /// </summary>
    public double Timeout { get; set; }

    /// <summary>
    /// With <see cref="Timeout"/>: how long the success must last before answering.
    /// </summary>
    public double Hold { get; set; }

    public ClientCheckAttribute(string kind) => Kind = kind;
}

/// <summary>
/// A question in progress.
/// </summary>
public sealed class ClientRequest
{
    public string Arg { get; internal set; } = "";

    /// <summary>
    /// Explanation sent back to the server with the result.
    /// </summary>
    public string Detail { get; set; } = "";

    /// <summary>
    /// First call for this question.
    /// </summary>
    public bool First { get; internal set; } = true;

    /// <summary>
    /// For the method's own use, from one call to the next.
    /// </summary>
    public object State { get; set; }

    /// <summary>
    /// Fails with an explanation: <c>return request.Fail("...")</c>.
    /// </summary>
    public bool Fail(string detail)
    {
        Detail = detail;
        return false;
    }
}
