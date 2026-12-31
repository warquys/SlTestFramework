using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;

namespace SlTest.Protocol;

/// <summary>
/// What the test process and the server need to find each other: environment variables set by the first for the second.
/// </summary>
internal static class SessionVariables
{
    public const string Port = "SLTEST_SESSION_PORT";
    public const string Token = "SLTEST_SESSION_TOKEN";
    public const string TestAssembly = "SLTEST_SESSION_ASSEMBLY";

    /// <summary>
    /// Id of the test process: the server does not outlive it.
    /// </summary>
    public const string TestProcess = "SLTEST_SESSION_PROCESS";

    /// <summary>
    /// "1": the server has a window.
    /// </summary>
    public const string ShowServer = "SLTEST_SHOW_SERVER";
}

internal enum SessionOutcome : byte
{
    Passed,
    Failed,
    Skipped,
}

/// <summary>
/// A method to call in the server, by its name and the types of its parameters: on Linux, the test process and the server do not
/// read the same build of the test DLL.
/// </summary>
internal sealed class SessionCall
{
    private const BindingFlags AnyMethod
        = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    public string Assembly { get; set; } = "";
    public string Class { get; set; } = "";
    public string Method { get; set; } = "";
    public string[] Parameters { get; set; } = [];
    public object[] Arguments { get; set; } = [];

    public static string[] ReadParameters(MethodInfo method)
        => method.GetParameters().Select(parameter => parameter.ParameterType.ToString()).ToArray();

    public MethodInfo Find()
        => System.Reflection.Assembly.Load(Assembly)
            .GetType(Class, throwOnError: true)
            .GetMethods(AnyMethod)
            .First(method => method.Name == Method && ReadParameters(method).SequenceEqual(Parameters));

    public void Write(BinaryWriter writer)
    {
        writer.Write(Assembly);
        writer.Write(Class);
        writer.Write(Method);
        SessionValue.Write(writer, Parameters);
        SessionValue.Write(writer, Arguments);
    }

    public static SessionCall Read(BinaryReader reader) => new()
    {
        Assembly = reader.ReadString(),
        Class = reader.ReadString(),
        Method = reader.ReadString(),
        Parameters = (string[])SessionValue.Read(reader),
        Arguments = (object[])SessionValue.Read(reader),
    };
}

/// <summary>
/// "Run this test": a new instance of its class, then each call in order.
/// </summary>
internal sealed class SessionRequest
{
    public string Name { get; set; } = "";
    public string Class { get; set; } = "";
    public object[] ConstructorArguments { get; set; } = [];
    public IReadOnlyList<SessionCall> SetUp { get; set; } = [];
    public SessionCall Test { get; set; }
    public IReadOnlyList<SessionCall> TearDown { get; set; } = [];
    public double TimeoutSeconds { get; set; }

    /// <summary>
    /// In-game tests of the test DLL, 0 if unknown.
    /// </summary>
    public int Total { get; set; }

    /// <summary>
    /// The game was just closed and starts again: wait for it before the test.
    /// </summary>
    public bool NewClient { get; set; }

    public void Write(BinaryWriter writer)
    {
        writer.Write(Name);
        writer.Write(Class);
        SessionValue.Write(writer, ConstructorArguments);
        WriteCalls(writer, SetUp);
        Test.Write(writer);
        WriteCalls(writer, TearDown);
        writer.Write(TimeoutSeconds);
        writer.Write(Total);
        writer.Write(NewClient);
    }

    public static SessionRequest Read(BinaryReader reader) => new()
    {
        Name = reader.ReadString(),
        Class = reader.ReadString(),
        ConstructorArguments = (object[])SessionValue.Read(reader),
        SetUp = ReadCalls(reader),
        Test = SessionCall.Read(reader),
        TearDown = ReadCalls(reader),
        TimeoutSeconds = reader.ReadDouble(),
        Total = reader.ReadInt32(),
        NewClient = reader.ReadBoolean(),
    };

    private static void WriteCalls(BinaryWriter writer, IReadOnlyList<SessionCall> calls)
    {
        writer.Write(calls.Count);
        foreach (SessionCall call in calls)
            call.Write(writer);
    }

