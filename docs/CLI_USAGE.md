# Работа с CLI

Практическая инструкция по запуску `anya-assistant`, настройке рабочей области
и вызову инструментов.

## Сборка и запуск

Из корня репозитория:

```powershell
dotnet restore AnyaAssistant.slnx
dotnet build AnyaAssistant.slnx
dotnet run --project src/AnyaAssistant.Cli -- --help
```

После сборки можно запускать готовый файл:

```powershell
.\src\AnyaAssistant.Cli\bin\Debug\net10.0\anya-assistant.exe --help
```

Без аргументов открывается интерактивный чат. Для one-shot команд используйте
`anya-assistant <команда>`.

## Режимы работы

```powershell
# Интерактивный чат
anya-assistant
anya-assistant chat

# Один запрос через Application
anya-assistant ask "помощь"

# Список инструментов
anya-assistant tools

# Прямой вызов инструмента
anya-assistant tool system.get_datetime

# Настройки, рабочая область и состояние
anya-assistant config
anya-assistant workspace
anya-assistant status
```

В интерактивном чате доступны `/help`, `/clear`, `/close`, `/tools`,
`/config`, `/workspace`, `/status`. `Ctrl+C` отменяет текущий запрос,
`Ctrl+Q` закрывает чат.

## Рабочая область

Инструменты `code.*` могут работать только внутри `Workspace:Root`.
По умолчанию это текущий каталог процесса.

```powershell
anya-assistant workspace
```

Если запускать exe напрямую из `bin\Debug\net10.0`, рабочая область по
умолчанию будет этой папкой. Чтобы работать с исходниками проекта, задайте
корень явно:

```powershell
cd Z:\Projects\anya-assistant
$env:ANYA_Workspace__Root = (Get-Location).Path
.\src\AnyaAssistant.Cli\bin\Debug\net10.0\anya-assistant.exe workspace
```

Или создайте `appsettings.json` рядом с exe:

```json
{
  "Workspace": {
    "Root": "Z:\\Projects\\anya-assistant"
  }
}
```

Пути внутри инструментов задаются относительно workspace. Абсолютные пути,
`..`, символические ссылки и reparse points запрещены.

## Вызов инструмента

Синтаксис:

```text
anya-assistant tool <имя> [json-аргументы]
```

Без аргументов передаётся `{}`. Для получения справки по имени и уровню риска:

```powershell
anya-assistant tools
```

Пример безопасного инструмента:

```powershell
anya-assistant tool system.get_datetime
anya-assistant tool system.list_processes '{\"maxResults\":10}'
```

### `code.write_file`

Инструмент создаёт или заменяет UTF-8 текстовый файл внутри workspace.
Уровень риска — `Dangerous`, поэтому CLI запрашивает подтверждение.

Аргументы:

```json
{
  "path": "notes/hello.txt",
  "content": "Привет",
  "overwrite": false
}
```

| Поле | Обязательное | Описание |
| --- | --- | --- |
| `path` | да | путь относительно workspace |
| `content` | да | содержимое файла, не более 1 000 000 символов |
| `overwrite` | нет | `true` — заменить существующий файл |

Создание файла:

```powershell
anya-assistant tool code.write_file '{\"path\":\"notes/hello.txt\",\"content\":\"Привет\"}'
```

Перезапись:

```powershell
anya-assistant tool code.write_file '{\"path\":\"notes/hello.txt\",\"content\":\"Новый текст\",\"overwrite\":true}'
```

Промежуточные папки создаются автоматически. После вызова подтвердите действие:

```text
Выполнить инструмент <code.write_file>?
Подтвердить действие? y - да, n - нет.
> y
```

### Экранирование JSON в PowerShell

PowerShell удаляет вложенные двойные кавычки при передаче аргументов нативному
exe. Поэтому JSON нужно передавать в одинарных кавычках с экранированием `\"`:

```powershell
anya-assistant tool code.write_file '{\"path\":\"test.txt\",\"content\":\"hello\"}'
```

Без экранирования инструмент получит `{path:test.txt,content:hello}` и вернёт:

```text
'p' is an invalid start of a property name. Expected a '"'.
```

Альтернатива — остановить разбор PowerShell через `--%`:

```powershell
anya-assistant --% tool code.write_file {"path":"test.txt","content":"hello"}
```

## Разрешения и подтверждения

- `Safe` и `Moderate` выполняются автоматически.
- `Dangerous` требует подтверждения `y/n`.
- `Critical` требует точного `yes`.
- Неизвестный уровень риска отклоняется.
- При `--non-interactive` или перенаправленном вводе опасные действия
  отклоняются. Передать `y` через pipe нельзя — нужен настоящий терминал.

`tool` не обходит `PermissionService`. Если действие отклонено, команда
возвращает код `1`.

## JSON-режим

