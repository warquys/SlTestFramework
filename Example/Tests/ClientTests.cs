using System.Threading.Tasks;
using LabApi.Features.Wrappers;
using NUnit.Framework;
using PlayerRoles;
using UnityEngine;
#if SCPSL15
using InventorySystem.Items;
#endif

namespace SlTest.Example;

/// <summary>
/// What the player of the real game sees. Without it (SlTestUseClient), these tests are skipped.
/// </summary>
public class ClientTests
{
    private const string SecretText = "SlTest example hint";

    private Player _client;

    [SetUp]
    public void TakeClient()
    {
        if (!TestContext.RealClient(out _client)) Assert.Ignore(TestContext.NoClient);
    }

    [Test, InGame]
    public async Task SeesTheOtherPlayers()
    {
        Player target = Game.Test.Target;
        await TestContext.SetRole(target, RoleTypeId.Scientist);
        // The server hides the players that are far away: the client would see a spectator.
        target.Position = _client.Position + Vector3.up * 0.2f;
        await new WaitForSeconds(1f);
        await Game.Test.AskRole(target, RoleTypeId.Scientist, "the client sees a scientist");
        await Game.Test.AskPosition(target, "the client sees it in the same place");
    }

    [Test, InGame]
    public async Task HasItsInventory()
    {
        _client.AddItem(ItemType.Medkit);
        await Game.Test.AskInventory("the client has the same inventory as on the server");
    }

    [Test, InGame]
    public async Task ReadsTheTexts()
    {
        _client.SendBroadcast($"<b>{SecretText}</b>", 4);
        await Game.Test.AskText(SecretText, "the text is shown");
        await Game.Test.AskNoText(SecretText, "the text is gone");
    }

    [Test, InGame]
    public async Task ComesBack()
    {
        Player target = Game.Test.Target;
        await Game.Test.Reconnect("the client is back");
        await Game.Test.AskRole(target, target.Role, "it sees the players again");
    }
}
