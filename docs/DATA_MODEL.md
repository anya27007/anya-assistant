# Данные и хранение

Каталог по умолчанию — `%LOCALAPPDATA%\AnyaAssistant`. Для изолированного запуска задайте `ANYA_DATA`. Модель отражает [ConversationStore](../src/AnyaAssistant.Infrastructure/Persistence/ConversationStore.cs).

## SQLite

Файл `anya-history.db`, версия схемы 1 в `PRAGMA user_version`. Миграция создаёт единственную таблицу приложения в транзакции. Более новую версию приложение отклоняет.

```sql
CREATE TABLE IF NOT EXISTS "Entries" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_Entries" PRIMARY KEY AUTOINCREMENT,
    "At" TEXT NOT NULL,
    "Session" TEXT NULL,
    "Tool" TEXT NULL,
    "Status" TEXT NULL,
    "Question" TEXT NOT NULL,
    "Answer" TEXT NOT NULL
);
```

| Вид записи | Условие | Содержимое |
| --- | --- | --- |
| Диалог | Tool IS NULL | Вопрос и ответ до 4096 символов каждый |
| Аудит | Tool IS NOT NULL | Имя инструмента и статус, без аргументов и результата |

At хранит время UTC. Session — имя чата, отдельной таблицы сессий и внешнего ключа нет. Разделение видов записей обеспечивает код. Recent выбирает восемь последних пар по Id и возвращает их в хронологическом порядке. ChatNames показывает до 50 имён по последней записи диалога. DeleteSession исключает строки аудита.

## Жизненный цикл

FileChatSessionStorage выбирает ConversationStore для постоянной истории или MemoryConversationStore для временной. Второй делегирует аудит в SQLite. Поэтому наличие файла БД само по себе не означает сохранения переписки.

| Хранилище | Данные |
| --- | --- |
| profile.json | Профиль пользователя и выбранный чат |
| cloud.json | Провайдер, адрес и модель Cloud. Ключ хранится через Windows Credential Manager или передаётся через окружение |
| search.json | Provider, Endpoint и AllowInsecureHttp. У DLL сохраняется идентификатор plugin.ID |
| plugins/bundled/пакет/plugin.json | Манифест API v1 с перечнем зависимостей пакета |
| plugins/bundled/plugins.lock | SHA-256 штатных DLL и объявленных зависимостей, формируется при сборке |
| plugins/ID/plugin.json | Версия API, идентификатор, версия пакета, имя сборки, тип точки входа, признак включения |
| plugins/plugins.lock | Контрольные суммы DLL и объявленных зависимостей. Хранится в каталоге плагинов |

Изменение DDL требует новой миграции и теста открытия старой базы. При росте истории стоит измерить запросы по Session и Tool перед добавлением индекса.
