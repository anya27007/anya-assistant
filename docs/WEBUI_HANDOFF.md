# Передача WebUI Ани для доработки

Этот документ — самодостаточная база для ChatGPT или другого разработчика,
который будет дорабатывать WebUI Desktop-приложения Аня Studio. Здесь описаны
границы файлов, протокол моста, доступные данные и инструменты, ограничения
безопасности и критерии готовности.

Машиночитаемая сводка контракта лежит рядом:
[`webui-contract.json`](webui-contract.json). Готовый текст для вставки в ChatGPT:
[`WEBUI_PROMPT.md`](WEBUI_PROMPT.md).

## Что это за приложение

Desktop — окно Photino.NET (WinExe, x64), которое открывает локальный HTML из
встроенных ресурсов сборки. Сеть для загрузки страницы не используется: нет
веб-сервера, портов и внешних CDN. HTML/JS/CSS общаются с C# только через
`window.external.sendMessage` / `window.external.receiveMessage` и строгий
JSON-протокол `ChatBridge`.

```
src/AnyaAssistant.Desktop/
  Program.cs              окно, запуск StudioSession и ChatBridge, --smoke-test
  EmbeddedUi.cs           отдача app://anya/* из ресурсов и проверка channel
  WebUI/
    index.html            разметка, CSP, SVG-спрайт
    styles.css            тёмная тема и адаптивность
    orb.js                анимация сферы
    app.js                клиент WebUI и мост
src/AnyaAssistant.UiBridge/
  ChatBridge.cs           приём сообщений, лимиты запросов, подтверждения, отправка событий
  Messages/
    BridgeMessage.cs      типизированные входящие сообщения
    OutgoingMessage.cs    сборка и очистка исходящих конвертов
  Validation/
    MessageValidator.cs   проверка JSON, channel, id, type, схем и лимитов
  Handlers/
    IBridgeHandler.cs     контракт обработчика сообщения
    BridgeHandlerDispatcher.cs  выбор обработчика и exclusive-режима
    BridgeHandlerContext.cs     контекст запроса (сессия, emit, confirm, cancel)
    StateHandler.cs / CloudHandler.cs / SearchHandler.cs / ModeHandler.cs / AskHandler.cs / VoiceHandler.cs / SpeakHandler.cs
  Microphone.cs           запись голоса
  Voice.cs                Vosk-распознавание
  Speaker.cs              синтез речи Windows
src/AnyaAssistant.Runtime/
  StudioSession.cs        тонкая оболочка над ChatSession
  SessionErrors.cs        преобразование ошибок в пользовательский текст
tests/AnyaAssistant.Studio.Tests/
  StudioTests.cs          тесты ChatBridge, профиля, записи, cloud и т.п.
```

## Что можно менять, а что трогать осторожно

Менять свободно:

- `src/AnyaAssistant.Desktop/WebUI/*` — разметка, стили, клиентский JS;
- при необходимости — `EmbeddedUi.cs`, если добавлен новый файл WebUI
  (новые файлы в `WebUI/` автоматически попадают в EmbeddedResource);
- новые тесты WebUI в `tests/AnyaAssistant.Studio.Tests`.

Не менять без отдельной задачи и обновления тестов/документации:

- `src/AnyaAssistant.UiBridge/` — контракт сообщений (`Messages/`),
  валидация и лимиты (`Validation/`), обработчики и имена событий
  (`Handlers/`), порядок обработки и подтверждения (`ChatBridge.cs`).
  Любое изменение сломает существующие клиенты и тесты
  `Bridge...` / `BridgeCloudMessage...`.
- `src/AnyaAssistant.Desktop/Program.cs` — запуск, безопасность Photino,
  `--smoke-test`.
- Ключи API и история: ключ никогда не возвращается из моста и не должен
  попадать в DOM/лог/историю. Ключ вводится только в поле password и уходит
  отдельным сообщением `cloud`.

## Транспорт

- Канал: случайная строка 64 hex-символа из `meta[name=channel]` и
  `CHANNEL_TOKEN` в `index.html`. Сообщение с другим `channel` отклоняется
  без ответа и без объяснений (пишется аудит отказа).
- Клиент → хост: `window.external.sendMessage(JSON.stringify(obj))`.
- Хост → клиент: `window.external.receiveMessage(rawJsonString)`, объект
  `{"id": number, "type": string, "data": any}`.