Глобальная опция `--json` может стоять в любом месте до `--`:

```powershell
anya-assistant --json tools
anya-assistant --json status
anya-assistant --json tool system.get_datetime
```

В stdout выводится JSON-конверт:

```json
{
  "ok": true,
  "command": "tool",
  "exitCode": 0,
  "output": "...",
  "error": "",
  "data": {
    "tool": "system.get_datetime",
    "status": "Executed",
    "result": "...",
    "reason": null,
    "requiresExplicitConfirmation": false
  }
}
```

Логи и подтверждения выводятся только в stderr. Для машинной обработки
используйте `data`, а не текстовый `output`.

## Настройка Brain

Режим выбирается в конфигурации:

```json
{
  "Brain": {
    "Provider": "command-only"
  }
}
```

Доступные значения:

- `command-only` — без модели: открытие приложений, местное время и справка;
- `local` — Ollama: `Brain:Local:Model`, при необходимости
  `Brain:Local:Endpoint`;
- `cloud` — OpenAI-совместимый API: `Brain:Cloud:Model`,
  `Brain:Cloud:Endpoint`. Ключ читается из диспетчера учётных данных Windows или окружения.

В режиме `command-only` можно объединить до четырёх действий в одном запросе.
Например, `ask "Открой мне чаджбд и ещё калькулятор и покажи время"`.
Подойдут также «запусти», `open` и `launch`. Названия с союзом или запятой
заключайте в кавычки, например «Открой "Фото и видео" и блокнот».

«Чаджбд» и «чат гпт» означают установленное приложение ChatGPT.
Каждый запуск требует отдельного подтверждения. Отказ или ошибка
останавливают цепочку. В неинтерактивном режиме выполнение останавливается
на первом запросе подтверждения. Для справки напишите «помощь».

Создайте общие учётные данные Windows для `AnyaAssistant/api.openai.com`.
Для другого сервера подставьте его имя и нестандартный порт. Паролем служит
ключ. Ключ в JSON игнорируется. При наличии записи Windows она имеет приоритет.

Для истории задайте `ANYA_Session__Name`. Содержимое сессии сохраняется
открытым текстом в SQLite. Модель получает до восьми недавних пар сообщений.
Не используйте одну сессию для локальной и облачной модели, если переписку
нельзя отправлять провайдеру. Без имени сохраняется только аудит инструментов.

Ключи и остальные настройки можно задавать через переменные окружения с
префиксом `ANYA_`, например:

```powershell
$env:ANYA_Brain__Provider = "cloud"
$env:ANYA_Brain__Cloud__Model = "gpt-4o-mini"
$env:ANYA_Brain__Cloud__ApiKey = "..."
```

Приоритет: аргумент командной строки → переменная окружения → `appsettings.json`
→ значение по умолчанию. Секреты не выводятся командой `config`.

## Плагины

Внешние плагины лежат в `plugins/<id>/` и описываются файлом `plugin.json`.
CLI загружает их при старте, поэтому инструменты плагина видны в
`anya-assistant tools` и доступны команде `anya-assistant tool <имя>`.

```json
{
  "id": "sample.hello",
  "name": "Sample Hello Plugin",
  "version": "1.0.0",
  "assembly": "AnyaAssistant.Plugins.Sample.dll",
  "entryType": "AnyaAssistant.Plugins.Sample.SamplePlugin",
  "enabled": true
}
```

Каталог и включение плагинов задаются настройками:

```json
{
  "Plugins": {
    "Directory": "plugins",
    "Enabled": true
  }
}
```

Переменные окружения: `ANYA_Plugins__Directory`, `ANYA_Plugins__Enabled`.
Если `Plugins:Directory` не задан, используется `./plugins`, когда он
существует, иначе каталог `plugins` рядом с исполняемым файлом. Ошибки
манифеста или загрузки одного плагина пишутся в лог и не мешают остальным.
Подробнее — в [README.md](../README.md#плагины).

## Коды завершения

| Код | Значение |
| --- | --- |
| `0` | успех |
| `1` | ошибка выполнения, отказ или невыполненное действие |
| `2` | ошибка использования: неизвестная команда или неверные аргументы |
| `130` | отмена по `Ctrl+C` |

## Частые ошибки

**`The requested tool is not registered.`**

Проверьте точное имя через `anya-assistant tools`. Например, существует
`code.write_file`, а не `code.write_files`.

**JSON не разбирается в PowerShell**

Используйте `'{\"path\":\"file.txt\",\"content\":\"text\"}'` или `--%`.

**Файл создался не в том месте**

Запустите `anya-assistant workspace`. По умолчанию workspace — текущий каталог.
Задайте `Workspace:Root` или `ANYA_Workspace__Root`.

**Опасное действие отклонено**

Запустите команду в настоящем терминале без `--non-interactive` и
перенаправления ввода.
