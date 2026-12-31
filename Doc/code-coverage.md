# Code coverage

The usual tools measure what the tests run **in the server and in the real client**, not only in the test process: your plugins, your mods and the tests themselves.

| Tool                                    | How                                                      | Reports              |
| --------------------------------------- | -------------------------------------------------------- | -------------------- |
| Visual Studio                           | _Test > Analyze Code Coverage for All Tests_             | Plugins, mods, tests |
| Microsoft, in a console                 | `dotnet test --collect "Code Coverage;Format=cobertura"` | Plugins, mods, tests |
| Coverlet (package `coverlet.collector`) | `dotnet test --collect "XPlat Code Coverage"`            | Plugins, mods        |

## Visual Studio

To do once: in _Tools > Options > Test > Code Coverage_, turn on these two options.

- _Override .runsettings file_ (_Remplacer le fichier .runsettings_)
- _Enable static managed instrumentation_ (_Activer l'instrumentation managée statique_)

Without them, Visual Studio only watches the test process: the plugins and the mods are missing or not covered. The output of the first test says so.

## What is measured

- The plugins of `SlTestPlugin`, by reference or by file.
- The mods of `SlTestClientMod`, when the real client runs.
- The other DLLs that the server gets (`SlTestDependency`), if the test project references them.

A DLL needs its `.pdb` file next to it. The rest of what the server loads (`SlTestServerData`) is not measured.

On Linux, the server runs another build of the tests than the one `dotnet test` sees: the tests themselves count as not covered. The plugins are measured.

## How it works

These tools add counters to the DLLs of the test folder just before the run. The framework gives these copies to the server and to the game, and has Coverlet's counters written after each test.

The tool of Microsoft only does so with a setting: by default it watches the test process alone. In Visual Studio, it is the option above. For `dotnet test`, the package provides it, through `RunSettingsFilePath`. If your project has its own `.runsettings`, add this to it, but only for `dotnet test`: Visual Studio would never start the coverage.

```xml
<RunSettings>
  <DataCollectionRunSettings>
    <DataCollectors>
      <DataCollector friendlyName="Code Coverage" enabled="False">
        <Configuration>
          <CodeCoverage>
            <EnableStaticManagedInstrumentation>True</EnableStaticManagedInstrumentation>
            <EnableDynamicManagedInstrumentation>False</EnableDynamicManagedInstrumentation>
          </CodeCoverage>
        </Configuration>
      </DataCollector>
    </DataCollectors>
  </DataCollectionRunSettings>
</RunSettings>
```

`enabled="False"` keeps the coverage off until you ask for it. Leave [benchmarks](benchmarks.md) out of these runs (`--filter`): the counters slow the code down.
