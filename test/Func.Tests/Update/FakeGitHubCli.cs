// Copyright (c) .NET Foundation. All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Azure.Functions.Cli.Update;

namespace Azure.Functions.Cli.Tests.Update;

/// <summary>
/// Test double for <see cref="IGitHubCli"/> that returns a canned response
/// without spawning a real <c>gh</c> process. A <see langword="null"/> response
/// models <c>gh</c> being unavailable, exercising the feed's HTTP fallback.
/// </summary>
internal sealed class FakeGitHubCli(string? response = null) : IGitHubCli
{
    private readonly string? _response = response;

    public int CallCount { get; private set; }

    public string? LastEndpoint { get; private set; }

    public Task<string?> TryGetApiResponseAsync(string endpoint, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CallCount++;
        LastEndpoint = endpoint;
        return Task.FromResult(_response);
    }
}
