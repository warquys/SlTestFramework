# Getting started

## 1. Install the server

You need a recent .NET SDK (8 or later). Install the `sltest` command:

```powershell
dotnet tool install -g ScpSlModdedTestFramework.Tool --prerelease
```

Then let it download a dedicated server (with SteamCMD) and Anomaly:

```powershell
sltest install
```

They go in the `.sltest` folder of your user folder: `%USERPROFILE%\.sltest` on Windows, `~/.sltest` on Linux.

You already have a server? `sltest install --server "C:\path\to\SCP Secret Laboratory Dedicated Server"` uses it. Only its program is used: the tests never read or change its configuration, its plugins or its data.

Run the same command again to update. `sltest paths` shows what is installed; `sltest install --help` lists the options. Running the server means accepting its EULA (`EULA.pdf`, in its folder).

## 2. Create the test project

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net48</TargetFramework>
    <LangVersion>12</LangVersion>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="18.0.1" />
    <PackageReference Include="NUnit3TestAdapter" Version="5.2.0" />
    <PackageReference Include="ScpSlModdedTestFramework.NUnit" Version="0.0.1-beta" />
    <ProjectReference Include="..\MyPlugin\MyPlugin.csproj" SlTestPlugin="true" />
  </ItemGroup>
</Project>
```

- `SlTestPlugin="true"`: the plugin under test, installed in the server.
- The references to the game, LabAPI, Anomaly, Mirror, Unity and Harmony come with the package.
- `net48` is what the game runs. To run the tests **on Linux**, write `<TargetFrameworks>net48;net10.0</TargetFrameworks>`: `dotnet test` no longer runs .NET Framework there. The second build only finds the tests and shows their results; the server still runs the first one.

For the others:

| Test framework | Packages                                                                                                      |
| -------------- | ------------------------------------------------------------------------------------------------------------- |
| xUnit v3       | `xunit.v3`, `xunit.runner.visualstudio`, `ScpSlModdedTestFramework.XUnit`, and `<OutputType>Exe</OutputType>` |
| MSTest         | `MSTest.TestAdapter`, `ScpSlModdedTestFramework.MSTest`                                                       |

## 3. Write a test, run it

```csharp
public class PlayerTests
{
    [Test, InGame]
    public void HasFullHealth() => Assert.That(Game.Test.Target.Health, Is.EqualTo(100f));
}
```

`dotnet test`, or the test explorer of your editor. The first in-game test starts the server (about 20 s); it then serves all of them, a test at a time, and stops with the test process.

### What is it doing?

The first test takes a while. What happens meanwhile (starting the server, waiting for the game, waiting for other tests that use it...) is written with the time:

- at once with NUnit (the _Tests_ output of Visual Studio, or the console), and with xUnit if its diagnostic messages are on;
- in the output of the first test, with all three.

To see the console of the server, with what it writes and a progress bar, set the property `SlTestShowServer` or the variable `SLTEST_SHOW_SERVER` (Windows only). Closing this window stops the tests.

```powershell
$env:SLTEST_SHOW_SERVER = 1; dotnet test
```

Next to the test DLL, the `sltest` folder holds `server.log`, the screenshots and the benchmarks.

## Settings

Items of the csproj:

| Item                                                                                      | Use                                                           |
| ----------------------------------------------------------------------------------------- | ------------------------------------------------------------- |
| `<ProjectReference ... SlTestPlugin="true" />`, `<SlTestPlugin Include="My.dll" />`       | Plugins, in `LabAPI/plugins/global`                           |
| `<SlTestDependency Include="lib\*.dll" />`                                                | DLLs they need, in `LabAPI/dependencies/global`               |
| `<SlTestServerData Include="ServerData" />`                                               | Folder copied over `SCP Secret Laboratory` before each start  |
| `<SlTestClientMod Include="My.dll" />`, `<SlTestDisabledClientMod Include="Other.dll" />` | Mods added to the real client, or set aside, during the tests |

The server starts from an empty profile, deleted afterwards, on a free port. `SlTestServerData` brings anything else: configuration files, Exiled... A folder named `PORT` takes the port of the server:

```
ServerData/
  LabAPI/configs/PORT/MyPlugin/config.yml
  config/PORT/config_gameplay.txt
```

Properties of the csproj, or environment variables of the same name:

| Property                                                  | Default                                                |
| --------------------------------------------------------- | ------------------------------------------------------ |
| `SlTestServerDir`, `SlTestAnomalyDir`, `SlTestClientDir`  | what `sltest install` wrote in `~/.sltest/paths.props` |
| `SLTEST_HOME`                                             | `~/.sltest`                                            |
| `SlTestShowServer` (or `SLTEST_SHOW_SERVER`)              | `false`: no window for the server                      |
| `SlTestUseClient`, `SlTestShowClient`, `SlTestClientPort` | see [The real client](real-client.md)                  |

## When it does not start

The tests fail with the reason and the end of the log of the server. A plugin that LabAPI refuses to load (a missing dependency, for example) also fails them all, with LabAPI's message.
