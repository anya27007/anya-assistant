# Работа с CLI

[Собственные провайдеры](PROVIDERS.md) доступны через `/mode plugin.<id>` и `/search use plugin.<id>`.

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

### Данные и логи

Каталог данных по умолчанию — `%LOCALAPPDATA%\AnyaAssistant`. Порядок выбора:
`--data-dir`, `DataDirectory`/`ANYA_DataDirectory`, `ANYA_DATA`, устаревший
`ANYA_STUDIO_DATA`. Там лежат `anya-history.db` и журналы. Логи пишутся в
stderr и не смешиваются с JSON в stdout. `--log-level` принимает `trace`,
`debug`, `info`, `warn`, `error`, `critical`, `none` (по умолчанию
`information`); `-v` включает `debug`, `-q` — `error`.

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
`..`, символические ссылки и reparse points запрещены. Файлы с секретами
отклоняются по списку запретов: `.env`, `.env.*`, `*.pem`, `*.key`, `*.pfx`,
`*.p12`, `*.kdbx`, `*.jks`, каталоги `.ssh`, `.aws`, `.gnupg`, `.azure`,
`.config/gcloud`, ключи `id_rsa*`/`id_dsa*`/`id_ecdsa*`/`id_ed25519*`,
`credentials*`, `secrets*`, `.git-credentials`, `.npmrc`, `.pypirc`.
Обход пропускает `.git`, `bin`, `obj`, `node_modules`, `.vs`, `TestResults`.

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
Уровень риска — `Dangerous`, поэтому CLI показывает diff и запрашивает
подтверждение. Универсального undo нет: в Studio `/undo` отменяет только
последнюю запись `/write` в этом сеансе. Текст с NUL отклоняется; существующий
файл для предпросмотра diff должен быть не больше 128 КиБ; максимум содержимого
— 1 000 000 символов. Запись атомарная, перед выполнением проверяется, что файл
не изменился после подготовки diff.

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
| `overwrite` | нет | `true` — заменить существующий файл; иначе ошибка, если файл уже есть |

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
Создать <путь>?
<diff>
Подтвердить действие? y - да, n - нет.
> y
```

### `code.edit_file`

Инструмент заменяет точное текстовое вхождение `oldText` на `newText` в
UTF-8 файле workspace (до 1 МиБ). Уровень риска — `Dangerous`: показывается
diff и запрашивается подтверждение. Путь проходит тот же список запретов, что и
`code.write_file`. Универсального undo нет.

Аргументы:

```json
{
  "path": "notes/hello.txt",
  "oldText": "Привет",
  "newText": "Здравствуйте",
  "replaceAll": false
}
```

| Поле | Обязательное | Описание |
| --- | --- | --- |
| `path` | да | путь относительно workspace |
| `oldText` | да | непустой точный текст для замены |
| `newText` | да | текст замены |
| `replaceAll` | нет | `true` — заменить все вхождения |

Если совпадений нет, возвращается ошибка. Если вхождений несколько, без
`replaceAll=true` инструмент отказывается угадывать нужное. Перед записью
проверяется, что файл не изменился с момента подготовки diff.

### `code.delete_file`

Перемещает файл или каталог workspace в корзину ОС: Recycle Bin в Windows
или `~/.local/share/Trash` в Linux (с fallback на `XDG_DATA_HOME`). Уровень
риска — `Dangerous`, перед выполнением показывается путь и запрашивается
подтверждение. Корень workspace и пути вне workspace запрещены.

```json
{"path":"notes/old.txt"}
```

### `code.git_status`, `code.git_log`, `code.git_diff`

Безопасные (`Safe`) инструменты чтения Git CLI. Работают только если корень
workspace совпадает с корнем Git-репозитория; git запускается без shell, с
`GIT_TERMINAL_PROMPT=0` и таймаутом. Для `git_diff` можно указать `staged` и
`path` внутри workspace.

```json
{"count":10}
```

### `code.git_branch`, `code.git_commit`

Уровень риска — `Dangerous` с подтверждением. `git_branch` поддерживает
`action: list|create|switch` и `name`; имя ветки проверяется через
`git check-ref-format`. `git_commit` делает коммит уже подготовленных
изменений с сообщением `message`.

### `system.run_command`

Выполняет shell-команду в каталоге workspace: `cmd.exe /d /s /c` в Windows,
`/bin/sh -c` в Linux. Уровень риска — `Dangerous`, есть подтверждение,
таймаут (`timeoutSeconds`, 1–60) и ограничение вывода. Возвращает JSON с
`shell`, `success`, `exitCode`, `timedOut`, `truncated`, `stdout`, `stderr`.

```json
{"command":"dotnet --version","timeoutSeconds":30}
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

- `Safe` — локальное чтение и поиск без сети; выполняется автоматически.
- `Moderate` — сетевое чтение (`web.fetch`, `web.search`); выполняется
  автоматически. Исключения: `web.fetch` с непустой строкой запроса в URL
  требует подтверждения (параметры уходят внешнему узлу), а после чтения или
  поиска локальных файлов в этой сессии любой сетевой вызов повышается до
  `Dangerous` с предупреждением о возможной утечке.
- `Dangerous` — запись и правка файлов, запуск приложений, удаление,
  `web.find_site`, `web.open`; требует подтверждения `y/n`. Запись файлов
  остаётся `Dangerous`, пока нет универсального undo.
- `Critical` — действия администратора, реестр, службы; требует точного `yes`.
- Неизвестный уровень риска отклоняется.
- При `--non-interactive` или перенаправленном вводе опасные действия
  отклоняются. Передать `y` через pipe нельзя — нужен настоящий терминал.

