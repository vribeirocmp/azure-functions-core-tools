// Copyright (c) .NET Foundation. All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Azure.Functions.Cli.Common;
using Microsoft.Extensions.Logging;
using Semver;

namespace Azure.Functions.Cli.Update;

/// <summary>
/// <see cref="IReleaseFeed"/> backed by GitHub releases. Prefers the GitHub CLI
/// (<c>gh</c>) so requests reuse the user's authentication, falling back to an
/// unauthenticated HTTP request when <c>gh</c> is unavailable. SemVer
/// classification (stable vs prerelease) is driven by the release tag's SemVer
/// prerelease label, not GitHub's <c>prerelease</c> boolean, so that
/// <c>func update</c> agrees with the existing install scripts.
/// </summary>
internal sealed class GitHubReleaseFeed(
    IGitHubCli gitHubCli,
    IHttpClientFactory httpClientFactory,
    ILogger<GitHubReleaseFeed> logger) : IReleaseFeed
{
    /// <summary>Named <see cref="HttpClient"/> identifier; registered alongside this service.</summary>
    internal const string HttpClientName = "github";

    /// <summary>The func CLI only updates within its own major version line.</summary>
    private const int SupportedMajor = 5;

    private const string RepoReleasesPath = "repos/Azure/azure-functions-core-tools/releases";
    private const string ReleasesEndpoint = RepoReleasesPath + "?per_page=100";

    private readonly IGitHubCli _gitHubCli = gitHubCli ?? throw new ArgumentNullException(nameof(gitHubCli));
    private readonly IHttpClientFactory _httpClientFactory = httpClientFactory ?? throw new ArgumentNullException(nameof(httpClientFactory));
    private readonly ILogger<GitHubReleaseFeed> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    public async Task<Release?> GetLatestAsync(bool includePrerelease, CancellationToken cancellationToken)
    {
        IReadOnlyList<Release> releases = await FetchReleasesAsync(cancellationToken);

        return releases
            .Where(r => r.Version.Major == SupportedMajor && (includePrerelease || !r.IsPrerelease))
            .OrderByDescending(r => r.Version, SemVersion.PrecedenceComparer)
            .FirstOrDefault();
    }

    public async Task<Release?> GetVersionAsync(SemVersion version, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(version);

        // A request for any other major can't match a func CLI release, so it
        // short-circuits without a network call.
        if (version.Major != SupportedMajor)
        {
            return null;
        }

        string? json = await GetReleaseByTagJsonAsync(version, cancellationToken);
        return json is null ? null : ParseSingleRelease(json);
    }

    private async Task<IReadOnlyList<Release>> FetchReleasesAsync(CancellationToken cancellationToken)
    {
        string json = await GetReleasesJsonAsync(cancellationToken);
        return ParseReleases(json);
    }

    private async Task<string> GetReleasesJsonAsync(CancellationToken cancellationToken)
    {
        string? viaCli = await _gitHubCli.TryGetApiResponseAsync(ReleasesEndpoint, cancellationToken);
        if (viaCli is not null)
        {
            _logger.LogDebug("Listed func releases via the GitHub CLI.");
            return viaCli;
        }

        _logger.LogDebug("GitHub CLI unavailable; listing func releases over HTTP.");
        return await FetchOverHttpAsync(cancellationToken);
    }

    private async Task<string> FetchOverHttpAsync(CancellationToken cancellationToken)
    {
        using HttpClient client = _httpClientFactory.CreateClient(HttpClientName);
        using HttpRequestMessage request = CreateRequest(ReleasesEndpoint);

        using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

        EnsureSuccessOrThrowGraceful(response);

        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    private async Task<string?> GetReleaseByTagJsonAsync(SemVersion version, CancellationToken cancellationToken)
    {
        // v5 release tags are always 'v'-prefixed, so the tag is reconstructed
        // straight from the version rather than paging the full release list.
        string endpoint = $"{RepoReleasesPath}/tags/v{version}";

        string? viaCli = await _gitHubCli.TryGetApiResponseAsync(endpoint, cancellationToken);
        if (viaCli is not null)
        {
            _logger.LogDebug("Fetched func release {Version} via the GitHub CLI.", version);
            return viaCli;
        }

        _logger.LogDebug("GitHub CLI unavailable or release missing; fetching {Version} over HTTP.", version);
        return await FetchTagOverHttpAsync(endpoint, cancellationToken);
    }

    private async Task<string?> FetchTagOverHttpAsync(string endpoint, CancellationToken cancellationToken)
    {
        using HttpClient client = _httpClientFactory.CreateClient(HttpClientName);
        using HttpRequestMessage request = CreateRequest(endpoint);

        using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

        // A missing tag is the expected "no such version" outcome, unlike the
        // list endpoint where a 404 means the API moved.
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        EnsureSuccessOrThrowGraceful(response);

        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    private static HttpRequestMessage CreateRequest(string endpoint)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
        return request;
    }

    private IReadOnlyList<Release> ParseReleases(string json)
    {
        // A malformed body means GitHub's response shape changed: that's a bug
        // for us to fix, not something the user can act on, so JsonException is
        // left to surface unwrapped rather than dressed up as a GracefulException.
        GitHubRelease[]? raw = JsonSerializer.Deserialize(json, UpdateJsonContext.Default.GitHubReleaseArray);

        if (raw is null || raw.Length == 0)
        {
            return [];
        }

        var parsed = new List<Release>(raw.Length);
        foreach (GitHubRelease entry in raw)
        {
            if (TryParse(entry, out Release release))
            {
                parsed.Add(release);
            }
        }

        return parsed;
    }

    private Release? ParseSingleRelease(string json)
    {
        GitHubRelease? raw = JsonSerializer.Deserialize(json, UpdateJsonContext.Default.GitHubRelease);
        return raw is not null && TryParse(raw, out Release release) ? release : null;
    }

    private bool TryParse(GitHubRelease entry, out Release release)
    {
        // Strip a single leading 'v' if present, then require strict SemVer 2.0.
        // Tags that don't parse strictly (e.g. legacy "release-2024-01") are
        // skipped rather than throwing; func update simply ignores them.
        string raw = entry.TagName;
        string stripped = raw.StartsWith('v') ? raw[1..] : raw;

        if (!SemVersion.TryParse(stripped, SemVersionStyles.Strict, out SemVersion? version))
        {
            _logger.LogDebug("Skipping release with unparseable tag {Tag}.", raw);
            release = null!;
            return false;
        }

        IReadOnlyList<ReleaseAsset> assets = entry.Assets is { Count: > 0 }
            ? [.. entry.Assets.Select(a => new ReleaseAsset(a.Name, a.DownloadUrl, a.Size, Sha256: null))]
            : [];

        release = new Release(
            Version: version,
            IsPrerelease: version.IsPrerelease,
            TagName: raw,
            Assets: assets);
        return true;
    }

    private static void EnsureSuccessOrThrowGraceful(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        if (response.StatusCode == HttpStatusCode.Forbidden && IsRateLimited(response))
        {
            throw new GracefulException(
                "GitHub API rate limit reached. Try again in a little while.",
                isUserError: true);
        }

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            throw new GracefulException(
                "GitHub returned 404 while listing func releases. The releases endpoint may have moved.",
                isUserError: true);
        }

        if ((int)response.StatusCode >= 500)
        {
            throw new GracefulException(
                $"GitHub returned {(int)response.StatusCode} while listing releases. Try again later.",
                isUserError: true);
        }

        throw new GracefulException(
            $"Unexpected response ({(int)response.StatusCode} {response.ReasonPhrase}) from GitHub releases.",
            isUserError: true);
    }

    private static bool IsRateLimited(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("X-RateLimit-Remaining", out IEnumerable<string>? values))
        {
            return false;
        }

        string? first = values.FirstOrDefault();
        return first is not null
            && int.TryParse(first, out int remaining)
            && remaining == 0;
    }
}
