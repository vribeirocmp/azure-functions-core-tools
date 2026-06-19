// Copyright (c) .NET Foundation. All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Semver;

namespace Azure.Functions.Cli.Update;

/// <summary>
/// The release <c>func update</c> should move to: either a specific pinned
/// version, or the newest release on the stable/prerelease channel.
/// </summary>
internal readonly record struct UpdateChannel(bool IncludePrerelease, SemVersion? PinnedVersion)
{
    /// <summary>
    /// True when a specific version was requested. <see cref="IncludePrerelease"/>
    /// only applies when this is false.
    /// </summary>
    public bool IsPinned => PinnedVersion is not null;

    public static UpdateChannel Latest(bool includePrerelease) => new(includePrerelease, null);

    public static UpdateChannel Pinned(SemVersion version) =>
        new(true, version ?? throw new ArgumentNullException(nameof(version)));
}