- Максимальный размер сообщения: **16384 символа и 16384 байта UTF-8**.
- JSON: объект, максимальная глубина **3**, дублирующихся свойств нет.
  Лишние поля запрещены — количество свойств проверяется точно.
- `id`: положительное целое, клиент назначает сам. Один `id` на один
  активный запрос. Максимум 8 одновременных запросов; все запросы кроме
  `state` выполняются эксклюзивно. При занятости мост отвечает
  `{"id": ..., "type": "error", "data": "Дождитесь завершения запроса."}`.
- Ошибки валидации не получают ответа, только `session.AuditRejection()`.
- Все строки, уходящие из моста, очищаются от управляющих символов
  (`UiText.Clean`: остаются только `\n` и `\t`).

### Входящие сообщения (клиент → хост)

| `type` | Обязательные поля (кроме channel, id, type) | Назначение |
| --- | --- | --- |
| `ready` | нет | Сообщить, что WebUI загрузился (завершает `--smoke-test`). Ответа нет. |
| `state` | нет | Получить полный снимок состояния. Разрешён параллельно другим запросам. |
| `ask` | `text`: непустая строка, ≤ 4096 | Отправить реплику в `ChatSession` (включая slash-команды). |
| `voice` | нет | Записать голос и распознать Vosk. События: `level`, затем `recognizing`. |
| `stop` | нет | Остановить активную запись для указанного `id`. Ответа может не быть. |
| `cancel` | нет | Отменить запрос с указанным `id`. |
| `decision` | `key`: строка GUID, `allow`: bool | Ответ на подтверждение действия. Ответа нет. |
| `selectVoice` | speaker | Выбрать kseniya, xenia, baya или windows. |
| `speak` | `text`: непустая строка, ≤ 600 | Синтезировать русскую речь; возвращает base64 PCM. |
| `cloud` | `provider` 1..32, `endpoint` 0..500, `model` 0..200, `key` 0..512 | Сохранить настройки облака и, если хватает данных, переключиться на Cloud. |
| `search` | `provider` 1..32 (`google`/`bing`/`searxng`), `endpoint` 0..500 | Сохранить провайдера веб-поиска в `search.json`; для `searxng` нужен адрес. |
| `mode` | `mode` 1..32 (`CommandOnly`/`Local`/`Cloud`) | Переключить режим мозга без перезапуска. |

Примеры:

```json
{"channel":"<64 hex>","id":1,"type":"state"}
{"channel":"<64 hex>","id":2,"type":"ask","text":"сколько времени"}
{"channel":"<64 hex>","id":3,"type":"decision","key":"8d1a...","allow":true}
{"channel":"<64 hex>","id":4,"type":"cloud","provider":"openrouter","endpoint":"https://openrouter.ai/api/v1/chat/completions","model":"openai/gpt-4o-mini","key":"sk-or-..."}
{"channel":"<64 hex>","id":5,"type":"search","provider":"searxng","endpoint":"https://searx.example.com"}
{"channel":"<64 hex>","id":6,"type":"mode","mode":"Cloud"}
```

### Исходящие события (хост → клиент)

Всегда имеет вид `{"id": <id запроса>, "type": <kind>, "data": <data>}`.

| `type` | `data` | Когда приходит |
| --- | --- | --- |
| `reply` | Зависит от запроса (см. ниже) | Успешное завершение запроса. Терминальное событие. |
| `error` | строка с русским текстом ошибки | Ошибка или отказ. Терминальное событие. |
| `confirm` | `{"key": "<guid>", "prompt": "текст"}` | Запрос подтверждения во время `ask`. Нужно ответить `decision` с тем же `id` и `key`. Ожидание до 4 минут, по таймауту считается отказом. |
| `delta` | строка-кусок ответа | Локальный streaming ответа во время `ask`. |
| `level` | число (уровень громкости) | Во время `voice`. |
| `recognizing` | `true` | Перед распознаванием во время `voice`. |

`reply.data` по типам запросов:

- `state`:

