# Аня Studio

Ветка feature/anya-local-studio объединяет консоль, локальный сайт и Desktop
на базе GPT-OSS 20B через Ollama. Начните с [руководства Studio](docs/STUDIO.md).
Встроенные команды работают без модели. История Studio сохраняется локально.
Для этой ветки актуально описание Studio. Старый отчёт REVIEW.md относится к предыдущей версии.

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

## Что доступно

| Компонент | Возможности |
| --- | --- |
| CLI | Команды, чат, вывод JSON, внешние плагины, настройка модели и рабочей области |
| Desktop | Общий интерфейс Studio в окне Photino |
| System | Поиск и запуск приложений, сведения о ПК, процессах, окружении и времени |
| Code | Список, поиск, чтение и запись файлов в рабочей области |
| Web | Чтение публичных HTTPS-страниц и поиск через настроенный SearXNG |

## Данные и разрешения

При запуске CLI текущий каталог считается рабочей областью, если не задан
`Workspace:Root`. Выбирайте отдельный проект. Обход пропускает reparse points,
глубина ограничена 64 уровнями. В Windows операции удерживают каталоги, а при
чтении проверяется путь открытого файла. Это не полноценная изоляция процесса.

- Safe и Moderate выполняются автоматически. К Moderate относятся сетевые
  запросы `web.fetch` и `web.search`. Адрес или поисковая строка передаются
  внешнему сервису. Отменить передачу после отправки нельзя.
- Dangerous требует подтверждения. Это запись файла и запуск программы.
  Перед запуском повторно проверяются размер, время изменения и SHA-256
  выбранного файла. Для ярлыка проверяется сам файл .lnk.
- Critical требует явного разрешения. Desktop отклоняет такие запросы.
  Срок подтверждения составляет 5 минут, одновременно хранится до 128 запросов.
  Просроченные записи удаляются при выдаче и проверке подтверждений.

В классической CLI история по умолчанию выключена. Чтобы продолжить диалог между запусками,
задайте `$env:ANYA_Session__Name = "project-a"`. SQLite хранит текст без шифрования.
Модель получает до восьми предыдущих пар сообщений из выбранной сессии.
Используйте разные имена для локальных и облачных диалогов. Аудит сохраняет
время, имя инструмента и статус без его аргументов и результата.
База `anya-history.db` находится в `%LOCALAPPDATA%\AnyaAssistant` по умолчанию.
В CLI путь можно изменить через `--data-dir`.

Для облака создайте общие учётные данные в диспетчере учётных данных Windows.
Укажите адрес `AnyaAssistant/api.openai.com` для стандартного сервера,
произвольное имя пользователя и ключ в поле пароля. Для другого сервера
используйте его имя с нестандартным портом после `AnyaAssistant/`.
Ключ из JSON не читается. Резервный источник — переменная окружения
`ANYA_Brain__Cloud__ApiKey`. На время работы клиента ключ присутствует в памяти.

## В планах

Git и встроенный терминал остаются задачами следующих версий. Документы DOCX
описывают целевую архитектуру. Фактические компоненты перечислены в Markdown.

## Документация

- [docs/CLI_USAGE.md](docs/CLI_USAGE.md) — как запускать CLI, настраивать workspace и вызывать инструменты
- [docs/PROJECT_STRUCTURE.md](docs/PROJECT_STRUCTURE.md) — структура решения: что за проект и что класть в каждую папку
- [docs/anya-assistant_Technical_Specification_v0_5.docx](docs/anya-assistant_Technical_Specification_v0_5.docx) — техническое задание
- [docs/anya-assistant_SQLite_Data_Model_v0.4.docx](docs/anya-assistant_SQLite_Data_Model_v0.4.docx) — модель данных SQLite
- [docs/anya-assistant_UML_Models_v0.4.docx](docs/anya-assistant_UML_Models_v0.4.docx) — архитектура и UML-модели
- [CONTRIBUTING.md](CONTRIBUTING.md) — требования к коду и порядок работы

## Плагины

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

Точка входа реализует `IAnyaPlugin` и возвращает инструменты `ITool`:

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
логируются, но не мешают загрузить остальные плагины. Сборка
`AnyaAssistant.Abstractions` общая для хоста и плагинов, поэтому их `ITool`
совместимы.

Плагин выполняется с правами текущего пользователя Windows. Песочницы нет,
поэтому подключать стоит только доверенный код.

## Лицензия

Приложение и все проекты, кроме SDK, распространяются под
[GPL-3.0-or-later](LICENSES/GPL-3.0-or-later.txt).
`AnyaAssistant.Abstractions` — SDK для авторов плагинов — под
[LGPL-3.0-or-later](LICENSES/LGPL-3.0-or-later.txt), чтобы плагины могли иметь
любую лицензию.
