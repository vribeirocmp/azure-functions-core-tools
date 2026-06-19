// Copyright (c) .NET Foundation. All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.CommandLine;
using System.CommandLine.Parsing;
using Azure.Functions.Cli.Common;
using Azure.Functions.Cli.Hosting;
using Semver;

namespace Azure.Functions.Cli.Commands.Update;

/// <summary>
/// Updates the installed func CLI in place: resolves the requested release
/// channel, downloads the matching GitHub release asset for the current RID,
/// swaps the on-disk binary with backup/rollback, and verifies via
/// <c>func --version</c>.
/// </summary>
/// <remarks>
/// Option surface is wired up now so help text, parser composition, and DI
/// registration land in one place. The download/swap/verify pipeline is added
/// in follow-up commits.
/// </remarks>
internal sealed class UpdateCommand : FuncCliCommand, IBuiltInCommand
{
    public Option<bool> PrereleaseOption { get; } = new("--prerelease")
    {
        Description = "Update to the latest release including prereleases. Default: stable releases only.",
    };

    public Option<SemVersion?> VersionOption { get; } = new("--version")
    {
        Description = "Pin to a specific CLI version, with or without a leading 'v' (e.g. 5.1.0 or v5.1.0).",
        CustomParser = ParseVersion,
    };

    public Option<bool> YesOption { get; } = new("--yes", "-y")
    {
        Description = "Answer yes to confirmation prompts. Required when running non-interactively.",
    };

    public UpdateCommand()
        : base(
            "update",
            "Update the installed func CLI in place. Defaults to the latest stable release; "
            + "use '--prerelease' for the latest prerelease, or '--version' to pin a specific build.")
    {
        Options.Add(PrereleaseOption);
        Options.Add(VersionOption);
        Options.Add(YesOption);
    }

    protected override Task<int> ExecuteAsync(ParseResult parseResult, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parseResult);

        // The pipeline (channel resolution -> GitHub release lookup -> download
        // -> swap -> verify) is being added in follow-up commits. Surfacing a
        // GracefulException keeps the placeholder discoverable in --help while
        // making accidental invocations harmless and clearly self-described.
        throw new GracefulException(
            "'func update' is not yet implemented. Re-run the install script from "
            + "https://aka.ms/func-cli/install.sh or https://aka.ms/func-cli/install.ps1 to update in the meantime.",
            isUserError: true);
    }

    private static SemVersion? ParseVersion(ArgumentResult result)
    {
        string? token = result.Tokens.Count > 0 ? result.Tokens[0].Value : null;
        if (string.IsNullOrEmpty(token))
        {
            return null;
        }

        // Accept both '5.1.0' and 'v5.1.0': func release tags carry the 'v',
        // but users think of the bare version.
        string stripped = token[0] is 'v' or 'V' ? token[1..] : token;

        if (SemVersion.TryParse(stripped, SemVersionStyles.Strict, out SemVersion? version))
        {
            return version;
        }

        result.AddError($"'{token}' isn't a valid version. Use a SemVer value like 5.1.0 or v5.1.0.");
        return null;
    }
}
