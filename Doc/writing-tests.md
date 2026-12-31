# Writing tests

A test is written as usual; one attribute sends its body to the server.

|                                   | NUnit                                     | xUnit v3                                 | MSTest                                    |
| --------------------------------- | ----------------------------------------- | ---------------------------------------- | ----------------------------------------- |
| In the game                       | `[InGame]`, with `[Test]` or `[TestCase]` | `[GameFact]`, `[GameTheory]`             | `[GameTestMethod]`, also with `[DataRow]` |
| Before and after, in the game too | `[SetUp]`, `[TearDown]`                   | constructor, `Dispose`, `IAsyncLifetime` | `[TestInitialize]`, `[TestCleanup]`       |
| Time limit (60 s)                 | `[InGame(Timeout = 120)]`                 | `[GameFact(Timeout = 120_000)]`          | `[GameTestMethod(Timeout = 120)]`         |
| A game that has just started      | `[NewClient]`                             | `[NewClient]`                            | `[NewClient]`                             |
| Skip                              | `Assert.Ignore`                           | `Assert.Skip`                            | `Assert.Inconclusive`                     |

```csharp
public class PlayerTests
{
    private Player _player;

    [SetUp]
    public void TakePlayer() => _player = Game.Test.Target;

    [InGame]
    [TestCase(RoleTypeId.Scientist, 100)]
    [TestCase(RoleTypeId.ChaosRifleman, 100)]
    public async Task RoleHasItsHealth(RoleTypeId role, int health)
    {
        await TestContext.SetRole(_player, role);
        Assert.That(_player.Health, Is.EqualTo(health).Within(0.5f));
    }
}
```

- The code runs on the main thread of the server. `await` accepts coroutines (`IEnumerator`), `new WaitForSeconds(1f)` and tasks.
- A failure shows its message and its stack trace, with the file and line of the test, as if it had run in your editor.
- What a class does **once** for all its tests (`[OneTimeSetUp]`, class fixtures, `[ClassInitialize]`) stays in the test process, where there is no game. Keep ordinary unit tests in classes of their own: they would share the set-up methods.
- Arguments of tests are what an attribute can hold: numbers, texts, enums, types, arrays.
- There is a single server, so a single test at a time. Do not rely on the state left by another test.
- Wait for a state (`WaitUntil`) rather than a duration whenever possible.
- `Console.WriteLine` and the output helpers of the test frameworks write in the server: use `Game.Test.Check` to report something.
- A `[HarmonyPatch]` class in the test DLL is applied when the server loads it, to observe the game.

## `Game.Test`

`TestContext` in the table means `SlTest.TestContext`; NUnit, xUnit and MSTest have one too. In a namespace that starts with `SlTest`, or after `using TestContext = SlTest.TestContext;`, the short name is enough.

| Member                                                                    | Use                                                                     |
| ------------------------------------------------------------------------- | ----------------------------------------------------------------------- |
| `Target`, `Plain`, `Actor("name")`                                        | Dummies that live for the whole session, Class D again before each test |
| `SpawnDummy(name)`, `RemoveDummy(dummy)`                                  | Dummy removed at the end of the test, or before                         |
| `Kill(player)`, `Corpse`                                                  | Kills a player and waits for the corpse                                 |
| `Check(name, ok, detail)`, `Skip(name, reason)`                           | A check that does not stop the test; the output of the test lists them  |
| `CheckSoon(name, condition, timeout, describe)`                           | Passes as soon as the condition holds                                   |
| `CheckThrows<TException>(name, action)`                                   | Passes if the action throws this exception                              |
| `TestContext.SetRole(player, role)`                                       | Gives a role and waits until the player has it                          |
| `TestContext.Ra(command)`                                                 | Remote Admin command, as the console                                    |
| `TestContext.WaitUntil(condition, timeout, step)`                         | Waits for a state                                                       |
| `TestContext.RealClient(out player)`, `Ask...`, `Screenshot`, `Reconnect` | See [The real client](real-client.md)                                   |

## Adapting the session: `TestFixture`

Optional. The framework creates each class of the test DLL that derives from `TestFixture`, and calls it:

| Member                          | Use                                              |
| ------------------------------- | ------------------------------------------------ |
| `IsServerReady`                 | Wait until your plugin has loaded its data       |
| `IsClientReady(client)`         | Wait until the client has received yours         |
| `BeforeRun(test)`, `AfterRun()` | Create actors, set up and remove simulations     |
| `Reset(player)`                 | Starting state of each test (Class D by default) |
