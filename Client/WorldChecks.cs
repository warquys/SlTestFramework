using Il2CppMirror;
using Il2CppPlayerRoles.Ragdolls;
using Il2CppTMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SlTest;

/// <summary>
/// What this client has in its world and on its screen: "spawned", "gone", "corpse", "text", "notext".
/// </summary>
[ClientCheckClass]
public static class WorldChecks
{
    private const int MaxTextsInDetail = 5;

    /// <summary>
    /// Arg = the network id of an object.
    /// </summary>
    [ClientCheck("spawned", Timeout = 4, Hold = 0.3)]
    private static bool? Spawned(ClientRequest request)
    {
        NetworkIdentity identity = FindIdentity(request.Arg);
        if (identity == null) return request.Fail($"no object with netId {request.Arg}");

        request.Detail = identity.name;
        return true;
    }

    /// <summary>
    /// Arg = the network id of an object that must not be there.
    /// </summary>
    [ClientCheck("gone", Timeout = 4, Hold = 0.3)]
    private static bool? Gone(ClientRequest request)
    {
        NetworkIdentity identity = FindIdentity(request.Arg);
        if (identity != null) return request.Fail($"{identity.name} is still there");

        request.Detail = "gone";
        return true;
    }

    /// <summary>
    /// Arg = "netId:role": the corpse exists, has this role and something to draw.
    /// </summary>
    [ClientCheck("corpse", Timeout = 6, Hold = 0.2)]
    private static bool? Corpse(ClientRequest request)
    {
        string[] parts = request.Arg.Split(':');
        NetworkIdentity identity = FindIdentity(parts[0]);
        if (identity == null || !identity.TryGetComponent(out BasicRagdoll ragdoll)) return request.Fail("no such corpse");

        int rendererCount = ragdoll.GetComponentsInChildren<Renderer>(true).Length;
        int role = (int)ragdoll.Info.RoleType;
        request.Detail = $"role {role}, {rendererCount} renderer(s)";
        return role == int.Parse(parts[1]) && rendererCount > 0;
    }

    /// <summary>
    /// Arg = a text shown somewhere on the screen or in the world, without its rich text tags.
    /// </summary>
    [ClientCheck("text", Timeout = 5, Hold = 0.2)]
    private static bool? ShownText(ClientRequest request)
    {
        var others = new List<string>();
        foreach (string text in ShownTexts())
        {
            if (text.Contains(request.Arg))
            {
                request.Detail = text;
                return true;
            }
            others.Add(text);
        }
        return request.Fail($"{others.Count} texts, such as: {string.Join(" / ", others.Take(MaxTextsInDetail))}");
    }

    /// <summary>
    /// Arg = a text that must not be shown.
    /// </summary>
    [ClientCheck("notext", Timeout = 5, Hold = 0.5)]
    private static bool? HiddenText(ClientRequest request)
    {
        string found = ShownTexts().FirstOrDefault(text => text.Contains(request.Arg));
        request.Detail = found ?? "not shown";
        return found == null;
    }

    private static NetworkIdentity FindIdentity(string netId)
        => NetworkClient.spawned.TryGetValue(uint.Parse(netId), out NetworkIdentity identity) ? identity : null;

    /// <summary>
    /// One at a time: the search stops at the first match, reading a text of the game is not free.
    /// </summary>
    private static IEnumerable<string> ShownTexts()
    {
        foreach (TMP_Text component in Object.FindObjectsOfType<TMP_Text>())
        {
            if (!component.isActiveAndEnabled) continue;

            string text = component.text;
            if (!string.IsNullOrWhiteSpace(text)) yield return RichText.RemoveTags(text).Trim();
        }
    }
}
