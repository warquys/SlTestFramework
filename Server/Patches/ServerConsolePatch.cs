using System;
using HarmonyLib;

namespace SlTest.Patches;

[HarmonyPatch]
internal static class ServerConsolePatch
{
    [HarmonyPatch(typeof(ServerConsole), nameof(ServerConsole.AddLog))]
    [HarmonyPostfix]
    private static void ShowInWindow(string q, ConsoleColor color) => ConsoleWindow.WriteLine(q, color);
}
