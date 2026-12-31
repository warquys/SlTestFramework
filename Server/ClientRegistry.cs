using System;
using System.Collections.Generic;
using Anomaly.Server.Api.Networking;
using LabApi.Features.Wrappers;
using SlTest.Protocol;
using UnityEngine;

namespace SlTest;

/// <summary>
/// Which players have the test mod? Each real player gets one "ping" per second until it answers: a vanilla client, or one
/// without the test mod, never does. No dependency on the way the project recognises its clients.
/// </summary>
internal static class ClientRegistry
{
    /// <summary>
    /// Test questions have positive numbers.
    /// </summary>
    private const int PingId = -1;

    /// <summary>
    /// By netId (never reused): a destroyed ReferenceHub throws when its hash code is computed.
    /// </summary>
    private static readonly HashSet<uint> ConfirmedNetIds = [];

    private static float _nextPing;

    internal static bool Has(Player player)
        => player.ReferenceHub != null && ConfirmedNetIds.Contains(player.ReferenceHub.netId);

    internal static void Ping()
    {
        if (Time.realtimeSinceStartup < _nextPing) return;

        _nextPing = Time.realtimeSinceStartup + 1f;
        foreach (Player player in Player.List)
        {
            if (player.ReferenceHub == null || player.IsHost || player.IsDummy || Has(player)) continue;

            try
            {
                ClientMessaging.Send(player, new TestRequest { Id = PingId, Kind = "ping" });
            }
            catch (Exception)
            {
                // Vanilla, or connection not ready yet: the next ping tries again.
            }
        }
    }

    internal static bool Accept(Player player, TestReply reply)
    {
        if (reply.Id != PingId) return false;

        if (player?.ReferenceHub != null) ConfirmedNetIds.Add(player.ReferenceHub.netId);
        return true;
    }
}