```json
{
  "mode": "CommandOnly | Local | Cloud",
  "user": {"name": "...", "preferences": "...", "chat": "Основной"},
  "chats": ["Основной", "Учёба"],
  "workspace": "C:\\...",
  "tools": ["code.edit_file", "system.get_datetime", "..."],
  "history": [{"question": "...", "answer": "..."}],
  "undoPath": "C:\\...\\file.txt" ,
  "voice": true,
  "model": "...",
  "cloud": {
    "provider": "openai | openrouter | custom",
    "endpoint": "https://...",
    "model": "...",
    "hasKey": true
  },
  "search": {
    "provider": "google | bing | searxng",
    "endpoint": "https://...",
    "allowInsecureHttp": false
  }
}
```

  `undoPath`, `cloud` и `search` могут быть `null`; `history` — до 8 последних
  пар сообщений; `tools` — отсортированные имена инструментов.

- `ask`: `{"text": "...", "actions": ["tool — Executed", "..."], "toolCalls": [{"toolName": "...", "status": "Executed|Denied|Failed|NotFound|PendingConfirmation", "detail": "..."}]}`.
  Поле `toolCalls` может отсутствовать или быть `null` для команд без вызовов.
  `actions` — готовые строки для краткого отображения, `toolCalls` — подробности.
- `cloud`: `{"text": "...", "cloud": { ... }}`. В `text` — результат сохранения
  или русская ошибка; ключ API в ответе не возвращается.
- `search`: `{"text": "...", "search": { "provider": "...", "endpoint": "...", "allowInsecureHttp": false }}`.
  В `text` — результат выбора провайдера или ошибка.
- `mode`: `{"text": "...", "mode": "CommandOnly|Local|Cloud", "model": "..."}`.
  В `text` — результат переключения или ошибка; `mode`/`model` — фактическое
  состояние после попытки (при ошибке остаётся прежний режим).
- `voice`: `{"text": "распознанная фраза"}`.
- `speak`: объект с полями speaker, rate (22050 или 24000 Гц) и audio (base64 PCM16 моно). Декодировать audio в
  `Int16Array` и проигрывать через Web Audio.
- `state`/`cloud`/`search`/`mode` не меняют `id` confirmation-ожиданий:
  подтверждение всегда привязано к `id` исходного `ask`.

## Возможности backend, которые доступны WebUI

### Slash-команды `ChatSession`

Отправляются как обычный `ask` с `text`:

- `/name <имя>` — имя пользователя (до 60 символов);
- `/memory <текст>` — предпочтения/память (до 500 символов);
- `/chat <название>` — перейти в чат (1..64 символа, без управляющих);
- `/forget` — сбросить имя и память, оставить чат;
- `/tools` — список имён инструментов;
- `/status` — `режим модель\nрабочая папка`;
- `/history` — последние пары `Вы: ... / Аня: ...`;
- `/undo` — отменить последнюю запись (может запросить `confirm`);
- `/help` — краткая справка по командам;
- `/cloud` — статус облака; `/cloud use <openai|openrouter|custom> <модель> [адрес]`;
  `/cloud clear-key`;
- `/search` — статус провайдера поиска; `/search use <google|bing|searxng> [адрес]`;
- `/mode` — статус режима; `/mode <CommandOnly|Local|Cloud>` — переключить
  CommandOnly / Local Ollama / Cloud API;
- `/agent <запрос>` — принудительно отправить запрос агенту;
- `/write <путь> <текст>` — записать файл в рабочей папке (запрос `confirm`);
- `/exit` — обрабатывается консолью, в WebUI не является командой выхода;
- неизвестная команда `/...` вернёт: `Неизвестная команда: /... Введите /help, чтобы увидеть список команд.`

Приветствия («привет», «здравствуй» и т.п.) обрабатываются без модели.
Локальный режим может отвечать потоково (`delta`). В облачном режиме
ответы приходят целиком в `reply`.

### Инструменты агента (имена из `ToolNames`)