`tool` не обходит `PermissionService`. Если действие отклонено, команда
возвращает код `1`. Аудит сохраняет время, инструмент и статус
(`Executed`/`Denied`/`Failed`) после выполнения или решения; для ожидающих
подтверждений запись ещё не создаётся.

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
- `cloud` — OpenAI-совместимый API: `Brain:Cloud:Provider`
  (`openai`, `openrouter` или `custom`), `Brain:Cloud:Model`,
  `Brain:Cloud:Endpoint`. Для `openrouter` адрес по умолчанию —
  `https://openrouter.ai/api/v1/chat/completions`, модель, например,
  `openai/gpt-4o-mini`. Ключ читается из диспетчера учётных данных Windows
  (`AnyaAssistant/<хост узла>`) или окружения.

Команда `cloud` настраивает профиль и ключ без правки JSON:

```powershell
anya-assistant cloud
anya-assistant cloud use openrouter openai/gpt-4o-mini
anya-assistant cloud set-key "<ключ OpenRouter>"
anya-assistant cloud use custom openai/gpt-4o-mini https://example.org/v1
anya-assistant cloud clear-key
```

Несекретные поля сохраняются в `cloud.json` в каталоге данных. Ключ
записывается в диспетчер учётных данных Windows и никогда не печатается в
выводе, логе или JSON-результате.

Провайдер веб-поиска выбирается явно командой `search`:

```powershell
anya-assistant search
anya-assistant search use google
anya-assistant search use searxng https://searx.example.com
```

Доступны Google (по умолчанию), `bing` (Bing RSS) и `searxng` (JSON API). Для `searxng` обязателен
абсолютный адрес; HTTP разрешён только для localhost или при
`WebSearch:AllowInsecureHttp=true`. Выбор хранится в `search.json` и
применяется со следующего запроса без перезапуска; явный `WebSearch:Provider`
в конфиге/окружении имеет приоритет. Тот же выбор доступен в чате:
`/search use google`, `/search use searxng <адрес>`, и в окне настроек Desktop.

В интерактивном чате (`chat` или `--studio`) настройки можно менять командами
`/config` без запуска отдельного exe:

```text
/config
/config cloud custom my-model https://my-server.example/v1
/config set Brain:Cloud:Provider openrouter
/config set Brain:Cloud:Model nvidia/nemotron-3-ultra-550b-a55b:free
/config set Brain:Cloud:Endpoint https://openrouter.ai/api/v1/chat/completions
/config search searxng https://searx.example.com
/config set Brain:Provider Cloud
```

`/config cloud <provider> <model> [endpoint]` сохраняет провайдера, модель и
endpoint в `cloud.json`. Ключ API задаётся прямо в чате командами
`/config set-key <ключ>`, `/cloud set-key <ключ>` или
`/config set Brain:Cloud:ApiKey <ключ>` и записывается в Windows Credential
Manager; в ответ, лог и историю SQLite ключ не попадает. Затем переключите
режим: `/mode Cloud`.

В режиме `command-only` можно объединить до четырёх действий в одном запросе.
Например, `ask "Открой мне чаджбд и ещё калькулятор и покажи время"`.
Подойдут также «запусти», `open` и `launch`. Названия с союзом или запятой
заключайте в кавычки, например «Открой "Фото и видео" и блокнот».

«Чаджбд» и «чат гпт» означают установленное приложение ChatGPT.
Каждый запуск требует отдельного подтверждения. Отказ или ошибка
останавливают цепочку. В неинтерактивном режиме выполнение останавливается
на первом запросе подтверждения. Для справки напишите «помощь».

Команды `cloud use` и `cloud set-key` создают или обновляют общие учётные
данные Windows для выбранного узла. Вручную их можно задать в диспетчере
учётных данных: имя `AnyaAssistant/api.openai.com` (или
`AnyaAssistant/openrouter.ai`, либо имя другого сервера с нестандартным
портом), произвольное имя пользователя и ключ в поле пароля. Ключ в JSON
игнорируется. При наличии записи Windows она имеет приоритет.

История по умолчанию выключена. Для именованной сессии задайте
`ANYA_Session__Name`; `ANYA_SAVE_HISTORY=1` (или `true`) разрешает сохранять и
сессию по умолчанию. Содержимое сессии сохраняется открытым текстом в SQLite.
Модель получает до восьми недавних пар сообщений. Не используйте одну сессию
для локальной и облачной модели, если переписку нельзя отправлять провайдеру.
Аудит инструментов ведётся всегда, независимо от истории, и не содержит
аргументов и результатов.

Ключи и остальные настройки можно задавать через переменные окружения с
префиксом `ANYA_`, например:

```powershell
$env:ANYA_Brain__Provider = "cloud"
$env:ANYA_Brain__Cloud__Provider = "openrouter"
$env:ANYA_Brain__Cloud__Model = "openai/gpt-4o-mini"
$env:ANYA_Brain__Cloud__ApiKey = "..."
```

Приоритет: аргумент командной строки → переменная окружения → `appsettings.json`
→ значение по умолчанию. Секреты не выводятся командой `config`.

## Плагины

[Штатные плагины](PLUGINS.md) загружаются из `plugins/bundled` рядом с приложением. `ANYA_Plugins__Enabled=false` отключает и штатные, и внешние плагины.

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
Первое успешное подключение создаёт `plugins.lock` с SHA-256 сборок; при
следующих запусках сборка без записи или с несовпадающим хэшем не загружается.
Недоверенные плагины получают риск не ниже `Dangerous`, а в подтверждении
показываются аргументы вызова. Доверенные id перечисляются в `Plugins:Trusted`
через запятую или `;` — только они сохраняют собственный уровень риска.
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
