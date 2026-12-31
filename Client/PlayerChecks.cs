using System.Globalization;
using Il2Cpp;
using Il2CppInventorySystem.Items;
using Il2CppPlayerRoles.FirstPersonControl;
using UnityEngine;

namespace SlTest;

/// <summary>
/// What this client knows of the players: "role", "name", "position", "item", "inventory".
/// </summary>
[ClientCheckClass]
public static class PlayerChecks
{
    /// <summary>
    /// What the game adds to the name of a player who changed it.
    /// </summary>
    private const string ChangedNameMark = "<color=#855439>*</color>";

    /// <summary>
    /// The player with this network id, or <see langword="null"/>.
    /// </summary>
    public static ReferenceHub FindHub(string netId)
        => ReferenceHub.TryGetHubNetID(uint.Parse(netId), out ReferenceHub hub) ? hub : null;

    /// <summary>
    /// Arg = "netId:role".
    /// </summary>
    [ClientCheck("role", Timeout = 4, Hold = 0.3)]
    private static bool? Role(ClientRequest request)
    {
        string[] parts = request.Arg.Split(':');
        if (!TryFindHub(request, parts[0], out ReferenceHub hub)) return false;

        int expected = int.Parse(parts[1]);
        int seen = (int)hub.roleManager.CurrentRole.RoleTypeId;
        request.Detail = $"seen {seen}, expected {expected}";
        return seen == expected;
    }

    /// <summary>
    /// Arg = "netId|name": the name other players read, without its colours and the star the game adds to a changed name.
    /// </summary>
    [ClientCheck("name", Timeout = 4, Hold = 0.3)]
    private static bool? Name(ClientRequest request)
    {
        string[] parts = request.Arg.Split('|', 2);
        if (!TryFindHub(request, parts[0], out ReferenceHub hub)) return false;

        string displayName = hub.nicknameSync.DisplayName;
        if (displayName.EndsWith(ChangedNameMark, StringComparison.Ordinal))
            displayName = displayName[..^ChangedNameMark.Length];
        string seen = RichText.RemoveTags(displayName);
        request.Detail = $"seen '{seen}'";
        return seen == parts[1];
    }

    /// <summary>
    /// Arg = "netId|x|y|z|tolerance": where a player is drawn. The server hides the players that are too far away.
    /// </summary>
    [ClientCheck("position", Timeout = 4, Hold = 0.3)]
    private static bool? Position(ClientRequest request)
    {
        string[] parts = request.Arg.Split('|');
        if (!TryFindHub(request, parts[0], out ReferenceHub hub)) return false;

        var expected = new Vector3(ParseNumber(parts[1]), ParseNumber(parts[2]), ParseNumber(parts[3]));
        FpcStandardRoleBase body = hub.roleManager.CurrentRole.TryCast<FpcStandardRoleBase>();
        if (body == null) return request.Fail("this player has no body");
        if (body.FpcModule.Motor.IsInvisible)
            return request.Fail("the server hides this player from the client (too far away?)");

        Vector3 seen = hub.transform.position;
        float distance = Vector3.Distance(seen, expected);
        request.Detail = string.Create(
            CultureInfo.InvariantCulture,
            $"seen at ({seen.x:0.00}, {seen.y:0.00}, {seen.z:0.00}), {distance:0.00} m away");
        return distance <= ParseNumber(parts[4]);
    }

    /// <summary>
    /// Arg = "netId:itemType": the item in a player's hand (-1: empty hand).
    /// </summary>
    [ClientCheck("item", Timeout = 4, Hold = 0.3)]
    private static bool? Item(ClientRequest request)
    {
        string[] parts = request.Arg.Split(':');
        if (!TryFindHub(request, parts[0], out ReferenceHub hub)) return false;

        ItemType seen = hub.inventory.CurItem.TypeId;
        request.Detail = $"holds {seen}";
        return (int)seen == int.Parse(parts[1]);
    }

    /// <summary>
    /// Arg = item types in ascending order, separated by commas: this client's own inventory (empty: nothing).
    /// </summary>
    [ClientCheck("inventory", Timeout = 4, Hold = 0.3)]
    private static bool? Inventory(ClientRequest request)
    {
        if (!ReferenceHub.TryGetLocalHub(out ReferenceHub hub)) return request.Fail("no local player");

        var types = new List<int>();
        foreach (Il2CppSystem.Collections.Generic.KeyValuePair<ushort, ItemBase> item in hub.inventory.UserInventory.Items)
            types.Add((int)item.Value.ItemTypeId);
        types.Sort();
        string seen = string.Join(",", types);
        request.Detail = $"seen [{seen}], expected [{request.Arg}]";
        return seen == request.Arg;
    }

    private static bool TryFindHub(ClientRequest request, string netId, out ReferenceHub hub)
    {
        hub = FindHub(netId);
        return hub != null || request.Fail($"player netId {netId} is missing on the client");
    }

    private static float ParseNumber(string text) => float.Parse(text, CultureInfo.InvariantCulture);
}
