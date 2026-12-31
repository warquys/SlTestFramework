using System;
using System.IO;
using Anomaly.Shared.Networking;

namespace SlTest.Protocol;

/// <summary>
/// What the tests leave: logs, screenshots, measurements.
/// </summary>
internal static class TestPaths
{
    /// <summary>
    /// The variable holds the "sltest" folder next to the test DLL.
    /// </summary>
    public static string Output(string name)
        => Path.Combine(Environment.GetEnvironmentVariable("SLTEST_OUTPUT") ?? Path.GetTempPath(), name);
}

/// <summary>
/// What the framework and the test client must agree on.
/// </summary>
internal static class TestLimits
{
    public const int MaxPayloadBytes = 8192;

    /// <summary>
    /// The rest of a reply holds its number, its result and the length of the text.
    /// </summary>
    public const int MaxDetailBytes = MaxPayloadBytes - 32;

    /// <summary>
    /// Before the kind of a built-in question: the framework's own, even if a project replaced it.
    /// </summary>
    public const string BuiltIn = "sltest:";
}

/// <summary>
/// Server to client: "check this". Kind: name of a [ClientCheck]; Arg: its parameters.
/// </summary>
public sealed class TestRequest : AuthenticatedServerToClientMessage, IAnomalyMessage
{
    public const string Name = "sltest:request";

    public string MessageName => Name;
    public MessageChannel TransportChannel => MessageChannel.ReliableOrdered;
    public override int MaxPayloadBytes => TestLimits.MaxPayloadBytes;

    public int Id { get; set; }
    public string Kind { get; set; } = "";
    public string Arg { get; set; } = "";

    public void Serialize(BinaryWriter writer)
    {
        writer.Write(Id);
        writer.Write(Kind ?? "");
        writer.Write(Arg ?? "");
    }

    public void Deserialize(BinaryReader reader)
    {
        Id = reader.ReadInt32();
        Kind = reader.ReadString();
        Arg = reader.ReadString();
    }
}

/// <summary>
/// Client to server: result of a check.
/// </summary>
public sealed class TestReply : AuthenticatedClientToServerMessage, IAnomalyMessage
{
    public const string Name = "sltest:reply";

    public string MessageName => Name;
    public MessageChannel TransportChannel => MessageChannel.ReliableOrdered;
    public override int MaxPayloadBytes => TestLimits.MaxPayloadBytes;

    public int Id { get; set; }
    public bool Ok { get; set; }
    public string Detail { get; set; } = "";

    public void Serialize(BinaryWriter writer)
    {
        writer.Write(Id);
        writer.Write(Ok);
        writer.Write(Detail ?? "");
    }

    public void Deserialize(BinaryReader reader)
    {
        Id = reader.ReadInt32();
        Ok = reader.ReadBoolean();
        Detail = reader.ReadString();
    }
}
