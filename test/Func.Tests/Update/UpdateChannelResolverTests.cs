// Copyright (c) .NET Foundation. All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Azure.Functions.Cli.Update;
using Semver;
using Xunit;

namespace Azure.Functions.Cli.Tests.Update;

public sealed class UpdateChannelResolverTests
{
    [Fact]
    public void Resolve_PinnedVersion_ReturnsPinnedChannel()
    {
        var resolver = new UpdateChannelResolver(includePrereleaseByDefault: true);
        var version = SemVersion.Parse("5.1.0", SemVersionStyles.Strict);

        UpdateChannel channel = resolver.Resolve(prereleaseRequested: false, pinnedVersion: version);

        Assert.True(channel.IsPinned);
        Assert.Equal(version, channel.PinnedVersion);
    }

    [Fact]
    public void Resolve_PinnedVersion_TakesPrecedenceOverChannelDefaults()
    {
        var resolver = new UpdateChannelResolver(includePrereleaseByDefault: false);
        var version = SemVersion.Parse("5.0.0-preview.1", SemVersionStyles.Strict);

        UpdateChannel channel = resolver.Resolve(prereleaseRequested: false, pinnedVersion: version);

        Assert.True(channel.IsPinned);
        Assert.Equal(version, channel.PinnedVersion);
    }

    [Fact]
    public void Resolve_NoVersion_PreviewDefault_IncludesPrerelease()
    {
        var resolver = new UpdateChannelResolver(includePrereleaseByDefault: true);

        UpdateChannel channel = resolver.Resolve(prereleaseRequested: false, pinnedVersion: null);

        Assert.False(channel.IsPinned);
        Assert.True(channel.IncludePrerelease);
    }

    [Fact]
    public void Resolve_NoVersion_GaDefault_StableOnly()
    {
        var resolver = new UpdateChannelResolver(includePrereleaseByDefault: false);

        UpdateChannel channel = resolver.Resolve(prereleaseRequested: false, pinnedVersion: null);

        Assert.False(channel.IsPinned);
        Assert.False(channel.IncludePrerelease);
    }

    [Fact]
    public void Resolve_NoVersion_ExplicitPrereleaseOverridesGaDefault()
    {
        var resolver = new UpdateChannelResolver(includePrereleaseByDefault: false);

        UpdateChannel channel = resolver.Resolve(prereleaseRequested: true, pinnedVersion: null);

        Assert.False(channel.IsPinned);
        Assert.True(channel.IncludePrerelease);
    }

    [Fact]
    public void DefaultCtor_UsesPreviewPrereleaseDefault()
    {
        var resolver = new UpdateChannelResolver();

        UpdateChannel channel = resolver.Resolve(prereleaseRequested: false, pinnedVersion: null);

        Assert.True(channel.IncludePrerelease);
    }
}
