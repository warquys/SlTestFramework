# The real client

A dummy shows what the server believes. The real game shows what the player gets: the tests can start it, connect it to the test server and ask it questions.

## Set it up

Windows only. You need a copy of the game with Anomaly, MelonLoader and `SCPSL-ModLaunch.exe`, started once by hand (the Il2Cpp assemblies are then generated) and signed in.

```powershell
sltest install --client "C:\path\to\modded game"
```

The first time, run a test **with a window** and accept the test server in the game, which remembers it:

```powershell
$env:SLTEST_CLIENT = 1; $env:SLTEST_SHOW_CLIENT = 1; dotnet test
```

| Property           | Variable             | Effect                                                                                    |
| ------------------ | -------------------- | ----------------------------------------------------------------------------------------- |
| `SlTestUseClient`  | `SLTEST_CLIENT`      | Starts the game with the server                                                           |
| `SlTestShowClient` | `SLTEST_SHOW_CLIENT` | With its window                                                                           |
| `SlTestClientPort` |                      | Port of the server when there is a client (7778): the game trusts a server by its address |

The client is **off by default**: its tests are then skipped ("No real client"). To have it on your machine only, also in the test explorer of your editor, put the property in a file named after the project, `Tests.csproj.user` for `Tests.csproj` (git usually ignores it):

```xml
<Project>
  <PropertyGroup>
    <SlTestUseClient>true</SlTestUseClient>
  </PropertyGroup>
</Project>
```

Without a window, nothing appears on the screen: the real game runs all the same, drawn by the processor. Neither a screen nor a graphics card is needed, but `Screenshot` has nothing to capture and `fps` measures the processor. The mods added to the game are removed at the end.

The game runs once at a time: if other tests use it, or if you are playing, the tests wait until it is closed.

## One client for all the tests

By default, the game starts once and **all the tests share it**: it takes most of a minute to start. Before each test, the client is Class D again, but what a mod keeps in memory remains.

A test that needs a game that has just started says so with `[NewClient]`, on the method or on the class (for each of its tests). The game is then closed and started again before the test, with NUnit, xUnit and MSTest alike:

```csharp
[Test, InGame, NewClient]
public async Task FirstConnectionShowsTheTutorial() { ... }
```

To only leave the server and come back, `Game.Test.Reconnect` is much faster.

## Ask

```csharp
[Test, InGame]
public async Task PlayerSeesTheText()
{
    if (!TestContext.RealClient(out Player client)) Assert.Ignore(TestContext.NoClient);

    client.SendBroadcast("Hello", 4);
    await Game.Test.AskText("Hello", "the text is shown");
}
```

| Method of `Game.Test`    | Passes when                                                  |
| ------------------------ | ------------------------------------------------------------ |
| `AskRole`, `AskName`     | the client sees this role, reads this name (colours ignored) |
| `AskPosition`            | the player is drawn there                                    |
| `AskItem`                | the player holds this item                                   |
| `AskInventory`           | the client itself has the inventory that the server believes |
| `AskCorpse`              | the corpse has this role and something to draw               |
| `AskSpawned`, `AskGone`  | the network object exists, or no longer exists               |
| `AskText`, `AskNoText`   | the text is shown, or not, on the screen or in the world     |
| `Screenshot(name, mode)` | the picture is written in `sltest/screenshots`               |
| `Reconnect(name)`        | the client leaves, then comes back                           |
| `Ask(kind, arg, name)`   | your own question, below                                     |

The server hides the players that are far away: the client sees them as spectators. Move a dummy next to `client` before asking about it.

`AskResult(player, kind, arg)` then `Ok` and `Detail` give an answer without a check; `Post`, `AwaitReplies` and `Reply` send several questions and wait once. Without a client, a question is a SKIP: a test that has nothing else is skipped.

## Your own questions

A MelonLoader mod for `net6.0` that references the package `ScpSlModdedTestFramework`; its references to the game come with it. Give the DLL to the test project with `<SlTestClientMod Include="..." />`.

```csharp
[ClientCheckClass]
internal static class HealthChecks
{
    [ClientCheck("health", Timeout = 4, Hold = 0.3)]
    private static bool? Health(ClientRequest request)
    {
        // request.Arg: parameters; request.Detail: explanation sent back to the server.
        ReferenceHub hub = PlayerChecks.FindHub(request.Arg);
        if (hub == null) return request.Fail("no such player");

        request.Detail = "...";
        return true;
    }
}
```

- Return `true` / `false`: the answer; `null`: not finished, called again on the next frame (measurement over time, with `request.First` and `request.State`).
- `Timeout`: a failure is retried until this delay, which must stay below the server's (8 s by default); `Hold`: a success must last that long.
- `TestClient.Disconnecting` / `BackAtMenu` / `AttemptFailed`: observe a reconnection. `BasicChecks.ShotModes["name"]`: prepare a screenshot; `BasicChecks.Capture("name")`: take one without a question. `FrameStats.Extras`: add to the summary of `fps`.
- `mark` and `fps` (built in, argument: seconds) measure the frame times since the mark.
- A message is limited to 8 KB; a longer `Detail` is cut.

Pitfalls (IL2CPP): the namespaces of the game are prefixed `Il2Cpp...`, Unity methods taking `string` or `ReadOnlySpan` crash, and **more than 5 s of work on the main thread drops the connection** (the integrity guard of Anomaly; the mod logs `[hitch]` above 800 ms between two frames).