| Имя | Назначение |
| --- | --- |
| `system.get_datetime` | Локальные дата и время |
| `system.get_system_info` | Сведения о системе |
| `system.get_environment` | Переменные окружения (секреты фильтруются) |
| `system.list_processes` | Список процессов |
| `system.open_app` | Открыть приложение из каталога (требует подтверждения) |
| `system.run_command` | Shell-команда в workspace: cmd.exe или /bin/sh (требует подтверждения) |
| `code.list_files` | Список файлов рабочей папки |
| `code.read_file` | Чтение файла (offset/limit) |
| `code.search_files` | Поиск внутри рабочей папки |
| `code.write_file` | Запись файла с diff-подтверждением и undo |
| `code.edit_file` | Точечная правка файла с diff-подтверждением |
| `code.delete_file` | Перемещение файла/папки workspace в корзину (требует подтверждения) |
| `code.git_status` | Ветка и краткий статус репозитория |
| `code.git_log` | Последние коммиты |
| `code.git_diff` | Diff рабочей копии или файла |
| `code.git_branch` | Список/создание/переключение веток (требует подтверждения) |
| `code.git_commit` | Коммит подготовленных изменений (требует подтверждения) |
| `web.search` | Поиск в интернете |
| `web.fetch` | Загрузка HTTPS-страницы |
| `web.find_site` | Поиск сайта и предложение открыть |
| `web.open` | Открыть публичный URL в браузере |

Плагины могут добавлять свои инструменты; точный список всегда в `state.tools`.
Не зашивайте имена инструментов в логику WebUI без необходимости: для
отображения статусов используйте `toolCalls`, а для кратких подписей —
`actions`.

### Подтверждения и безопасность

`ask` может прислать `confirm` с текстом операции (например, запуск
приложения, запись файла, сетевой запрос с query, `/undo`). UI обязан:

1. показать модальный диалог с полным текстом `data.prompt`;
2. отправить `{"channel", "id", "type":"decision", "key": data.key, "allow": true|false}`
   с тем же `id`, что у активного `ask`;
3. не отправлять новый `ask`, пока ожидается решение (или блокировать ввод);
4. при отмене/закрытии/таймауте отправлять `allow:false`.

`decision` не имеет ответного `reply`/`error`. После решения исходный `ask`
продолжает присылать `delta`/`reply`/`error`. Несколько подтверждений в
одном запросе возможны (например, поиск сайта → подтверждение поиска →
подтверждение открытия).

### Облако и профиль

- Поле `key` в `cloud` — только для ввода. Пустая строка означает «не менять
  сохранённый ключ»; ключ пишется в Windows Credential Manager, не в
  `cloud.json` и не в историю чата.
- `cloud` вызывается после сохранения `/name` и `/memory` в диалоге
  «Память, профиль и облако». При успешном наличии ключа и модели backend
  переключает чат в режим Cloud; ответ содержит текст и новый `cloud`.
- Если ключа нет, backend вернёт понятную ошибку в `reply.data.text`
  (не `error`), настройки при этом уже сохранены.
- Никогда не выводите `key` обратно в DOM, консоль или логи. Показывайте
  только `hasKey` («ключ сохранён/не задан»).
- Провайдеры: `openai` (по умолчанию `https://api.openai.com/v1/chat/completions`),
  `openrouter` (`https://openrouter.ai/api/v1/chat/completions`), `custom`
  (нужен явный HTTPS-адрес). Если адрес заканчивается на `/v1`, backend сам
  дописывает `/chat/completions`.

## Текущие ограничения WebUI

- CSP в `index.html`: `default-src 'none'; script-src app:; style-src app:; img-src app:; base-uri 'none'; form-action 'none'; object-src 'none'`.
  Нельзя подключать CDN, внешние шрифты, `<script>` с inline-кодом,
  inline-обработчики и `style=`; всё только из `app://anya/`.
- `EmbeddedUi.Open` отдаёт только явно перечисленные файлы: `index.html`,
  `styles.css`, `orb.js`, `app.js`. Новый файл нужно добавить в `WebUI/` и
  в таблицу MIME в `EmbeddedUi.cs`. Ресурсы в csproj подхватываются маской
  `WebUI\*`.
- Нельзя использовать `eval`, `new Function`, `innerHTML`/`outerHTML`/
  `insertAdjacentHTML` с пользовательским текстом, `fetch`/XHR/WebSocket,
  внешние ссылки и формы с реальной отправкой. Для текста ответов и путей
  используйте `textContent` / `createElement`.
- Окно Photino: 1100×790, DevTools отключены, контекстное меню отключено,
  разрешения браузера отключены.
