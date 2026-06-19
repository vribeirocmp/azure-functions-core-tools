// Copyright (c) .NET Foundation. All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Azure.Functions.Cli.Common;
using Azure.Functions.Cli.Update;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Semver;
using Xunit;

namespace Azure.Functions.Cli.Tests.Update;

public sealed class GitHubReleaseFeedTests
{
    private const string FixtureResource = "Azure.Functions.Cli.Tests.Update.Fixtures.releases.json";

    [Fact]
    public async Task GetLatestAsync_StableOnly_PrefersSemVerMaxStableIgnoringNewerPrereleases()
    {
        GitHubReleaseFeed feed = CreateFeed(out _, RespondWithFixture());

        Release? latest = await feed.GetLatestAsync(includePrerelease: false, CancellationToken.None);

        Assert.NotNull(latest);
        Assert.Equal("5.1.0", latest!.Version.ToString());
        Assert.False(latest.IsPrerelease);
    }

    [Fact]
    public async Task GetLatestAsync_IncludingPrereleases_ReturnsSemVerMaxAcrossAll()
    {
        GitHubReleaseFeed feed = CreateFeed(out _, RespondWithFixture());

        Release? latest = await feed.GetLatestAsync(includePrerelease: true, CancellationToken.None);

        Assert.NotNull(latest);

        // 5.1.0 (stable) > 5.0.0-preview.2 > 5.0.0-preview.1 > 5.0.0 (stable) > 4.9.0
        // per SemVer precedence: 5.1.0 wins.
        Assert.Equal("5.1.0", latest!.Version.ToString());
    }

    [Fact]
    public async Task GetLatestAsync_TagWithoutLeadingV_ParsesAndIsSelectable()
    {
        // The fixture's "5.1.0" entry has no leading "v"; it must still be picked
        // up by GetLatestAsync(false). Covered together with case 1's assertion,
        // but expressed separately so a regression surfaces with clear intent.
        GitHubReleaseFeed feed = CreateFeed(out _, RespondWithFixture());

        Release? latest = await feed.GetLatestAsync(includePrerelease: false, CancellationToken.None);

        Assert.NotNull(latest);
        Assert.Equal("5.1.0", latest!.TagName);
    }

    [Fact]
    public async Task GetLatestAsync_UnparseableTag_IsSkippedSilently()
    {
        // The fixture contains "release-2024-01" which is not strict SemVer 2.0.
        // It must be ignored without throwing.
        GitHubReleaseFeed feed = CreateFeed(out _, RespondWithFixture());

        Release? latest = await feed.GetLatestAsync(includePrerelease: false, CancellationToken.None);

        Assert.NotNull(latest);
        Assert.NotEqual("release-2024-01", latest!.TagName);
    }