    private static List<SessionCall> ReadCalls(BinaryReader reader)
        => Enumerable.Range(0, reader.ReadInt32()).Select(_ => SessionCall.Read(reader)).ToList();
}

/// <summary>
/// How a test ended.
/// </summary>
internal sealed class SessionReply
{
    public SessionOutcome Outcome { get; set; }
    public string Message { get; set; } = "";

    /// <summary>
    /// In the format of .NET, which editors turn into links.
    /// </summary>
    public string StackTrace { get; set; } = "";

    /// <summary>
    /// The checks of the test, one per line.
    /// </summary>
    public string Output { get; set; } = "";

    public void Write(BinaryWriter writer)
    {
        writer.Write((byte)Outcome);
        writer.Write(Message);
        writer.Write(StackTrace);
        writer.Write(Output);
    }

    public static SessionReply Read(BinaryReader reader) => new()
    {
        Outcome = (SessionOutcome)reader.ReadByte(),
        Message = reader.ReadString(),
        StackTrace = reader.ReadString(),
        Output = reader.ReadString(),
    };
}

/// <summary>
/// The arguments of [TestCase], [InlineData] and [DataRow]: what an attribute can hold, and decimals.
/// </summary>
internal static class SessionValue
{
    private enum Kind : byte
    {
        Null,
        Simple,
        Enum,
        Type,
        Array,
    }

    public static void Write(BinaryWriter writer, object value)
    {
        switch (value)
        {
            case null:
                writer.Write((byte)Kind.Null);
                break;
            case Enum:
                writer.Write((byte)Kind.Enum);
                WriteType(writer, value.GetType());
                writer.Write(((Enum)value).ToString("D"));
                break;
            case Type type:
                writer.Write((byte)Kind.Type);
                WriteType(writer, type);
                break;
            case Array { Rank: 1 } array:
                writer.Write((byte)Kind.Array);
                WriteType(writer, array.GetType().GetElementType());
                writer.Write(array.Length);
                foreach (object item in array)
                    Write(writer, item);
                break;
            default:
                WriteSimple(writer, value);
                break;
        }
    }

    public static object Read(BinaryReader reader)
    {
        var kind = (Kind)reader.ReadByte();
        switch (kind)
        {
            case Kind.Null:
                return null;
            case Kind.Enum:
                Type enumType = ReadType(reader);
                return Enum.Parse(enumType, reader.ReadString());
            case Kind.Type:
                return ReadType(reader);
            case Kind.Array:
                Type itemType = ReadType(reader);
                var array = Array.CreateInstance(itemType, reader.ReadInt32());
                for (int i = 0; i < array.Length; i++)
                    array.SetValue(Read(reader), i);
                return array;
            default:
                return ReadSimple(reader);
        }
    }

    /// <summary>
    /// The types of .NET itself without their assembly, which has another name in the game.
    /// </summary>
    private static void WriteType(BinaryWriter writer, Type type)
        => writer.Write(type.Assembly == typeof(object).Assembly ? type.FullName : type.AssemblyQualifiedName);

    private static Type ReadType(BinaryReader reader) => Type.GetType(reader.ReadString(), throwOnError: true);

    private static void WriteSimple(BinaryWriter writer, object value)
    {
        TypeCode code = Type.GetTypeCode(value.GetType());
        if (code is TypeCode.Object or TypeCode.DBNull)
        {
            throw new NotSupportedException(
                $"An argument of type {value.GetType()} cannot be sent to the server: use numbers, texts, enums, types or arrays.");
        }

        writer.Write((byte)Kind.Simple);
        writer.Write((byte)code);
        // Numbers as text, exactly.
        IFormattable formattable = value is float or double ? (IFormattable)value : null;
        writer.Write(value is DateTime date
            ? date.ToString("O", CultureInfo.InvariantCulture)
            : formattable?.ToString("R", CultureInfo.InvariantCulture)
                ?? Convert.ToString(value, CultureInfo.InvariantCulture));
    }

    private static object ReadSimple(BinaryReader reader)
    {
        var code = (TypeCode)reader.ReadByte();
        string text = reader.ReadString();
        return code == TypeCode.DateTime
            ? DateTime.Parse(text, null, DateTimeStyles.RoundtripKind)
            : Convert.ChangeType(text, code, CultureInfo.InvariantCulture);
    }
}
