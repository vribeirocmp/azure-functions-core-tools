// Copyright (c) .NET Foundation. All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.CommandLine;
using Azure.Functions.Cli.Commands.Update;
using Semver;
using Xunit;

namespace Azure.Functions.Cli.Tests.Commands.Update;

public sealed class UpdateCommandTests
{
    [Fact]
    public void Update_HasExpectedOptions()
    {
        var cmd = new UpdateCommand();

        Assert.Contains(cmd.Options, o => o.Name == "--prerelease");
        Assert.Contains(cmd.Options, o => o.Name == "--version");
        Assert.Contains(cmd.Options, o => o.Name == "--yes");
    }

    [Theory]
    [InlineData("5.1.0")]
    [InlineData("v5.1.0")]
    [InlineData("V5.1.0")]
    public void Version_AcceptsWithAndWithoutLeadingV(string input)
    {
        var cmd = new UpdateCommand();
        ParseResult parse = Parse(cmd, "--version", input);

        Assert.Empty(parse.Errors);
        SemVersion? value = parse.GetValue(cmd.VersionOption);
        Assert.NotNull(value);
        Assert.Equal("5.1.0", value!.ToString());
    }

    [Fact]
    public void Version_PrereleaseSuffix_Parses()
    {
        var cmd = new UpdateCommand();
        ParseResult parse = Parse(cmd, "--version", "v5.0.0-preview.1");

        Assert.Empty(parse.Errors);
        SemVersion? value = parse.GetValue(cmd.VersionOption);
        Assert.Equal("5.0.0-preview.1", value!.ToString());
    }

    [Fact]
    public void Version_Invalid_ProducesParseError()
    {
        var cmd = new UpdateCommand();
        ParseResult parse = Parse(cmd, "--version", "not-a-version");

        Assert.NotEmpty(parse.Errors);
    }

    [Fact]
    public void Version_Absent_DefaultsToNull()
    {
        var cmd = new UpdateCommand();
        ParseResult parse = Parse(cmd);

        Assert.Empty(parse.Errors);
        Assert.Null(parse.GetValue(cmd.VersionOption));
    }

    [Fact]
    public void Prerelease_Flag_Parses()
    {
        var cmd = new UpdateCommand();
        ParseResult parse = Parse(cmd, "--prerelease");

        Assert.Empty(parse.Errors);
        Assert.True(parse.GetValue(cmd.PrereleaseOption));
    }

    private static ParseResult Parse(UpdateCommand cmd, params string[] args)
    {
        var root = new RootCommand();
        root.Subcommands.Add(cmd);
        return root.Parse([cmd.Name, .. args]);
    }
}
