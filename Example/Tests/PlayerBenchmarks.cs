using System.Threading.Tasks;
using BenchmarkDotNet.Attributes;
using LabApi.Features.Wrappers;
using NUnit.Framework;
using UnityEngine;

namespace SlTest.Example;

public class BenchmarkTests
{
    [Test, InGame(Timeout = 120)]
    public async Task ReadingAPositionIsFast()
        => await Game.Test.Benchmark<PlayerBenchmarks>(
            "players",
            summary => Assert.That(summary.MeanOf(nameof(PlayerBenchmarks.Position)), Is.LessThan(100_000)));
}

/// <summary>
/// BenchmarkDotNet on the code of the game itself.
/// </summary>
[ShortRunJob]
public class PlayerBenchmarks
{
    private Player _player;

    [GlobalSetup]
    public void FindPlayer()
    {
        foreach (Player player in Player.List)
            _player = player;
    }

    [Benchmark]
    public Vector3 Position() => _player.Position;

    [Benchmark]
    public int Count() => Player.List.Count;
}
