// Copyright (c) .NET Foundation. All rights reserved.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel;
using System.Diagnostics;

namespace Azure.Functions.Cli.Update;

/// <inheritdoc cref="IGitHubCli" />
internal sealed class GitHubCli : IGitHubCli
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(15);

    public async Task<string?> TryGetApiResponseAsync(string endpoint, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(endpoint);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(_timeout);
        CancellationToken linked = timeoutCts.Token;

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "gh",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            startInfo.ArgumentList.Add("api");
            startInfo.ArgumentList.Add(endpoint);

            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return null;
            }

            try
            {
                // Drain both streams concurrently so a full stderr buffer can't
                // deadlock the child while we wait on stdout.
                Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync(linked);
                Task<string> stderrTask = process.StandardError.ReadToEndAsync(linked);

                await Task.WhenAll(stdoutTask, stderrTask);
                await process.WaitForExitAsync(linked);

                return process.ExitCode == 0 ? await stdoutTask : null;
            }
            finally
            {
                KillProcess(process);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Our own timeout fired, not caller cancellation: fall back to HTTP.
            return null;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            // gh is not installed or not on PATH: fall back to HTTP.
            return null;
        }
    }

    private static void KillProcess(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception)
        {
            // Best effort: the process likely already exited, and we must not
            // mask the original outcome (success, timeout, or failure).
        }
    }
}
