using System;

namespace SlTest;

/// <summary>
/// On an in-game test, or on its class for each of its tests: the modded game is closed and started again before the test. Without it,
/// the tests share the same game. No effect when there is no real client.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class NewClientAttribute : Attribute;
