using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using Anomaly.Server.Api.Networking;
using LabApi.Features.Wrappers;
using PlayerRoles;
using PlayerRoles.Ragdolls;
using SlTest.Protocol;
using UnityEngine;
#if SCPSL15
using InventorySystem.Items;
#endif

namespace SlTest;

/// <summary>
/// Questions to the real client. The Ask methods without a player ask the connected test client, and report a SKIP
/// when there is none.
/// </summary>
public sealed partial class TestContext
{
    #region Properties & Variables

    /// <summary>
    /// For the tests that need the real client: Assert.Ignore(TestContext.NoClient).
    /// </summary>
    public const string NoClient = "No real client: set SlTestUseClient to true in the project (or its .user file), or SLTEST_CLIENT=1.";

    private const float DefaultTimeout = 8f;

    /// <summary>
    /// Result of the last question asked with <see cref="AskResult"/>.
    /// </summary>
    public bool Ok { get; private set; }

    /// <summary>
    /// Explanation given by the client with <see cref="Ok"/>.
    /// </summary>
    public string Detail { get; private set; } = "";

    /// <summary>
    /// A send to the real client failed (disconnection).
    /// </summary>
    public bool ClientLost { get; private set; }

    private int _nextId = 1;
    private string _sendError = "";

    #endregion

    #region Methods

    /// <summary>
    /// Is a real client connected, with the test mod (it answered the framework)?
    /// </summary>
    public static bool RealClient(out Player player)
    {
        player = Player.List.FirstOrDefault(ClientRegistry.Has);
        return player != null;
    }

    /// <summary>
    /// Sends a question to the real client without waiting. Returns its number, -1 if the send fails.
    /// </summary>
    public int Post(Player player, string kind, string arg)
    {
        int id = _nextId++;
        _run.Replies.Remove(id);
        try
        {
            ClientMessaging.Send(player, new TestRequest { Id = id, Kind = kind, Arg = arg });
            return id;
        }
        catch (Exception exception)
        {
            // Client disconnected (e.g. Anomaly's integrity guard).
            _sendError = exception.Message;
            ClientLost = true;
            return -1;
        }
    }

    public IEnumerator AwaitReplies(IList<int> ids, float timeout)
        => WaitUntil(() => ids.All(id => id < 0 || _run.Replies.ContainsKey(id)), timeout, 0f);

    public bool Reply(int id, out string detail)
    {
        if (id < 0)
        {
            detail = "could not send (client disconnected?): " + _sendError;
            return false;
        }

        if (!_run.Replies.TryGetValue(id, out TestReply reply))
        {
            detail = "no answer from the client (unknown question, or too slow)";
            return false;
        }

        detail = reply.Detail;
        return reply.Ok;
    }

    /// <summary>
    /// Asks the real client a question and stores the answer in <see cref="Ok"/> and <see cref="Detail"/>.
    /// </summary>
    public IEnumerator AskResult(Player player, string kind, string arg, float timeout = DefaultTimeout)
    {
        int id = Post(player, kind, arg);
        yield return AwaitReplies([id], timeout);
        Ok = Reply(id, out string detail);
        Detail = detail;
    }

    /// <summary>
    /// Asks the real client a question and turns the answer into a check.
    /// </summary>
    public IEnumerator Ask(
        Player player,
        string kind,
        string arg,
        string name,
        float timeout = DefaultTimeout,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0)
    {
        yield return AskResult(player, kind, arg, timeout);
        Check(name, Ok, Detail, file, line);
    }

    /// <summary>
    /// The same, to the connected test client.
    /// </summary>
    public IEnumerator Ask(
        string kind,
        string arg,
        string name,
        float timeout = DefaultTimeout,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0)
    {
        if (RealClient(out Player client)) yield return Ask(client, kind, arg, name, timeout, file, line);
        else Skip(name, NoClient);
    }

    /// <summary>
    /// The role the client sees for a player.
    /// </summary>
    public IEnumerator AskRole(
        Player player,
        RoleTypeId role,
        string name,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0)
        => Ask(TestLimits.BuiltIn + "role", $"{player.ReferenceHub.netId}:{(int)role}", name, file: file, line: line);

    /// <summary>
    /// The name the client reads for a player (colours are ignored).
    /// </summary>
    public IEnumerator AskName(
        Player player,
        string displayName,
        string name,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0)
        => Ask(TestLimits.BuiltIn + "name", $"{player.ReferenceHub.netId}|{displayName}", name, file: file, line: line);

