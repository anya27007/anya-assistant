# Уведомления о сторонних компонентах

AnyaAssistant использует сторонние NuGet-пакеты. Лицензии ниже сверены с
метаданными `*.nuspec` в локальном кэше NuGet (`~/.nuget/packages`). Полные
тексты лицензий доступны в самих пакетах и по ссылкам на SPDX/NuGet.

## Рантайм и интерфейс

| Компонент | Версия | Лицензия | Автор / проект |
| --- | --- | --- | --- |
| Photino.NET | 4.0.16 | Apache-2.0 | TryPhotino — https://github.com/tryphotino/photino.NET |
| sherpa-onnx | 1.13.8 | Apache-2.0 | https://github.com/k2-fsa/sherpa-onnx |
| NAudio.WinMM | 2.2.1 | MIT | NAudio.WinMM — https://github.com/naudio/NAudio |
| SharpConsoleUI | 2.11.1 | MIT | Nikolaos Protopapas — https://nickprotop.github.io/ConsoleEx/ |

Модель синтеза [Piper Ирина](https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/vits-piper-ru_RU-irina-medium.tar.bz2) включает данные eSpeak NG. В поставляемой карточке MODEL_CARD лицензия обучающего набора RHVoice указана как Unknown.

Голосовая модель [Zipformer RU INT8](https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/sherpa-onnx-streaming-zipformer-small-ru-vosk-int8-2025-08-16.tar.bz2)
получена из [модели Alpha Cephei](https://huggingface.co/alphacep/vosk-model-small-streaming-ru).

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
| System.Speech | 10.0.16 | MIT | Microsoft — https://dot.net/ |
| System.Text.Json | 10.0.16 | MIT | Microsoft — https://dot.net/ |

## Тестирование (не входит в распространяемую сборку)

| Компонент | Версия | Лицензия | Автор / проект |
| --- | --- | --- | --- |
| Microsoft.NET.Test.Sdk | 18.13.0 | MIT | Microsoft — https://github.com/microsoft/vstest |
| xunit | 2.9.3 | Apache-2.0 | xUnit.net — https://github.com/xunit/xunit |
| xunit.runner.visualstudio | 3.1.4 | Apache-2.0 | xUnit.net — https://github.com/xunit/visualstudio.xunit |

Транзитивные зависимости перечисленных пакетов распространяются на условиях
их собственных лицензий.
