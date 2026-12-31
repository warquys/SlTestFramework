using System;
using System.Runtime.InteropServices;
using SlTest.Protocol;
using Logger = LabApi.Features.Console.Logger;

namespace SlTest;

/// <summary>
/// Window that shows what the server says, with a progress bar pinned to its last line: that line is taken out of the scrolling
/// area. Only on request, and only on Windows.
/// </summary>
internal static class ConsoleWindow
{
    #region Properties & Variables

    /// <summary>
    /// Not "\x1b": followed by a digit, C# would read another character.
    /// </summary>
    private const string Escape = "\u001b";

    private const string SaveCursor = Escape + "7";
    private const string RestoreCursor = Escape + "8";
    private const string ClearLine = Escape + "[2K";
    private const string NoStyle = Escape + "[0m";
    private const string Bold = Escape + "[1m";
    private const string Green = Escape + "[92m";
    private const string Red = Escape + "[91m";
    private const string Gray = Escape + "[90m";
    private const string WhiteOnRed = Escape + "[1;97;41m";

    private const int MaxCells = 60;
    private const int MinCells = 10;
    private const int MinRows = 4;
    private const int MinColumns = 40;

    private const uint ReadWrite = 0xC0000000;
    private const uint ShareReadWrite = 3;
    private const uint OpenExisting = 3;
    private const uint ProcessedOutput = 0x1;
    private const uint VirtualTerminal = 0x4;

    /// <summary>
    /// The server writes from several threads.
    /// </summary>
    private static readonly object Sync = new();

    private static IntPtr _console;
    private static int _rows;

    #endregion

    #region Methods

    public static void Open()
    {
        if (Environment.GetEnvironmentVariable(SessionVariables.ShowServer) != "1") return;
        if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;

        // The hidden one it was started with.
        FreeConsole();
        if (!AllocConsole()) return;

        IntPtr handle = CreateFileW("CONOUT$", ReadWrite, ShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
        if (handle == new IntPtr(-1) || !GetConsoleMode(handle, out uint mode)) return;
        if (!SetConsoleMode(handle, mode | ProcessedOutput | VirtualTerminal)) return;

        SetConsoleTitleW("SlTest server");
        _console = handle;
        Logger.Info("[sltest] closing this window stops the tests.");
    }

    public static void WriteLine(string text, ConsoleColor color)
    {
        if (_console == IntPtr.Zero) return;

        lock (Sync)
            Write($"{ToEscape(color)}{text}{NoStyle}\n");
    }

    /// <summary>
    /// While something loads: the time left before the server gives up.
    /// </summary>
    public static void DrawWait(string step, double seconds, double timeout)
        => Draw(step, (int)seconds, (int)timeout, $" {seconds:0} s / {timeout:0} s", "", "", Green);

    /// <summary>
    /// <paramref name="total"/>: 0 if the test framework does not tell.
    /// </summary>
    public static void DrawTests(int done, int total, int failed, int skipped, string test)
    {
        string count = total > 0 ? $" {done}/{total} ({done * 100 / total} %)" : $" {done} done";
        Draw("Tests", done, total, count, $"  failed: {failed}", $"  skipped: {skipped}  {test}", failed > 0 ? Red : Green);
    }

    private static void Draw(string title, int done, int total, string count, string failures, string rest, string barColor)
    {
        if (_console == IntPtr.Zero || !GetConsoleScreenBufferInfo(_console, out BufferInfo info)) return;

        int rows = info.Bottom - info.Top + 1;
        int columns = info.Right - info.Left + 1;
        if (rows < MinRows || columns < MinColumns) return;

        // The last column stays empty: writing there would wrap to the next line.
        int room = columns - 1 - title.Length - " []".Length - count.Length - failures.Length;
        if (rest.Length > room - MinCells) rest = "";
        int cells = Math.Max(0, Math.Min(MaxCells, room - rest.Length));
        int fullCells = total > 0 ? Math.Min(cells, done * cells / total) : 0;
        string bar = $"{barColor}{new string('█', fullCells)}{Gray}{new string('░', cells - fullCells)}{NoStyle}";
        string failureColor = barColor == Red ? WhiteOnRed : "";
        string line = $"{title} [{bar}]{Bold}{count}{NoStyle}{failureColor}{failures}{NoStyle}{rest}";

        lock (Sync)
        {
            string reservation = "";
            if (rows != _rows)
            {
                // Scrolling area = everything but the last line. The "\n" first frees that line if the cursor is on it.
                reservation = $"\n{Escape}[1A{SaveCursor}{Escape}[1;{rows - 1}r{RestoreCursor}";
                _rows = rows;
            }
            Write($"{reservation}{SaveCursor}{Escape}[{rows};1H{NoStyle}{ClearLine}{line}{RestoreCursor}");
        }
    }

    private static string ToEscape(ConsoleColor color) => color switch
    {
        ConsoleColor.Red or ConsoleColor.DarkRed => Red,
        ConsoleColor.Yellow or ConsoleColor.DarkYellow => Escape + "[93m",
        ConsoleColor.Green or ConsoleColor.DarkGreen => Green,
        ConsoleColor.Cyan or ConsoleColor.DarkCyan => Escape + "[96m",
        ConsoleColor.Blue or ConsoleColor.DarkBlue => Escape + "[94m",
        ConsoleColor.Magenta or ConsoleColor.DarkMagenta => Escape + "[95m",
        _ => NoStyle,
    };

    private static void Write(string text) => WriteConsoleW(_console, text, (uint)text.Length, out _, IntPtr.Zero);

    [DllImport("kernel32.dll")]
    private static extern bool FreeConsole();

    [DllImport("kernel32.dll")]
    private static extern bool AllocConsole();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool SetConsoleTitleW(string title);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateFileW(
        string name,
        uint access,
        uint share,
        IntPtr security,
        uint disposition,
        uint flags,
        IntPtr template);

    [DllImport("kernel32.dll")]
    private static extern bool GetConsoleMode(IntPtr console, out uint mode);

    [DllImport("kernel32.dll")]
    private static extern bool SetConsoleMode(IntPtr console, uint mode);

    [DllImport("kernel32.dll")]
    private static extern bool GetConsoleScreenBufferInfo(IntPtr console, out BufferInfo info);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool WriteConsoleW(IntPtr console, string text, uint length, out uint written, IntPtr reserved);

    #endregion

    #region Nested

    /// <summary>
    /// CONSOLE_SCREEN_BUFFER_INFO: only the visible window (Left to Bottom) matters here.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct BufferInfo
    {
        public short SizeX;
        public short SizeY;
        public short CursorX;
        public short CursorY;
        public ushort Attributes;
        public short Left;
        public short Top;
        public short Right;
        public short Bottom;
        public short MaxX;
        public short MaxY;
    }

    #endregion
}
