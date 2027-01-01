# ScpSlModdedTestFramework: tests inside a real SCP:SL server

[![Example](https://github.com/warquys/SlTestFramework/actions/workflows/example.yml/badge.svg?branch=main)](https://github.com/warquys/SlTestFramework/actions/workflows/example.yml)

Ordinary **NUnit, xUnit v3 or MSTest** tests, whose bodies run **inside a real dedicated server**, with dummies and, if you want, with **the real modded game** that reports what the player sees. They appear one by one in the test explorer of your editor and in `dotnet test`; a failure shows the line of the test.

```csharp
public class PlayerTests
{
    [Test, InGame]
    public async Task ScientistHasACoin()
    {
        Player player = Game.Test.Target;
        await TestContext.SetRole(player, RoleTypeId.Scientist);
        Assert.That(player.Items.Select(item => item.Type), Has.Member(ItemType.Coin));
    }
}
```

```mermaid
flowchart TD
    process["Test process (dotnet test, Visual Studio, Rider...)<br/>finds the tests, shows the results"]
    server["Dedicated server, in an empty and temporary profile<br/>runs the body of the tests"]
    client["Modded game, optional<br/>answers the questions of the tests"]

    process -- "starts it, then sends each test" --> server
    server -- "result, message, stack trace" --> process
    process -. "starts it" .-> client
    server <-. "questions / answers (Anomaly messages)" .-> client
```

Tests run on Windows and Linux; the real client needs Windows. The server uses LabAPI and [Anomaly](https://github.com/AnomalyLabsIO/Anomaly). The configuration and the plugins of your own servers are neither read nor changed.

This is a beta (0.0.1), for SCP:SL 14.2.9. No game or Anomaly assembly is in the repository or in the packages.

## Documentation

| Page | Content |
|------|---------|
| [Getting started](https://github.com/warquys/SlTestFramework/blob/main/Doc/getting-started.md) | Installation, the test project, its settings |
| [Writing tests](https://github.com/warquys/SlTestFramework/blob/main/Doc/writing-tests.md) | NUnit, xUnit, MSTest, `Game.Test`, `TestFixture` |
| [The real client](https://github.com/warquys/SlTestFramework/blob/main/Doc/real-client.md) | What the player sees, your own `[ClientCheck]` |
| [Code coverage](https://github.com/warquys/SlTestFramework/blob/main/Doc/code-coverage.md) | Of the plugins in the server and of the mods in the game |
| [Benchmarks](https://github.com/warquys/SlTestFramework/blob/main/Doc/benchmarks.md) | BenchmarkDotNet inside the server |
| [Linux and continuous integration](https://github.com/warquys/SlTestFramework/blob/main/Doc/continuous-integration.md) | GitHub Actions, Docker |
| [Code style](https://github.com/warquys/SlTestFramework/blob/main/Doc/code-style.md) | For changes to this repository |

## Packages

| Package | Content |
|---------|---------|
| `ScpSlModdedTestFramework.NUnit`, `.XUnit`, `.MSTest` | The one to reference, for your test framework |
| `ScpSlModdedTestFramework.Benchmarks` | BenchmarkDotNet in the server |
| `ScpSlModdedTestFramework.Tool` | The `sltest` command: installs the server and Anomaly |
| `ScpSlModdedTestFramework`, `.Runner` | Come with the others; the first one alone, for a mod of client checks |

## Repository content

| Path | Role |
|------|------|
| `Adapters/` | NUnit, xUnit, MSTest |
| `Runner/` | In the test process: starts the server and the game, sends the tests |
| `Server/`, `Client/`, `Shared/` | LabAPI plugin that runs the tests, client mod, messages |
| `Benchmarks/`, `Tool/` | BenchmarkDotNet; the `sltest` command |
| `Build/` | What the package adds to a test project |
| `action.yml`, `Docker/` | Continuous integration |
| `Example/` | A plugin and its tests |

## License

[MIT](https://github.com/warquys/SlTestFramework/blob/main/LICENSE)
