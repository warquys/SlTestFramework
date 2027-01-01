# Linux and continuous integration

The tests of **your** plugin, on each push, inside a real dedicated server. The test project must also target a recent .NET (`<TargetFrameworks>net48;net10.0</TargetFrameworks>`, see [Getting started](getting-started.md)).

## GitHub Actions

`.github/workflows/tests.yml` in your repository:

```yaml
name: In-game tests
on: [push, pull_request]
jobs:
  tests:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v7
      - uses: warquys/SlTestFramework@main
        with:
          project: Tests
```

[example.yml](https://github.com/warquys/SlTestFramework/blob/main/.github/workflows/example.yml) does it here, for the plugin of `Example/`: [its runs](https://github.com/warquys/SlTestFramework/actions/workflows/example.yml).

About 3 minutes, most of it for the server to download; it is then in the cache of your repository. The artifact `in-game-tests` holds the results (trx), `server.log` and the benchmarks.

| Input             | Default         | Use                                                                                               |
| ----------------- | --------------- | ------------------------------------------------------------------------------------------------- |
| `project`         | none            | The test project or the solution. Empty, the server is only installed: run `dotnet test` yourself |
| `filter`          | all             | Tests to run, as in `dotnet test --filter`                                                        |
| `coverage`        | `false`         | `true`: [code coverage](code-coverage.md) of the plugins (Cobertura file), in the artifact        |
| `game-branch`     | `public`        | Steam branch of the server                                                                        |
| `anomaly-version` | `1.1.0`         | [Release of Anomaly](https://github.com/AnomalyLabsIO/Anomaly/releases)                           |
| `dotnet-version`  | `10.0.x`        | .NET SDK                                                                                          |
| `artifact`        | `in-game-tests` | Name of the artifact; empty, none                                                                 |

For the csproj of your plugin, the action sets the variable `SL_REFERENCES` to the assemblies of the game (`SCPSL_Data/Managed`):

```xml
<Reference Include="LabApi" HintPath="$(SL_REFERENCES)/LabApi.dll" Private="false" />
```

## Any Linux machine

A .NET SDK, and the 32-bit libraries that SteamCMD needs (`lib32gcc-s1` and `lib32stdc++6` on Debian and Ubuntu). Then, as on Windows: `sltest install`, `dotnet test`.

## Docker

`Docker/Dockerfile` holds these tools and **no file of the game**, which goes in a volume:

```powershell
docker build -t sltest Docker
```

```powershell
docker run --rm --security-opt seccomp=unconfined -v sltest:/sltest sltest dnx -y ScpSlModdedTestFramework.Tool --prerelease install
```

```powershell
docker run --rm --init -v sltest:/sltest -v "${PWD}:/work" sltest dotnet test Tests
```

`seccomp=unconfined` is for SteamCMD, a 32-bit program that Docker 29.4.2 and later cut from the network ("Steamcmd needs to be online to update"). Keep it out of the last command, which runs your code.

## With the real client

SteamCMD gives the dedicated server to anyone, but the game only to a Steam account, and there is no Linux version of it. The tests of the client therefore need a **self-hosted Windows runner** where the modded game is installed; no window or graphics card is needed:

```yaml
jobs:
  client:
    runs-on: [self-hosted, windows]
    steps:
      - uses: actions/checkout@v7
      - run: dotnet test Tests
        env:
          SLTEST_CLIENT: 1
```

Do not give a public repository a self-hosted runner: a pull request could run anything on it.

## Rules to keep

- Starting the server accepts the EULA of SCP: Secret Laboratory (`EULA.pdf` in its folder).
- Never publish the cache, or an image that contains the server: it belongs to Northwood.
