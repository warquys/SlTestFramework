using System;
using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Events.Handlers;
using LabApi.Features;
using LabApi.Loader.Features.Plugins;
using PlayerRoles;

namespace HelloPlugin;

/// <summary>
/// Gives a coin to every scientist.
/// </summary>
public sealed class HelloPlugin : Plugin
{
    public override string Name => "Hello";
    public override string Description => "Gives a coin to every scientist.";
    public override string Author => "Example";
    public override Version Version => new(1, 0, 0);
    public override Version RequiredApiVersion => new(LabApiProperties.CompiledVersion);

    public override void Enable() => PlayerEvents.ReceivedLoadout += OnReceivedLoadout;
    public override void Disable() => PlayerEvents.ReceivedLoadout -= OnReceivedLoadout;

    private static void OnReceivedLoadout(PlayerReceivedLoadoutEventArgs ev)
    {
        if (ev.Player.Role == RoleTypeId.Scientist) ev.Player.AddItem(ItemType.Coin);
    }
}
