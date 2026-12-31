using LabApi.Features.Wrappers;
using PlayerRoles;

namespace SlTest;

/// <summary>
/// What a project adds to the course of a run. Every non-abstract class deriving from it, in a test DLL, is created once
/// and called by the framework. Optional: without any, the default values apply.
/// </summary>
public abstract class TestFixture
{
    /// <summary>
    /// Is the server ready for the tests (project data loaded)? Awaited for 30 s at most.
    /// </summary>
    public virtual bool IsServerReady => true;

    /// <summary>
    /// Is the real client ready (project data received)? Awaited for 60 s at most.
    /// </summary>
    public virtual bool IsClientReady(Player client) => true;

    /// <summary>
    /// Before the first test: create the actors (<see cref="TestContext.Actor"/>), set up the simulations.
    /// </summary>
    public virtual void BeforeRun(TestContext test)
    {
    }

    /// <summary>
    /// After the last test: remove what <see cref="BeforeRun"/> set up.
    /// </summary>
    public virtual void AfterRun()
    {
    }

    /// <summary>
    /// Puts an actor or the real client back in its starting state, before each test. Default: Class D.
    /// </summary>
    public virtual void Reset(Player player)
        => TestContext.Ra($"forceclass {player.PlayerId} {(int)RoleTypeId.ClassD}");
}

internal sealed class DefaultFixture : TestFixture
{
}
