# Аня Studio

Ветка integration/anya-unified объединяет CLI и Web UI в окне Photino.
Оба интерфейса используют общие сервисы Application. По умолчанию работает
CommandOnly. [Руководство Studio](docs/STUDIO.md) описывает запуск, голосовой
ввод и подключение резервной модели.

## Классическая CLI и базовые компоненты

Установите .NET 10 SDK. Для окна Photino требуется WebView2.

```powershell
dotnet build AnyaAssistant.slnx -c Release
dotnet test AnyaAssistant.slnx -c Release --no-build
dotnet run --project src/AnyaAssistant.Cli -- ask "Открой мне чаджбд и ещё калькулятор"
dotnet run --project src/AnyaAssistant.Desktop
```

Для чата в терминале запустите CLI без аргументов. «Чаджбд» означает установленное
приложение ChatGPT. Каждый запуск нужно разрешить отдельно.

В Desktop откройте **Настройки → Голос**, выберите микрофон и голос Windows
или Piper. Кнопка «Прослушать пример» позволяет проверить звучание до сохранения.
Для локального распознавания речи запустите
`dotnet run --project src/AnyaAssistant.Desktop -p:DownloadVoiceModel=true`.
Установка дополнительных моделей описана в [руководстве Studio](docs/STUDIO.md#голос).

## Что доступно

| Компонент | Возможности |
| --- | --- |
| CLI | Команды, чат, вывод JSON, внешние плагины, настройка модели и рабочей области |
| Desktop | Общий интерфейс Studio в окне Photino |
| System | Поиск и запуск приложений, сведения о ПК, процессах, окружении и времени |
| Code | Список, поиск, чтение, запись и правка файлов в рабочей области |
| Web | Чтение HTTPS-страниц, поиск (Google, SearXNG или Bing RSS) и открытие сайтов с подтверждением |

## Данные и разрешения

При запуске CLI текущий каталог считается рабочей областью, если не задан
`Workspace:Root`. Выбирайте отдельный проект. Обход пропускает reparse points,
глубина ограничена 64 уровнями. В Windows операции удерживают каталоги, а при
чтении проверяется путь открытого файла. Это не полноценная изоляция процесса.

- `Safe` — локальное чтение и поиск без сети: файлы в рабочей области,
  системные сведения, процессы, время и переменные окружения из белого списка,
  а также чтение Git (`code.git_status`, `code.git_log`, `code.git_diff`).
  Выполняется автоматически. Файлы с секретами отклоняются по списку запретов:
  `.env`, `.env.*`, `*.pem`, `*.key`, `*.pfx`, `*.p12`, `*.kdbx`, `*.jks`,
  каталоги `.ssh`, `.aws`, `.gnupg`, `.azure`, `.config/gcloud`, ключи
  `id_rsa*`/`id_dsa*`/`id_ecdsa*`/`id_ed25519*`, `credentials*`, `secrets*`,
  `.git-credentials`, `.npmrc`, `.pypirc`.
- `Moderate` — только чтение из сети (`web.fetch` и `web.search`). Выполняется
  автоматически. Если в этой же сессии уже читались или искались локальные
  файлы, сетевой вызов повышается до `Dangerous` с предупреждением о возможной
  утечке. `web.fetch` с непустой строкой запроса в URL тоже требует
  подтверждения: параметры уходят на внешний узел. Отменить отправку запроса
  или адреса после отправки нельзя.
- `Dangerous` требует подтверждения. Это запись, правка и удаление файлов
  (`code.write_file`, `code.edit_file`, `code.delete_file`), запуск программы
  и shell-команд (`system.run_command`), изменение веток и коммиты Git
  (`code.git_branch`, `code.git_commit`), `web.find_site`, `web.open`,
  а также сетевые вызовы после чтения локальных файлов. Для записи и правки показывается diff и проверяется, что файл не
  изменился с момента подготовки; `code.write_file` остаётся `Dangerous`, пока
  нет универсального undo. Перед запуском повторно проверяются размер, время
  изменения и SHA-256 выбранного файла; для ярлыка проверяется сам файл `.lnk`.
  Для приложений Магазина проверяется AUMID вместо файла.
- `Critical` требует явного разрешения (`yes`). Это действия с правами
  администратора, реестром и службами; Desktop отклоняет такие запросы.
  Срок подтверждения составляет 5 минут, одновременно хранится до 128 запросов.
  Просроченные записи удаляются при выдаче и проверке подтверждений.

История по умолчанию выключена. Studio хранит чат «Основной» в памяти, а в
SQLite пишет только именованные чаты и при `ANYA_SAVE_HISTORY=1` (или `true`).
В классической CLI сессию задаёт `$env:ANYA_Session__Name = "project-a"`;
`ANYA_SAVE_HISTORY=1` разрешает сохранять и сессию по умолчанию. SQLite хранит
текст без шифрования. Модель получает до восьми предыдущих пар сообщений из
выбранной сессии. Используйте разные имена для локальных и облачных диалогов.
Аудит пишется на этапе выполнения или решения (`Executed`, `Denied`, `Failed`),
для ожидающих подтверждений записи ещё нет; сохраняются время, имя инструмента
и статус без аргументов и результата. Каталог данных по умолчанию —
`%LOCALAPPDATA%\AnyaAssistant`; его можно задать через `--data-dir`,
`DataDirectory`/`ANYA_DataDirectory`, `ANYA_DATA` (старый алиас
`ANYA_STUDIO_DATA` поддерживается). CLI принимает
`--log-level trace|debug|info|warn|error|critical|none` (по умолчанию
`information`), `-v` = `debug`, `-q` = `error`; логи идут в stderr.

Для облака поддерживаются готовые профили OpenAI и OpenRouter
(`Brain:Cloud:Provider` = `openai`, `openrouter` или `custom`). В Desktop
откройте «Память, профиль и облако», выберите провайдера, модель, адрес и
введите ключ API — он сохранится в диспетчере учётных данных Windows под
именем `AnyaAssistant/<хост узла>` (для OpenRouter —
`AnyaAssistant/openrouter.ai`), а несекретные настройки — в `cloud.json`.
В CLI используйте `anya-assistant cloud use openrouter openai/gpt-4o-mini` и
`anya-assistant cloud set-key <ключ>`; статус покажет `anya-assistant cloud`.
В интерактивном чате то же можно задать без отдельного exe: `/config cloud
openrouter <модель> [endpoint]`, `/config set Brain:Cloud:Model <модель>`,
`/config set Brain:Cloud:Endpoint <url>`, `/config set-key <ключ>`, `/mode Cloud`.
Ключ API также можно задать через Desktop, `ANYA_Brain__Cloud__ApiKey` или
`cloud set-key`; через чат он не выводится в ответ и не пишется в историю.
Для OpenRouter адрес по умолчанию —
`https://openrouter.ai/api/v1/chat/completions`. Для стандартного OpenAI —
`https://api.openai.com/v1/chat/completions`. Ключ из JSON не читается.
Резервный источник — переменная окружения `ANYA_Brain__Cloud__ApiKey`.
На время работы клиента ключ присутствует в памяти.

По умолчанию используется Google. Также доступны `bing` (Bing RSS) или `searxng`.
В CLI: `anya-assistant search`, `anya-assistant search use google`,
`anya-assistant search use searxng https://searx.example.com`. В чате:
`/search`, `/search use google`, `/search use searxng <адрес>`. В Desktop —
в окне настроек. Выбор хранится в `search.json` и применяется без
перезапуска; конфиг `WebSearch:Provider` / `WebSearch:Endpoint` /
`WebSearch:AllowInsecureHttp` по-прежнему может задать провайдера явно.

Режим работы (`CommandOnly`, `Local` Ollama, `Cloud` API) переключается без
перезапуска: в WebUI выпадающим списком в шапке, командой чата
`/mode <CommandOnly|Local|Cloud>` или сообщением моста `mode`. Для `Local`
нужен `Brain:Local:Model` (и при необходимости `Brain:Local:Endpoint`), для
`Cloud` — настроенный профиль и ключ API.

## Соответствие ТЗ

Документы DOCX описывают целевую архитектуру, фактические компоненты
перечислены в Markdown.

Реализовано: CLI и Studio, общие сервисы Application, Photino Web UI с
проверяемым JSON-мостом, плагины с `plugins.lock` и списком доверенных,
инструменты System (`run_command` через cmd.exe в Windows и /bin/sh в Linux),
Code (`list_files`, `read_file`, `search_files`, `write_file`, `edit_file`,
`delete_file` в корзину ОС, `git_status`, `git_log`, `git_diff`,
`git_branch`, `git_commit`), Web (`web.search`, `web.fetch`, `web.find_site`,
`web.open`), платформенные адаптеры Files/Process/Terminal для Windows и Linux,
локальная и облачная модели (OpenAI-совместимые API, профили OpenAI и
OpenRouter), настройка ключа из Desktop/CLI, профили и аудит.

В планах: команды сборки/тестов и контрольные точки в Code (универсальный
undo/diff-откат), инструменты с правами администратора, реестром и службами
(уровень Critical), полная схема данных из ТЗ, индексация AppX и наблюдатель
установки.

## Документация

- [Анализ архитектуры](docs/ANALYSIS.md)
- [Собственные провайдеры поиска и нейросетей](docs/PROVIDERS.md)
- [docs/CLI_USAGE.md](docs/CLI_USAGE.md) — как запускать CLI, настраивать workspace и вызывать инструменты
- [docs/PROJECT_STRUCTURE.md](docs/PROJECT_STRUCTURE.md) — структура решения: что за проект и что класть в каждую папку
- [docs/SPECIFICATION.md](docs/SPECIFICATION.md) — техническое задание
- [docs/DATA_MODEL.md](docs/DATA_MODEL.md) — модель данных SQLite
- [docs/UML.md](docs/UML.md) — архитектура и UML-модели
- [CONTRIBUTING.md](CONTRIBUTING.md) — требования к коду и порядок работы

## Плагины

Штатные Code, System и Web поставляются как плагины API v1 в `plugins/bundled`. [Сборка, установка и отключение](docs/PLUGINS.md).

### Пользовательские расширения

Плагин — отдельная сборка с манифестом `plugin.json`, которая лежит в
`plugins/<id>/` и загружается в собственный `AssemblyLoadContext`. Проект
плагина может ссылаться только на `AnyaAssistant.Abstractions`.

Структура каталога:

```text
plugins/
  sample.hello/
    plugin.json
    AnyaAssistant.Plugins.Sample.dll
```

Пример манифеста:

```json
{
  "apiVersion": 1,
  "id": "sample.hello",
  "name": "Sample Hello Plugin",
  "version": "1.0.0",
  "description": "Пример внешнего плагина.",
  "assembly": "AnyaAssistant.Plugins.Sample.dll",
  "entryType": "AnyaAssistant.Plugins.Sample.SamplePlugin",
  "enabled": true
}
```

Поля:

| Поле | Обязательно | Назначение |
| --- | --- | --- |
| `id` | да | Уникальный идентификатор: латиница, цифры, `.`, `_`, `-` |
| `name` | да | Отображаемое имя |
| `apiVersion` | нет | Поддерживается 1, при отсутствии поля используется 1 |
| `version` | да | Версия плагина |
| `assembly` | да | Относительный путь к `.dll` внутри каталога плагина |
| `entryType` | да | Полное имя типа, реализующего `IAnyaPlugin` |
| `description` | нет | Описание для человека |
| `enabled` | нет | `false` пропускает плагин без загрузки, по умолчанию `true` |

Точка входа для всех плагинов реализует `IAnyaPlugin` и возвращает инструменты `ITool`:

```csharp
public sealed class SamplePlugin : IAnyaPlugin
{
    public IReadOnlyCollection<ITool> CreateTools() => [new HelloTool()];
}
```

Готовый пример — в
[samples/AnyaAssistant.Plugins.Sample](samples/AnyaAssistant.Plugins.Sample).
Соберите его, скопируйте DLL и `plugin.json` в `plugins/sample.hello/` и
запустите `anya-assistant tools`: в списке появится `sample.hello`.

Каталог и включение плагинов настраиваются в `appsettings.json`, переменными
окружения `ANYA_Plugins__Directory` / `ANYA_Plugins__Enabled` или через
`--config`:

```json
{
  "Plugins": {
    "Directory": "plugins",
    "Enabled": true
  }
}
```

По умолчанию используется `./plugins`, если он существует, иначе каталог
`plugins` рядом с исполняемым файлом. Ошибки манифеста или загрузки сборки
логируются, но не мешают загрузить остальные плагины. Первое успешное
подключение создаёт `plugins.lock` с SHA-256 каждой сборки; при следующих
запусках сборка без записи или с несовпадающим хэшем отклоняется — обновляйте
плагин и `plugins.lock` осознанно. Недоверенные плагины получают уровень риска
не ниже `Dangerous`, а в подтверждении показываются аргументы вызова. Список
доверенных id (через запятую или `;`) задаётся настройкой `Plugins:Trusted`;
только их инструменты сохраняют собственный уровень риска. Сборка
`AnyaAssistant.Abstractions` общая для хоста и плагинов, поэтому их `ITool`
совместимы.

Плагин выполняется с правами текущего пользователя Windows. Песочницы нет,
поэтому подключать стоит только доверенный код.

## Лицензия

Приложение и все проекты, кроме SDK, распространяются под
[GPL-3.0-or-later](LICENSES/GPL-3.0-or-later.txt).
`AnyaAssistant.Abstractions` — SDK для авторов плагинов — под
[LGPL-3.0-or-later](LICENSES/LGPL-3.0-or-later.txt), чтобы плагины могли иметь
любую лицензию. Сторонние пакеты и их лицензии перечислены в
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
