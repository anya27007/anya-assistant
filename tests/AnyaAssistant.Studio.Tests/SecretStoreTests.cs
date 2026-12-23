// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Infrastructure.Security;
using Xunit;

namespace AnyaAssistant.Studio.Tests;

public sealed class SecretStoreTests
{
    [Fact]
    public void WindowsSecretStoreWritesReadsAndDeletes()
    {
        if (!OperatingSystem.IsWindows()) return;
        var store = new WindowsSecretStore();
        string target = "AnyaAssistant/test-" + Guid.NewGuid().ToString("N");
        try
        {
            store.Write(target, "secret-value");
            Assert.Equal("secret-value", store.Read(target));
            store.Delete(target);
            Assert.Null(store.Read(target));
        }
        finally
        {
            try { store.Delete(target); } catch (System.ComponentModel.Win32Exception) { }
        }
    }
}