    [Fact]
    public async Task GetVersionAsync_V5Tag_FetchedViaGitHubCli_ReturnsRelease()
    {
        var cli = new FakeGitHubCli(SingleReleaseJson("v5.0.0-preview.1", prerelease: true));
        var handler = new StubHttpMessageHandler((_, _) =>
            throw new InvalidOperationException("HTTP must not be used when the GitHub CLI succeeds."));
        GitHubReleaseFeed feed = CreateFeed(handler, cli);
        var target = SemVersion.Parse("5.0.0-preview.1", SemVersionStyles.Strict);

        Release? result = await feed.GetVersionAsync(target, CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal("v5.0.0-preview.1", result!.TagName);
        Assert.True(result.IsPrerelease);
        Assert.Equal("repos/Azure/azure-functions-core-tools/releases/tags/v5.0.0-preview.1", cli.LastEndpoint);
        Assert.Null(handler.LastRequest);
    }

    [Fact]
    public async Task GetVersionAsync_NonV5Major_ReturnsNullWithoutQuerying()
    {
        var cli = new FakeGitHubCli(LoadFixtureString());
        var handler = new StubHttpMessageHandler((_, _) =>
            throw new InvalidOperationException("A non-v5 version must short-circuit before any network call."));
        GitHubReleaseFeed feed = CreateFeed(handler, cli);
        var target = SemVersion.Parse("4.9.0", SemVersionStyles.Strict);

        Release? result = await feed.GetVersionAsync(target, CancellationToken.None);

        Assert.Null(result);
        Assert.Equal(0, cli.CallCount);
        Assert.Null(handler.LastRequest);
    }

    [Fact]
    public async Task GetVersionAsync_V5TagMissing_FallsBackToHttpThenReturnsNull()
    {
        // A 404 from the tag endpoint is the expected "no such version" signal and
        // must resolve to null, not a GracefulException.
        var cli = new FakeGitHubCli(response: null);
        var handler = new StubHttpMessageHandler(RespondWithStatus(HttpStatusCode.NotFound));
        GitHubReleaseFeed feed = CreateFeed(handler, cli);
        var target = SemVersion.Parse("5.9.9", SemVersionStyles.Strict);

        Release? result = await feed.GetVersionAsync(target, CancellationToken.None);

        Assert.Null(result);
        Assert.Equal(1, cli.CallCount);
        Assert.NotNull(handler.LastRequest);
        Assert.Contains("releases/tags/v5.9.9", handler.LastRequest!.RequestUri!.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetLatestAsync_StableChannel_NoV5Stable_ReturnsNullIgnoringV4()
    {
        // During the v5 preview there's no stable v5 yet. The stable channel must
        // report "nothing to update to" rather than offering a v4 release.
        string json = ListJson(
            SingleReleaseJson("v5.0.0-preview.1", prerelease: true),
            SingleReleaseJson("v4.12.0", prerelease: false));
        GitHubReleaseFeed feed = CreateFeed(
            new StubHttpMessageHandler((_, _) => throw new InvalidOperationException("HTTP must not be used.")),
            new FakeGitHubCli(json));

        Release? latest = await feed.GetLatestAsync(includePrerelease: false, CancellationToken.None);

        Assert.Null(latest);
    }

    [Fact]
    public async Task GetLatestAsync_PrereleaseChannel_PrefersV5PrereleaseOverV4Stable()
    {
        string json = ListJson(
            SingleReleaseJson("v5.0.0-preview.1", prerelease: true),
            SingleReleaseJson("v4.12.0", prerelease: false));
        GitHubReleaseFeed feed = CreateFeed(
            new StubHttpMessageHandler((_, _) => throw new InvalidOperationException("HTTP must not be used.")),
            new FakeGitHubCli(json));

        Release? latest = await feed.GetLatestAsync(includePrerelease: true, CancellationToken.None);

        Assert.NotNull(latest);
        Assert.Equal("5.0.0-preview.1", latest!.Version.ToString());
    }

    [Fact]
    public async Task GetLatestAsync_GitHubCliAvailable_UsesCliResponseAndSkipsHttp()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            throw new InvalidOperationException("HTTP must not be used when the GitHub CLI succeeds."));
        GitHubReleaseFeed feed = CreateFeed(handler, new FakeGitHubCli(LoadFixtureString()));

        Release? latest = await feed.GetLatestAsync(includePrerelease: false, CancellationToken.None);

        Assert.NotNull(latest);
        Assert.Equal("5.1.0", latest!.Version.ToString());
        Assert.Null(handler.LastRequest);
    }

    [Fact]
    public async Task GetLatestAsync_GitHubCliUnavailable_FallsBackToHttp()
    {
        var cli = new FakeGitHubCli(response: null);
        var handler = new StubHttpMessageHandler(RespondWithFixture());
        GitHubReleaseFeed feed = CreateFeed(handler, cli);

        Release? latest = await feed.GetLatestAsync(includePrerelease: false, CancellationToken.None);

        Assert.NotNull(latest);
        Assert.Equal("5.1.0", latest!.Version.ToString());
        Assert.Equal(1, cli.CallCount);
        Assert.NotNull(handler.LastRequest);
    }

    [Fact]
    public async Task FetchReleases_MalformedJson_PropagatesJsonException()
    {
        // A malformed body is a bug-class failure (the API shape changed), not a
        // user error, so it must surface unwrapped rather than as a GracefulException.
        GitHubReleaseFeed feed = CreateFeed(out _, RespondWithFixture(), cliResponse: "{ not valid json");

        await Assert.ThrowsAsync<JsonException>(
            () => feed.GetLatestAsync(includePrerelease: false, CancellationToken.None));
    }

    [Fact]
    public async Task FetchReleases_HttpFallbackRateLimited_ThrowsGracefulUserError()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Forbidden)
            {
                Content = new StringContent("rate limit exceeded"),
            };
            response.Headers.Add("X-RateLimit-Remaining", "0");
            return response;
        });

        GitHubReleaseFeed feed = CreateFeed(handler, new FakeGitHubCli(response: null));

        GracefulException ex = await Assert.ThrowsAsync<GracefulException>(
            () => feed.GetLatestAsync(includePrerelease: false, CancellationToken.None));

        Assert.Contains("rate limit", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("GITHUB_TOKEN", ex.Message, StringComparison.Ordinal);
        Assert.True(ex.IsUserError);
    }

    [Fact]
    public async Task FetchReleases_ServerError_ThrowsGraceful()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

        GitHubReleaseFeed feed = CreateFeed(handler, new FakeGitHubCli(response: null));

        GracefulException ex = await Assert.ThrowsAsync<GracefulException>(
            () => feed.GetLatestAsync(includePrerelease: false, CancellationToken.None));

        Assert.Contains("503", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetLatestAsync_PreCancelledToken_ThrowsOperationCanceled()
    {
        var handler = new StubHttpMessageHandler(RespondWithFixture());
        GitHubReleaseFeed feed = CreateFeed(handler, new FakeGitHubCli(response: null));

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => feed.GetLatestAsync(includePrerelease: false, cts.Token));
    }

    private static Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> RespondWithFixture()
    {
        byte[] body = LoadFixture();
        return (_, _) => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(body)
            {
                Headers = { ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json") },
            },
        };
    }

    private static Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> RespondWithStatus(HttpStatusCode status) =>
        (_, _) => new HttpResponseMessage(status);

    private static string ListJson(params string[] releases) => "[" + string.Join(",", releases) + "]";

    private static string SingleReleaseJson(string tag, bool prerelease) =>
        $$"""{ "tag_name": "{{tag}}", "prerelease": {{(prerelease ? "true" : "false")}}, "assets": [] }""";

    private static byte[] LoadFixture()
    {
        using Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(FixtureResource)
            ?? throw new InvalidOperationException($"Embedded fixture '{FixtureResource}' not found.");
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    private static string LoadFixtureString() => Encoding.UTF8.GetString(LoadFixture());

    private static GitHubReleaseFeed CreateFeed(out StubHttpMessageHandler handler, Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> responder, string? cliResponse = null)
    {
        handler = new StubHttpMessageHandler(responder);
        return CreateFeed(handler, new FakeGitHubCli(cliResponse));
    }

    private static GitHubReleaseFeed CreateFeed(StubHttpMessageHandler handler, IGitHubCli gitHubCli)
    {
        IHttpClientFactory factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GitHubReleaseFeed.HttpClientName).Returns(_ => new HttpClient(handler, disposeHandler: false)
        {
            BaseAddress = new Uri("https://api.github.com/"),
        });

        return new GitHubReleaseFeed(gitHubCli, factory, NullLogger<GitHubReleaseFeed>.Instance);
    }
}
