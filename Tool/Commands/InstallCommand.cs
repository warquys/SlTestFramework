using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Spectre.Console;
using Spectre.Console.Cli;

namespace SlTest.Tool.Commands;

internal sealed class InstallCommand : AsyncCommand<InstallCommand.Settings>
{
    #region Methods

    public override async Task<int> ExecuteAsync(CommandContext context, Settings settings, CancellationToken cancellationToken)
    {
        await Installation.InstallAsync(settings.Server, settings.Client, settings.Branch, settings.Anomaly, cancellationToken);
        Installation.Show();
        return 0;
    }

    #endregion

    #region Nested

    public sealed class Settings : CommandSettings
    {
        [CommandOption("--server <FOLDER>")]
        [Description("Use this dedicated server instead of downloading one with SteamCMD.")]
        public string Server { get; init; }

        [CommandOption("--client <FOLDER>")]
        [Description("The modded game, for the tests with the real client (Windows).")]
        public string Client { get; init; }

        [CommandOption("--branch <NAME>")]
        [Description("Steam branch of the server.")]
        [DefaultValue("public")]
        public string Branch { get; init; }

        [CommandOption("--anomaly <VERSION>")]
        [Description("Release of https://github.com/AnomalyLabsIO/Anomaly.")]
        [DefaultValue("1.1.0")]
        public string Anomaly { get; init; }

        public override ValidationResult Validate()
        {
            if (Server != null && !Directory.Exists(Path.Combine(Server, "SCPSL_Data")))
                return ValidationResult.Error($"No dedicated server in {Server}.");

            return Client != null && !File.Exists(Path.Combine(Client, "SCPSL-ModLaunch.exe"))
                ? ValidationResult.Error($"No modded game (SCPSL-ModLaunch.exe) in {Client}.")
                : ValidationResult.Success();
        }
    }

    #endregion
}
