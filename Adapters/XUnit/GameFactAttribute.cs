using System.Runtime.CompilerServices;
using Xunit;
using Xunit.v3;

namespace SlTest;

/// <summary>
/// In place of [Fact]: the test runs inside the server, with the constructor and the Dispose of its class.
/// </summary>
[XunitTestCaseDiscoverer(typeof(GameFactDiscoverer))]
public sealed class GameFactAttribute(
    [CallerFilePath] string file = null,
    [CallerLineNumber] int line = -1) : FactAttribute(file, line);

/// <summary>
/// In place of [Theory], with [InlineData] or [MemberData]: each row runs inside the server.
/// </summary>
[XunitTestCaseDiscoverer(typeof(GameTheoryDiscoverer))]
public sealed class GameTheoryAttribute(
    [CallerFilePath] string file = null,
    [CallerLineNumber] int line = -1) : TheoryAttribute(file, line);
