// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Abstractions.Models;

namespace AnyaAssistant.Abstractions.Interfaces;

public interface IGitService
{
    Task<GitCommandResult> StatusAsync(CancellationToken cancellationToken = default);

    Task<GitCommandResult> LogAsync(int count, CancellationToken cancellationToken = default);

    Task<GitCommandResult> DiffAsync(bool staged, string? path, CancellationToken cancellationToken = default);

    Task<GitCommandResult> BranchesAsync(CancellationToken cancellationToken = default);

    Task<GitCommandResult> CreateBranchAsync(string name, CancellationToken cancellationToken = default);

    Task<GitCommandResult> SwitchBranchAsync(string name, CancellationToken cancellationToken = default);

    Task<GitCommandResult> CommitAsync(string message, CancellationToken cancellationToken = default);
}
