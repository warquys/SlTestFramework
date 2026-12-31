using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using LabApi.Features.Wrappers;
using Mirror;
using NetworkManagerUtils.Dummies;
using PlayerRoles;
using PlayerRoles.Ragdolls;
using UnityEngine;
using Logger = LabApi.Features.Console.Logger;

namespace SlTest;

/// <summary>
/// What a test has at hand: checks, dummies, Remote Admin commands and questions to the real client.
/// </summary>
public sealed partial class TestContext
{
    #region Properties & Variables

    /// <summary>
    /// The dummy under test.
    /// </summary>
    public Player Target => Actor("Target");

    /// <summary>
    /// Second permanent dummy (control).
    /// </summary>
    public Player Plain => Actor("Plain");

    /// <summary>
    /// Left by the last player killed with <see cref="Kill"/>; <see langword="null"/> when the server created none.
    /// </summary>
    public BasicRagdoll Corpse { get; private set; }

    internal IEnumerable<Player> Actors => _actors.Values;

    private readonly TestRun _run;
    private readonly Dictionary<string, Player> _actors = [];
    private readonly List<Player> _extras = [];

    #endregion

    #region Constructor & Destructor

    internal TestContext(TestRun run) => _run = run;

    #endregion

    #region Methods

    /// <summary>
    /// Reports a check. As in every method that reports one, the compiler gives <paramref name="file"/> and
    /// <paramref name="line"/>: the place shown for a failure.
    /// </summary>
    public void Check(
        string name,
        bool ok,
        string detail = "",
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0)
        => _run.Check(name, ok, detail, file, line);

    public void Skip(string name, string why) => _run.Skip(name, why);

    /// <summary>
    /// Passes as soon as the condition holds, fails after <paramref name="timeout"/> seconds.
    /// <paramref name="describe"/> is read at the end: the state that was reached.
    /// </summary>
    public IEnumerator CheckSoon(
        string name,
        Func<bool> condition,
        float timeout = 5f,
        Func<string> describe = null,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0)
    {
        yield return WaitUntil(condition, timeout, 0f);
        Check(name, condition(), describe?.Invoke() ?? "", file, line);
    }

    /// <summary>
    /// Passes if the action throws this exception (or one deriving from it).
    /// </summary>
    public void CheckThrows<TException>(
        string name,
        Action action,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0)
        where TException : Exception
    {
        try
        {
            action();
            Check(name, false, "nothing was thrown", file, line);
        }
        catch (TException exception)
        {
            Check(name, true, exception.Message, file, line);
        }
        catch (Exception exception)
        {
            Check(name, false, $"{exception.GetType().Name}: {exception.Message}", file, line);
        }
    }

    /// <summary>
    /// Dummy that lives for the whole run, created on first use and reset before each test. A dummy needs a moment before
    /// it is usable: create a project's actors in <see cref="TestFixture.BeforeRun"/>.
    /// </summary>
    public Player Actor(string name)
    {
        if (_actors.TryGetValue(name, out Player actor)) return actor;

        actor = Player.Get(DummyUtils.SpawnDummy("SlTest_" + name));
        _actors[name] = actor;
        return actor;
    }

    /// <summary>
    /// An extra dummy, removed at the end of the test.
    /// </summary>
    public Player SpawnDummy(string name)
    {
        var dummy = Player.Get(DummyUtils.SpawnDummy(name));
        _extras.Add(dummy);
        return dummy;
    }

    /// <summary>
    /// Removes a dummy of <see cref="SpawnDummy"/> before the end of the test.
    /// </summary>
    public IEnumerator RemoveDummy(Player dummy) => RemoveDummies([dummy]);

    /// <summary>
    /// Kills a player and waits for the corpse, kept in <see cref="Corpse"/>.
    /// </summary>
    public IEnumerator Kill(Player player, string reason = "test")
    {
        Corpse = null;
        RagdollManager.ServerOnRagdollCreated += KeepCorpse;
        try
        {
            player.Kill(reason);
            yield return WaitUntil(() => Corpse != null, 2f, 0f);
        }
        finally
        {
            RagdollManager.ServerOnRagdollCreated -= KeepCorpse;
        }

        void KeepCorpse(ReferenceHub hub, BasicRagdoll ragdoll)
        {
            if (hub == player.ReferenceHub) Corpse = ragdoll;
        }
    }

    /// <summary>
    /// Gives a role and waits until the player has it (3 s at most) and has been placed.
    /// </summary>
    public static IEnumerator SetRole(Player player, RoleTypeId role)
    {
        player.SetRole(role);
        yield return WaitUntil(() => player.Role == role, 3f, 0f);
        yield return new WaitForSeconds(0.3f);
    }

    /// <summary>
    /// Runs a Remote Admin command as the server console and logs the answer.
    /// </summary>
    public static string Ra(string command)
    {
        string reply;
        try
        {
            // The leading slash makes the console process it as a Remote Admin command.
            reply = Server.RunCommand("/" + command);
        }
        catch (Exception exception)
        {
            reply = "exception : " + exception.Message;
        }
        Logger.Info($"[sltest] RA '{command}' -> {reply}");
        return reply;
    }

    /// <summary>
    /// Waits until a condition holds, <paramref name="timeout"/> seconds at most. <paramref name="step"/> 0: every frame.
    /// </summary>
    public static IEnumerator WaitUntil(Func<bool> done, float timeout, float step = 0.2f)
    {
        float end = Time.realtimeSinceStartup + timeout;
        while (!done() && Time.realtimeSinceStartup < end)
            yield return step > 0f ? new WaitForSeconds(step) : null;
    }

    internal IEnumerator RemoveExtras() => RemoveDummies(_extras.ToList());

    private IEnumerator RemoveDummies(List<Player> dummies)
    {
        if (dummies.Count == 0) yield break;

        // Role removed before destruction, so that plugins tracking roles do not keep a player who is gone.
        foreach (Player player in dummies)
            Ra($"forceclass {player.PlayerId} {(int)RoleTypeId.Spectator}");
        yield return new WaitForSeconds(0.5f);
        foreach (Player player in dummies.Where(player => player.ReferenceHub != null))
            NetworkServer.Destroy(player.ReferenceHub.gameObject);
        _extras.RemoveAll(dummies.Contains);
    }

    #endregion
}
