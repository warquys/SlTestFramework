using System.Threading;
using Spectre.Console.Cli;

namespace SlTest.Tool.Commands;

internal sealed class PathsCommand : Command
{
    public override int Execute(CommandContext context, CancellationToken cancellationToken)
    {
        Installation.Show();
        return 0;
    }
}