- Сейчас WebUI умеет: голосовой ввод через Vosk, озвучку через Windows,
  потоковые `delta`, профиль/память/облачный диалог, чаты, историю,
  `/undo`, `/write`, простые системные команды и показ `actions` строкой.
  Он **не** умеет (кандидаты на доработку): красивый рендер markdown без
  небезопасного HTML, карточки `toolCalls` с деталями и статусами, автодополнение
  slash-команд, богатый экран ошибок/ожидания подтверждения, поиск и
  пагинацию истории, доступность с клавиатуры/скринридеров, отображение
  результата `speak` с ограничением одновременного звука, тесты JS.

## Рекомендуемые задачи для ChatGPT (по приоритету)

1. **Карточки инструментов.** Использовать `reply.toolCalls` (если есть) для
   аккуратного списка: человекочитаемый статус, имя инструмента, деталь в
   сворачиваемом блоке, ограничение длины детали, без `innerHTML`.
   Сохранить совместимость с `actions`, когда `toolCalls` отсутствует.
2. **Безопасный markdown.** Мини-рендерер (жирный, курсив, списки, код,
   ссылки только как текст) на DOM-узлах через `textContent`; ссылки не
   должны открывать внешние URL без подтверждения. Не подключать библиотеки
   с CDN и не использовать `innerHTML`.
3. **Обработка подтверждений.** Явный экран ожидания подтверждения, блокировка
   ввода, отображение полного `prompt`, корректный `allow:false` при
   закрытии/Esc/отмене, повторная привязка `decision` к нужному `id`.
4. **Ошибки и состояния.** Различать `error`, отмену `AbortError`, таймаут
   подтверждения, занятость моста «Дождитесь завершения запроса.», ошибки
   облачного ключа; понятные русские сообщения, `aria-live`.
5. **Облачный диалог.** Валидация полей, подсказки для OpenRouter
   (`openai/gpt-4o-mini`, `https://openrouter.ai/api/v1/chat/completions`),
   показ `hasKey`, никогда не показывать сохранённый ключ; после сохранения
   обновлять `state` и статус режима/модели.
6. **Команды и навигация.** Автодополнение slash-команд по списку из раздела
   выше, подсказки в пустом чате, клавиатурная навигация по истории/меню,
   фокус-ловушка в dialog, закрытие по Esc.
7. **Голос и звук.** Индикация записи/остановки, защита от двойного запуска,
   отмена `voice` через `cancel`, ограничение очереди `speak`,
   освобождениеAudioContext, корректное поведение `reduced-motion`.
8. **Тесты и проверка.** Юнит-тесты JS, если выбранный инструмент позволяет,
   или хотя бы ручной чек-лист; проверить `dotnet build`, `dotnet test`,
   `reuse lint`, `Desktop --smoke-test`.

## Команды разработки

Запускать последовательно (не параллелить build и test: тесты блокируют DLL):

```powershell
dotnet build AnyaAssistant.slnx --no-incremental
dotnet test AnyaAssistant.slnx --no-build
dotnet run --project src/AnyaAssistant.Desktop -- --smoke-test
reuse lint
```

В проекте включены `TreatWarningsAsErrors` и анализаторы: сборка должна быть
с 0 ошибок и 0 предупреждений. Файлы — UTF-8 без BOM, LF. Заголовок SPDX в
новых файлах кода ставить не обязательно (REUSE покрывает `**`), но если
ставить — строку идентификатора SPDX с лицензией GPL-3.0-or-later. Изменение C#-кода
требует `reuse lint`. Документацию и JSON можно писать без SPDX.

## Критерии готовности задачи

- Изменены только разрешённые файлы (или явно обосновано изменение C#).
- Протокол моста не изменён без обновления `ChatBridge.cs`, тестов и
  `webui-contract.json`.
- Нет `eval`, `innerHTML` с пользовательскими данными, сетевых запросов,
  inline-скриптов/стилей; CSP не ослаблен.
- Клавиатура и Esc работают; диалоги возвращают фокус; ошибки видимы.
- `dotnet build AnyaAssistant.slnx --no-incremental` — 0 ошибок/предупреждений.
- `dotnet test AnyaAssistant.slnx --no-build` — все тесты зелёные.
- `reuse lint` — без ошибок.
- Ручной smoke в Desktop: `/help`, обычный вопрос, подтверждение действия,
  запись `/write` + `/undo`, облачный диалог (без показа ключа), голос.
