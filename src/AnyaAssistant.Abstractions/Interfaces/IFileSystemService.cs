// SPDX-License-Identifier: GPL-3.0-or-later

namespace AnyaAssistant.Abstractions.Interfaces;

public interface IFileSystemService
{
    Task MoveToTrashAsync(string fullPath, CancellationToken cancellationToken = default);

    Task RevealAsync(string fullPath, CancellationToken cancellationToken = default);
}
