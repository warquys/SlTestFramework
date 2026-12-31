# Benchmarks

[BenchmarkDotNet](https://benchmarkdotnet.org) inside the real server: the code measured can use players, the map and your plugin, on the runtime of the game (Unity's Mono), which is not the one of a console benchmark.

Add the package `ScpSlModdedTestFramework.Benchmarks` to the test project:

```csharp
public class BenchmarkTests
{
    [Test, InGame(Timeout = 120)]
    public async Task ReadingAPositionIsFast()
        => await Game.Test.Benchmark<PlayerBenchmarks>(
            "players",
            summary => Assert.That(summary.MeanOf(nameof(PlayerBenchmarks.Position)), Is.LessThan(100_000)));
}

[ShortRunJob]
public class PlayerBenchmarks
{
    private Player _player;

    [GlobalSetup]
    public void FindPlayer() => _player = Player.List.Last();

    [Benchmark]
    public Vector3 Position() => _player.Position;
}
```

- The test passes when every method was measured. The second argument adds your own checks, on BenchmarkDotNet's `Summary`; `MeanOf` gives the mean time of a method in nanoseconds.
- The output of the test shows the times. The reports (Markdown, JSON) are in `sltest/benchmarks`, next to the test DLL.
- The class is an ordinary BenchmarkDotNet one: `[Params]`, `[GlobalSetup]`, `[IterationSetup]`, jobs... A third argument adds an `IConfig`. Whatever the job says, the code runs **in the server, on its main thread**: Unity objects refuse any other.
- `[ShortRunJob]` takes about 15 s per method, the default job far longer: raise `Timeout`.
- The server does nothing else meanwhile, so a connected client times out, then has to come back: better run the benchmarks without it (`dotnet test --filter BenchmarkTests`).
- A limit in nanoseconds depends on the machine: on a build server, compare two methods of the same run instead.
- This relies on `BenchmarkDotNet` 0.16.0-preview.2: earlier versions always start their own thread.
