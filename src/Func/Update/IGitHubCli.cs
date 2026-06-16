// Copyright (c) .NET Foundation. All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace Azure.Functions.Cli.Update;

/// <summary>
/// Thin wrapper over the GitHub CLI (<c>gh</c>) so the update pipeline can reuse
/// the user's existing <c>gh</c> authentication instead of an anonymous request.
/// </summary>
internal interface IGitHubCli
{
    /// <summary>
    /// Runs <c>gh api &lt;endpoint&gt;</c> and returns the raw response body, or
    /// <see langword="null"/> when <c>gh</c> is unavailable (not installed, not
    /// authenticated, timed out, or exited non-zero) so the caller can fall back
    /// to an unauthenticated HTTP request.
    /// </summary>
    public Task<string?> TryGetApiResponseAsync(string endpoint, CancellationToken cancellationToken);
}
