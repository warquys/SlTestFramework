using System.Linq;
using System.Threading.Tasks;
using LabApi.Features.Wrappers;
using NUnit.Framework;
using PlayerRoles;
#if SCPSL15
using InventorySystem.Items;
#endif

namespace SlTest.Example;

/// <summary>
/// Ordinary NUnit tests, whose bodies run inside the server.
/// </summary>
public class PlayerTests
{
    private Player _player;

    [SetUp]
    public void TakePlayer() => _player = Game.Test.Target;

    [Test, InGame]
    public async Task ScientistHasACoin()
    {
        await TestContext.SetRole(_player, RoleTypeId.Scientist);
        Assert.That(_player.Items.Select(item => item.Type), Has.Member(ItemType.Coin));
    }

    [InGame]
    [TestCase(RoleTypeId.Scientist, 100)]
    [TestCase(RoleTypeId.ChaosRifleman, 100)]
    public async Task RoleHasItsHealth(RoleTypeId role, int health)
    {
        await TestContext.SetRole(_player, role);
        Assert.That(_player.Health, Is.EqualTo(health).Within(0.5f));
    }

    [Test, InGame]
    public async Task DeathLeavesACorpse()
    {
        await TestContext.SetRole(_player, RoleTypeId.Scientist);
        await Game.Test.Kill(_player);
        Assert.That(Game.Test.Corpse, Is.Not.Null);
    }
}
