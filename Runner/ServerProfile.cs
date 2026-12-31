using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using SlTest.Protocol;

namespace SlTest.Runner;

/// <summary>
/// The user folder of one server, empty at first and deleted afterwards: no plugin, configuration or result of another run, and
/// nothing to restore in the real one.
/// </summary>
internal sealed class ServerProfile : IDisposable
{
    #region Properties & Variables

    private const string Prefix = "sltest-";
    private const string PortFolder = "PORT";
    private const string IdentityFile = "server_identity.yml";

    public string Root { get; }

    /// <summary>
    /// The folder the game calls "SCP Secret Laboratory".
    /// </summary>
    public string Data { get; }

    /// <summary>
    /// Makes the server take this folder for the one of the user.
    /// </summary>
    public IReadOnlyDictionary<string, string> Variables { get; }

    private string _identity;
    private string _keptIdentity;

    #endregion

    #region Constructor & Destructor

    public ServerProfile()
    {
        RemoveAbandoned();
        Root = Path.Combine(Path.GetTempPath(), $"{Prefix}{Process.GetCurrentProcess().Id}-{Guid.NewGuid():N}");
        bool isWindows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
        string roaming = isWindows ? Path.Combine(Root, "AppData", "Roaming") : Path.Combine(Root, ".config");
        Data = Path.Combine(roaming, "SCP Secret Laboratory");
        Directory.CreateDirectory(Data);
        if (isWindows)
        {
            string local = Path.Combine(Root, "AppData", "Local");
            Directory.CreateDirectory(local);
            Variables = new Dictionary<string, string>
            {
                ["USERPROFILE"] = Root,
                ["APPDATA"] = roaming,
                ["LOCALAPPDATA"] = local,
            };
        }
        else
        {
            Variables = new Dictionary<string, string> { ["HOME"] = Root, ["XDG_CONFIG_HOME"] = roaming };
        }
    }

    public void Dispose() => SessionCleanup.TryDelete(Root);

    #endregion

    #region Methods

    /// <summary>
    /// The key by which the client recognizes the server: kept from one session to the next, so that the player accepts it once.
    /// </summary>
    public void KeepIdentity()
    {
        if (_keptIdentity != null && !File.Exists(_keptIdentity) && File.Exists(_identity)) File.Copy(_identity, _keptIdentity);
    }

    public void InstallIdentity(TestSettings settings, int port)
    {
        _identity = Path.Combine(Data, "LabAPI", "configs", port.ToString(), "Anomaly", IdentityFile);
        _keptIdentity = Path.Combine(settings.Home, IdentityFile);
        if (!File.Exists(_keptIdentity)) return;

        Directory.CreateDirectory(Path.GetDirectoryName(_identity));
        File.Copy(_keptIdentity, _identity);
    }

    public void Install(TestSettings settings, int port)
    {
        string labApi = Path.Combine(Data, "LabAPI");
        string plugins = Path.Combine(labApi, "plugins", "global");
        string dependencies = Path.Combine(labApi, "dependencies", "global");
        CopyDirectory(settings.Anomaly, labApi);
        foreach (string folder in settings.ServerData)
            CopyDirectory(folder, Data, port.ToString());
        CopyFiles(settings.Dependencies, dependencies);
        CopyFiles(settings.Plugins, plugins);
        CopyFiles([settings.Framework], plugins);
    }

    private static void CopyFiles(IEnumerable<string> files, string target)
    {
        Directory.CreateDirectory(target);
        foreach (string file in files)
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
    }

    /// <summary>
    /// A folder named PORT takes the port of the server, which changes at each session: LabAPI and the game have a folder of
    /// configuration per port.
    /// </summary>
    private static void CopyDirectory(string source, string target, string port = PortFolder)
    {
        Directory.CreateDirectory(target);
        foreach (string file in Directory.GetFiles(source))
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
        foreach (string directory in Directory.GetDirectories(source))
        {
            string name = Path.GetFileName(directory);
            CopyDirectory(directory, Path.Combine(target, name == PortFolder ? port : name), port);
        }
    }

    /// <summary>
    /// Left by a test process that was killed.
    /// </summary>
    private static void RemoveAbandoned()
    {
        foreach (string directory in Directory.GetDirectories(Path.GetTempPath(), Prefix + "*"))
        {
            // sltest-<test process>-<guid>
            string[] parts = Path.GetFileName(directory).Split('-');
            if (parts.Length == 3 && int.TryParse(parts[1], out int process) && !SessionCleanup.IsRunning(process))
                SessionCleanup.TryDelete(directory);
        }
    }

    #endregion
}
