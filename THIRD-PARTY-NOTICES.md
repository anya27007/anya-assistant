# Уведомления о сторонних компонентах

AnyaAssistant использует сторонние NuGet-пакеты. Лицензии ниже сверены с
метаданными `*.nuspec` в локальном кэше NuGet (`~/.nuget/packages`). Полные
тексты лицензий доступны в самих пакетах и по ссылкам на SPDX/NuGet.

## Рантайм и интерфейс

| Компонент | Версия | Лицензия | Автор / проект |
| --- | --- | --- | --- |
| Photino.NET | 4.0.16 | Apache-2.0 | TryPhotino — https://github.com/tryphotino/photino.NET |
| Vosk | 0.3.38 | Apache-2.0 | Alpha Cephei Inc — https://alphacephei.com/vosk/ |
| NAudio.WinMM | 2.2.1 | MIT | NAudio.WinMM — https://github.com/naudio/NAudio |
| SharpConsoleUI | 2.11.1 | MIT | Nikolaos Protopapas — https://nickprotop.github.io/ConsoleEx/ |

Голосовая модель `vosk-model-small-ru-0.22`, загружаемая скриптом
`Build-Studio.ps1`, распространяется Alpha Cephei Inc. под Apache-2.0.

## Веб-инструменты

| Компонент | Версия | Лицензия | Автор / проект |
| --- | --- | --- | --- |
| AngleSharp | 1.9.1 | MIT | AngleSharp — https://anglesharp.github.io/ |

## Microsoft .NET

| Компонент | Версия | Лицензия | Автор / проект |
| --- | --- | --- | --- |
| Microsoft.EntityFrameworkCore.Sqlite | 10.0.16 | MIT | Microsoft — https://docs.microsoft.com/ef/core/ |
| Microsoft.Extensions.Configuration | 10.0.16 | MIT | Microsoft — https://dot.net/ |
| Microsoft.Extensions.Configuration.EnvironmentVariables | 10.0.16 | MIT | Microsoft — https://dot.net/ |
| Microsoft.Extensions.Configuration.Json | 10.0.16 | MIT | Microsoft — https://dot.net/ |
| Microsoft.Extensions.DependencyInjection | 10.0.16 | MIT | Microsoft — https://dot.net/ |
| Microsoft.Extensions.Logging | 10.0.16 | MIT | Microsoft — https://dot.net/ |
| Microsoft.Extensions.Logging.Debug | 10.0.16 | MIT | Microsoft — https://dot.net/ |
| System.Text.Json | 10.0.16 | MIT | Microsoft — https://dot.net/ |

## Тестирование (не входит в распространяемую сборку)

| Компонент | Версия | Лицензия | Автор / проект |
| --- | --- | --- | --- |
| Microsoft.NET.Test.Sdk | 18.13.0 | MIT | Microsoft — https://github.com/microsoft/vstest |
| xunit | 2.9.3 | Apache-2.0 | xUnit.net — https://github.com/xunit/xunit |
| xunit.runner.visualstudio | 3.1.4 | Apache-2.0 | xUnit.net — https://github.com/xunit/visualstudio.xunit |

Транзитивные зависимости перечисленных пакетов распространяются на условиях
их собственных лицензий.
