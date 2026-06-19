// Copyright (c) .NET Foundation. All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Azure.Functions.Cli.Update;
using Semver;
using Xunit;

namespace Azure.Functions.Cli.Tests.Update;

public sealed class UpdateChannelTests
{
    [Fact]
    public void Latest_IsNotPinned()
    {
        var channel = UpdateChannel.Latest(includePrerelease: true);

        Assert.False(channel.IsPinned);
        Assert.Null(channel.PinnedVersion);
        Assert.True(channel.IncludePrerelease);
    }

    [Fact]
    public void Pinned_SetsVersionAndIsPinned()
    {
        var version = SemVersion.Parse("5.1.0", SemVersionStyles.Strict);

        var channel = UpdateChannel.Pinned(version);

        Assert.True(channel.IsPinned);
        Assert.Equal(version, channel.PinnedVersion);
    }

    [Fact]
    public void Pinned_NullVersion_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => UpdateChannel.Pinned(null!));
    }
}
