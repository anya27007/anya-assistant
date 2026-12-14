// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Application.Chat;
using AnyaAssistant.Infrastructure.Persistence;

namespace AnyaAssistant.Runtime;

/// <summary>
/// Одноразово переносит данные старой Studio из %LOCALAPPDATA%\AnyaStudio в единый
/// каталог %LOCALAPPDATA%\AnyaAssistant и убирает открытую историю чата по умолчанию,
/// если пользователь не включил ANYA_SAVE_HISTORY=1.
/// </summary>
public static class LegacyDataMigration
{
    public const string DefaultChatName = ChatSession.DefaultChat;

    public static bool Migrate(string dataDirectory, bool saveHistory)
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string defaultDirectory = Path.Combine(local, "AnyaAssistant");
        string legacyDirectory = Path.Combine(local, "AnyaStudio");
        return Migrate(dataDirectory, defaultDirectory, legacyDirectory, saveHistory);
    }

    public static bool Migrate(
        string dataDirectory,
        string defaultDirectory,
        string legacyDirectory,
        bool saveHistory)
    {
        if (!SamePath(dataDirectory, defaultDirectory) || !Directory.Exists(legacyDirectory))
            return false;

        Directory.CreateDirectory(dataDirectory);
        bool migrated = false;

        string sourceDb = Path.Combine(legacyDirectory, "anya-history.db");
        string targetDb = Path.Combine(dataDirectory, "anya-history.db");
        if (!File.Exists(targetDb) && File.Exists(sourceDb))
        {
            CopyWithRetry(sourceDb, targetDb);
            migrated = true;
        }

        string sourceProfile = Path.Combine(legacyDirectory, "profile.json");
        string targetProfile = Path.Combine(dataDirectory, "profile.json");
        if (!File.Exists(targetProfile) && File.Exists(sourceProfile))
            CopyWithRetry(sourceProfile, targetProfile);

        if (!saveHistory && File.Exists(targetDb))
        {
            try
            {
                new ConversationStore(dataDirectory, null).DeleteSession(DefaultChatName);
            }
            catch (Exception exception) when (exception is IOException
                or UnauthorizedAccessException
                or Microsoft.Data.Sqlite.SqliteException
                or InvalidOperationException)
            {
                // Повреждённая или заблокированная старая база не должна блокировать запуск.
            }
        }

        return migrated;
    }

    private static bool SamePath(string left, string right) =>
        string.Equals(
            Path.GetFullPath(left).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            Path.GetFullPath(right).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private static void CopyWithRetry(string source, string target)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                File.Copy(source, target, overwrite: false);
                return;
            }
            catch (IOException) when (attempt < 2)
            {
                Thread.Sleep(100 * (attempt + 1));
            }
        }
    }
}
