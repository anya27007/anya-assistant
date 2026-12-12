namespace AnyaAssistant.Abstractions.Models;

/// <summary>Приложение, найденное каталогом приложений.</summary>
/// <param name="Name">Отображаемое имя.</param>
/// <param name="Path">Полный путь к .exe или .lnk.</param>
/// <param name="Source">Источник: StartMenu, Registry, ProgramFiles и т.д.</param>
public sealed record InstalledApplication(string Name, string Path, string Source);
