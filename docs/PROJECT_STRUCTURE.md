# Структура решения

В корне находится AnyaAssistant.slnx. Все проекты собираются для .NET 10.

| Проект в src/AnyaAssistant.* | Где искать реализацию |
| --- | --- |
| Abstractions | Interfaces, Models и Tools содержат контракты, имена инструментов и проверку аргументов |
| Application | Agent/AgentService управляет циклом и подтверждениями. Permissions, Workspaces, Tools и Plugins отвечают за разрешения, область проекта, реестр и загрузку DLL |
| Brains | CommandOnly разбирает локальные команды, Local и Cloud используют Shared/BrainProtocol |
| Platform | Applications собирает каталог Windows, включая ярлыки, реестр и системные приложения |
| Infrastructure | Persistence/ConversationStore хранит сообщения и аудит в SQLite через EF Core. Security/WindowsSecretStore читает общие учётные данные Windows |
| Plugins.System | Tools содержит запуск приложения с подтверждением и инструменты чтения системных данных |
| Plugins.Code | Tools содержит файловые операции и DirectoryLease для Windows |
| Plugins.Web | Tools содержит HTTPS-клиент, проверку адресов и адаптер SearXNG |
| Cli | Hosting/ServiceRegistration собирает зависимости, Input разбирает аргументы, Commands выполняет команды, Ui/ChatWindow реализует чат |
| UiBridge | ChatBridge принимает JSON-сообщения ask и decision, отправляет reply и confirm |
| Studio | StudioSession, консоль, Kestrel, Vosk и общий WebUI. См. [STUDIO.md](STUDIO.md) |
| Desktop | Program запускает Photino с локальным сервером Studio |

## Хранение

Таблица Entries содержит идентификатор записи, время UTC, имя сессии и либо
пару Question/Answer, либо Tool/Status. Для истории сохраняется до 4096 символов
каждого сообщения. Смена имени сессии не удаляет предыдущие строки.
Файл базы создаётся при первом обращении к истории или аудиту.

## Тесты и примеры

Пять проектов MSTest в tests проверяют ядро, обработчики команд, модели
и инструменты. В Cli.Tests/IntegrationTests.cs находятся проверки на границах
компонентов. Пример плагина с манифестом расположен в samples/AnyaAssistant.Plugins.Sample.
Инструкции по запуску приведены в [CLI_USAGE.md](CLI_USAGE.md).
