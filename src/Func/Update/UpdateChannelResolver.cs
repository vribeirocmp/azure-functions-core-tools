// Copyright (c) .NET Foundation. All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Semver;

namespace Azure.Functions.Cli.Update;

/// <summary>
/// Turns the user's <c>func update</c> inputs (<c>--prerelease</c>,
/// <c>--version</c>) into a resolved <see cref="UpdateChannel"/>. While v5 is in
/// preview there is no stable v5 release yet, so the default channel includes
/// prereleases.
/// </summary>
internal sealed class UpdateChannelResolver(bool includePrereleaseByDefault)
{
    // Default used by DI during the v5 preview; flip to false at v5 GA.
    public UpdateChannelResolver()
        : this(includePrereleaseByDefault: true)
    {
    }

    public UpdateChannel Resolve(bool prereleaseRequested, SemVersion? pinnedVersion)
    {
        if (pinnedVersion is not null)
        {
            return UpdateChannel.Pinned(pinnedVersion);
        }

        return UpdateChannel.Latest(prereleaseRequested || includePrereleaseByDefault);
    }
}
