using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SlTest.Runner;

/// <summary>
/// What the server and the client of a session are made of. The build writes it next to the test DLL (name.sltest), one
/// "key=value" per line; a path can come back several times.
/// </summary>
internal sealed class TestSettings
{
    #region Properties & Variables

    public const string Extension = ".sltest";

    /// <summary>
    /// The test DLL that the server loads: the .NET Framework one, even when the test process runs on another .NET.
    /// </summary>
    public string Tests
    {
        get
        {
            string path = ReadOne("Tests");
            // The tests of xUnit are a program.
            string program = Path.ChangeExtension(path, ".exe");
            if (File.Exists(path)) return path;

            return File.Exists(program) ? program : throw new FileNotFoundException(
                "The game needs the .NET Framework build of the tests: TargetFrameworks must contain net48.", path);
        }
    }

    /// <summary>
    /// Folder of the dedicated server.
    /// </summary>
    public string Server => ReadOne("Server");

    /// <summary>
    /// The server part of a release of Anomaly: plugins\global and dependencies\global.
    /// </summary>
    public string Anomaly => ReadOne("Anomaly");

    /// <summary>
    /// SlTest.Framework.dll, the plugin that runs the tests.
    /// </summary>
    public string Framework => ReadOne("Framework");

    public IReadOnlyList<string> Plugins => ReadLibraries("Plugin");
    public IReadOnlyList<string> Dependencies => ReadLibraries("Dependency");

    /// <summary>
    /// Folders copied over the data of the server (SCP Secret Laboratory).
    /// </summary>
    public IReadOnlyList<string> ServerData => ReadAll("ServerData");

    /// <summary>
    /// The ~/.sltest folder.
    /// </summary>
    public string Home => ReadOne("Home");

    /// <summary>
    /// Folder of the modded game, and what is added to its Mods folder during the session.
    /// </summary>
    public string Client => ReadOne("Client");
    public IReadOnlyList<string> ClientMods => ReadLibraries("ClientMod");

    /// <summary>
    /// File names of mods set aside during the session.
    /// </summary>
    public IReadOnlyList<string> DisabledClientMods => ReadAll("DisabledClientMod");

    /// <summary>
    /// Start the real client: UseClient of the build, or SLTEST_CLIENT.
    /// </summary>
    public bool UsesClient => IsOn("UseClient", "SLTEST_CLIENT");

    /// <summary>
    /// Always the same port with the client, which remembers the servers it trusts by their address.
    /// </summary>
    public int ClientPort => int.TryParse(ReadOne("ClientPort"), out int port) ? port : 7778;

    /// <summary>
    /// With a window: ShowClient of the build, or SLTEST_SHOW_CLIENT.
    /// </summary>
    public bool ShowsClient => IsOn("ShowClient", "SLTEST_SHOW_CLIENT");

    /// <summary>
    /// The server has a window: ShowServer of the build, or SLTEST_SHOW_SERVER.
    /// </summary>
    public bool ShowsServer => IsOn("ShowServer", "SLTEST_SHOW_SERVER");

    /// <summary>
    /// Where the logs, the screenshots and the measurements go: "sltest", next to the test DLL.
    /// </summary>
    public string Output => Path.Combine(_folder, "sltest");

    /// <summary>
    /// Of the DLL that the test framework runs.
    /// </summary>
    private readonly string _folder;

    private readonly ILookup<string, string> _values;

    #endregion

    #region Constructor & Destructor

    public TestSettings(IEnumerable<string> lines, string folder)
    {
        _folder = folder;
        _values = lines
            .Select(line => line.Split(['='], 2))
            .Where(parts => parts.Length == 2 && parts[1].Trim().Length > 0)
            .ToLookup(parts => parts[0].Trim(), parts => parts[1].Trim(), StringComparer.OrdinalIgnoreCase);
    }

    #endregion

    #region Methods

    public static TestSettings Load(string testAssembly)
    {
        string path = Path.ChangeExtension(testAssembly, Extension);
        if (!File.Exists(path))
            throw new FileNotFoundException("The build did not write the settings of the server: is the package referenced?", path);

        return new TestSettings(File.ReadAllLines(path), Path.GetDirectoryName(testAssembly));
    }

    private string ReadOne(string key) => _values[key].LastOrDefault() ?? "";

    private List<string> ReadAll(string key) => _values[key].ToList();

    /// <summary>
    /// The copy next to the tests, if there is one: a code coverage tool instruments the DLLs of this folder just before the run.
    /// </summary>
    private List<string> ReadLibraries(string key)
        => ReadAll(key)
            .Select(path => (Path: path, Copy: Path.Combine(_folder, Path.GetFileName(path))))
            .Select(library => File.Exists(library.Copy) ? library.Copy : library.Path)
            .ToList();

    /// <summary>
    /// The coverage tool of Microsoft is running, but it did not touch the DLLs of the tests (it keeps the originals as .orig): it only
    /// watches this process, not the game.
    /// </summary>
    public bool IsCoverageBlind
        => Environment.GetEnvironmentVariable("CODE_COVERAGE_SESSION_NAME") != null && !Directory.EnumerateFiles(_folder, "*.dll.orig").Any();

    private bool IsOn(string key, string variable)
    {
        string value = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrEmpty(value)) value = ReadOne(key);
        return value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase);
    }

    #endregion
}