    /// <summary>
    /// Is a player standing still drawn where the server has it? It must be near the client: the server hides the others.
    /// </summary>
    public IEnumerator AskPosition(
        Player player,
        string name,
        float tolerance = 0.5f,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0)
    {
        Vector3 position = player.Position;
        FormattableString arg = $"{player.ReferenceHub.netId}|{position.x}|{position.y}|{position.z}|{tolerance}";
        return Ask(TestLimits.BuiltIn + "position", arg.ToString(CultureInfo.InvariantCulture), name, file: file, line: line);
    }

    /// <summary>
    /// The item the client sees in a player's hand (<see cref="ItemType.None"/>: empty hand).
    /// </summary>
    public IEnumerator AskItem(
        Player player,
        ItemType item,
        string name,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0)
        => Ask(TestLimits.BuiltIn + "item", $"{player.ReferenceHub.netId}:{(int)item}", name, file: file, line: line);

    /// <summary>
    /// Does the client have in its own inventory what the server gave it?
    /// </summary>
    public IEnumerator AskInventory(
        string name,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0)
    {
        IEnumerable<int> types = RealClient(out Player client) ? client.Items.Select(item => (int)item.Type) : [];
        return Ask(TestLimits.BuiltIn + "inventory", string.Join(",", types.OrderBy(type => type)), name, file: file, line: line);
    }

    /// <summary>
    /// The corpse exists on the client, with this role and something to draw.
    /// </summary>
    public IEnumerator AskCorpse(
        BasicRagdoll corpse,
        RoleTypeId role,
        string name,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0)
    {
        if (corpse != null) yield return Ask(TestLimits.BuiltIn + "corpse", $"{corpse.netId}:{(int)role}", name, file: file, line: line);
        else Check(name, false, "no corpse on the server", file, line);
    }

    /// <summary>
    /// The client has the object with this network id.
    /// </summary>
    public IEnumerator AskSpawned(
        uint netId,
        string name,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0)
        => Ask(TestLimits.BuiltIn + "spawned", $"{netId}", name, file: file, line: line);

    /// <summary>
    /// The client does not have the object with this network id (any more). Check <see cref="AskSpawned"/> before.
    /// </summary>
    public IEnumerator AskGone(
        uint netId,
        string name,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0)
        => Ask(TestLimits.BuiltIn + "gone", $"{netId}", name, file: file, line: line);

    /// <summary>
    /// The client shows a text, on the screen or in the world (rich text tags are ignored).
    /// </summary>
    public IEnumerator AskText(
        string text,
        string name,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0)
        => Ask(TestLimits.BuiltIn + "text", text, name, file: file, line: line);

    /// <summary>
    /// The client does not show a text (any more). Check <see cref="AskText"/> before.
    /// </summary>
    public IEnumerator AskNoText(
        string text,
        string name,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0)
        => Ask(TestLimits.BuiltIn + "notext", text, name, file: file, line: line);

    /// <summary>
    /// Screenshot of the client: sltest\screenshots\name-mode.png. Its path is in <see cref="Detail"/>.
    /// </summary>
    public IEnumerator Screenshot(string name, string mode = "view")
    {
        if (RealClient(out Player client)) yield return AskResult(client, TestLimits.BuiltIn + "shot", $"{name}:{mode}", 20f);
    }

    /// <summary>
    /// The test client disconnects and comes back, ready for the fixtures: <see cref="RealClient"/> then gives its new
    /// player.
    /// <paramref name="isFirstRefused"/>: the server is expected to refuse the first attempt.
    /// </summary>
    public IEnumerator Reconnect(
        string name,
        bool isFirstRefused = false,
        float timeout = 90f,
        [CallerFilePath] string file = "",
        [CallerLineNumber] int line = 0)
    {
        if (!RealClient(out Player client))
        {
            Skip(name, NoClient);
            yield break;
        }

        uint oldNetId = client.ReferenceHub.netId;
        yield return AskResult(client, TestLimits.BuiltIn + "reconnect", isFirstRefused ? "retry" : "");
        yield return CheckSoon(name, IsBack, timeout, file: file, line: line);

        bool IsBack()
            => RealClient(out Player back) && back.ReferenceHub.netId != oldNetId && _run.IsClientReady(back);
    }

    #endregion
}
