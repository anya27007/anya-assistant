# WebUI Studio и контракт моста

Здесь описаны структура встроенного WebUI, протокол `ChatBridge`, доступные
данные и инструменты, ограничения безопасности и критерии готовности.
Машиночитаемая сводка лежит рядом: [`webui-contract.json`](webui-contract.json).

## Как устроен Desktop

Desktop — окно Photino.NET (WinExe, x64), которое открывает локальный HTML из
встроенных ресурсов сборки. Сеть для загрузки страницы не используется: нет
веб-сервера, портов и внешних CDN. HTML/JS/CSS общаются с C# только через
`window.external.sendMessage` / `window.external.receiveMessage` и строгий
JSON-протокол `ChatBridge`.

```
src/AnyaAssistant.Desktop/
  Program.cs              окно Photino, режим --smoke-test, запуск ChatBridge
  EmbeddedUi.cs           отдача app://anya/* из ресурсов, CSP и channel
  GlobalHotkeys.cs        глобальные горячие клавиши Windows
  TrayIcon.cs             значок в трее, настройки окна и desktopAction
  WebUI/
    index.html            разметка, CSP, SVG-иконки
    app.js                точка входа и карта действий
    core/                 dom.js, bridge.js, session.js
    components/           markdown.js, arguments.js, search-settings.js,
                          tool-runner.js, orb.js, messages.js
    features/             voice.js, chat.js, history.js, commands.js,
                          shortcuts.js, voice-settings.js, tools.js, settings.js
    styles/               base.css, chat.css, voice.css, settings.css,
                          commands.css, responsive.css
    assets/               fonts/*.woff2, icons/*.svg
src/AnyaAssistant.UiBridge/
  ChatBridge.cs           приём сообщений, лимиты, отмена, подтверждения
  Desktop/                DesktopPreferences.cs, Shortcut.cs
  Messages/               BridgeMessage.cs и сообщения по группам
  Validation/             MessageValidator.cs
  Handlers/               обработчики и BridgeHandlerDispatcher
  Speech/                 Voice.cs, Speaker.cs, Microphone.cs, VoiceCatalog.cs,
                          VoiceSettings.cs, WindowsSpeech.cs
```

`EmbeddedUi` отдаёт только пути `app://anya/*` без `..` и `\`. Поддерживаются
только `index.html`, `.css`, `.js` и `.svg`; остальные запросы получают пустой
поток. Для `index.html` подменяются `CHANNEL_TOKEN` (64 hex-символа),
относительные ссылки `"./` на `"app://anya/`, а CSP ослабляется до `app:` и
`font-src data:`. Шрифты Manrope из `styles/base.css` встраиваются в CSS как
`data:font/woff2;base64,...`, поэтому пути `../assets/fonts/...` в `base.css`
должны сохраняться дословно.

CSP в исходном `index.html`:

```
default-src 'none'; script-src 'self' app:; style-src 'self' app:;
img-src 'self' app:; font-src 'self' app:; base-uri 'none';
form-action 'none'; object-src 'none'
```

Встроенные скрипты и стили не используются. Photino запускается без DevTools,
контекстного меню и разрешений браузера. В `--smoke-test` окно закрывается
после сообщения `ready`, трей не создаётся; при ошибке запуска пишется
`desktop-error.log` и показывается MessageBox.

## Загрузка WebUI

Порядок `<script defer>` в `index.html` важен: модули регистрируют части
`window.Anya` до запуска `app.js`.

1. `core/dom.js` — `$`, `element`, `asset`, `picture`, `action`, `dialog`,
   `notify`, `copy`. `asset` вычисляет путь относительно текущего скрипта,
   `dialog` поддерживает поля, списки, пароли, многострочный текст и Esc.
2. `core/bridge.js` — офлайн-режим и `api(type, fields, signal, event, id)`;
   обрабатывает `reply`, `error`, `confirm`, события и `desktopAction` с `id: 0`.
3. `core/session.js` — вкладки, навигация, `session.state`, `refresh` с защитой
   от устаревших ответов, загрузка разделов и инвалидация команд.
4. `components/markdown.js` — безопасный рендер Markdown в DOM, таблицы,
   блоки кода, ссылки только `http(s)`.
5. `components/arguments.js` — поля аргументов по JSON Schema и проверка
   глубины/дубликатов ключей.
6. `components/search-settings.js` — выбор провайдера веб-поиска, endpoint и
   `allowInsecureHttp` для `search`.
7. `components/tool-runner.js` — ручной запуск инструмента через `toolRun`.
8. `components/orb.js` — анимация сферы голосового режима.
9. `components/messages.js` — пузыри сообщений, Markdown, карточки
   инструментов, копирование, повтор, озвучивание и постраничная история.
10. `features/voice.js` — запись, потоковые события, hands-free, озвучивание,
    расшифровка и переходы.
11. `features/chat.js` — отправка, потоковые `delta`, `/chat`, `/undo`,
    вложения, «Поделиться», автооткрытие и отмена.
12. `features/history.js` — поиск, закрепление, удаление, экспорт и новые чаты.
13. `features/commands.js` — редактор команд без ИИ и шагов инструментов.
14. `features/shortcuts.js` — настройки окна и горячих клавиш, локальные
    сочетания и `desktopAction`.
15. `features/voice-settings.js` — микрофон, распознавание, голос, параметры
    синтеза и предпрослушивание.
16. `features/tools.js` — список плагинов/инструментов, переключатели,
    сведения, ошибки загрузки, поиск и ручной запуск.
17. `features/settings.js` — вкладки настроек, черновики форм, сохранение
    моделей/профиля/облака/хранилища/поведения.
18. `app.js` — карта действий (`chat`, `voice`, `history`, `settings`,
    `newChat`, `search`, `cancel`, `send`, `activateVoice`, `hidden`),
    офлайн-заглушка и первичный `refresh` + `ready`.

Стили разделены по назначению: `base.css` (токены, общие элементы, формы,
диалоги), `chat.css`, `voice.css`, `settings.css`, `commands.css`,
`responsive.css`. Адаптивные правила собраны в `responsive.css`: ширины
980/950/780/620/570 px и низкое окно (`max-height: 500px` при ширине > 781 px).
Новых CSS-зависимостей и внешних URL нет; все ссылки на иконки и шрифты
существуют в `assets/`.

## Транспорт и безопасность

Канал берётся из `<meta name="channel" content="CHANNEL_TOKEN">`, где токен
генерируется на стороне Desktop. Клиент вызывает
`window.external.sendMessage(JSON.stringify(obj))`, хост отправляет
`window.external.receiveMessage(rawJsonString)`. Исходящее событие имеет вид
`{id, type, data}`, все строки в `data` очищаются `UiText.Clean` (сохраняются
только `\n` и `\t`).

Ограничения `MessageValidator` и `ChatBridge`:

- Сообщение — не более 16384 символов и 16384 байт UTF-8.
- JSON-объект глубиной не более 3, без дублирующихся свойств.
- В конверте ровно `channel`, `id`, `type` и точное число полей для типа;
  лишние и отсутствующие поля отклоняются.
- `channel` совпадает с токеном, `id` — положительное 32-битное целое.
- Тип известен, вложенные объекты (`actions`, `arguments`, `settings`,
  `shortcuts`) имеют строго заданный набор полей и типов.
- Одновременно выполняется не более 8 запросов; превышение возвращает
  `error` «Слишком много одновременных запросов.».
- Все обработчики, кроме `state`, `desktop` и `speak`, эксклюзивны. Пока
  эксклюзивный запрос выполняется, следующий эксклюзивный запрос получает
  `error` «Дождитесь завершения запроса.».
- Невалидное сообщение, повтор `id`, неизвестный тип или `decision` без
  ожидающего подтверждения молча отклоняются и попадают в аудит
  (`_session.AuditRejection()`) без содержимого.
- `confirm` отправляется как событие `{id, type: "confirm", data: {key, prompt}}`
  с тем же `id` запроса. Ответ — `decision` с `key` и `allow`; таймаут 4 минуты
  считается отказом.
- `cancel` отменяет запрос по `id` через `CancellationTokenSource`. Для `ask`
  отмена возвращает терминальную ошибку с текстом, содержащим «отменён».
- `stop` останавливает микрофон, только если его `id` совпадает с активным
  захватом голоса.
- `ready` не получает ответа: он поднимает событие `ChatBridge.Ready`.
- Клиент ограничивает исходящее сообщение теми же 16384 байтами, блокирует
  drag/drop и перехватывает клики по ссылкам (копирует адрес после диалога).

## Сообщения клиента

Во всех строках ниже подразумеваются поля конверта `channel`, `id`, `type`;
указаны дополнительные поля и ограничения валидатора. Строковые поля
обязательны, если не указано иное.

| Тип | Доп. поля | Ответ `data` |
| --- | --- | --- |
| `ready` | — | нет ответа, событие `Ready` |
| `state` | — | полный снимок состояния (см. ниже) |
| `desktop` | — | `{settings, defaults, warning?}` |
| `desktopHide` | — | как `desktop`, но сначала скрывает окно в трей |
| `desktopSave` | `closeToTray: bool`, `startHidden: bool`, `shortcuts: {11 клавиш}` | `{settings, defaults, warning?}` |
| `profile` | `name <= 60`, `preferences <= 500` (trim) | `{text: "Настройки сохранены."}` |
| `modelSave` | `mode 1..256`, `localModel <= 200`, `localEndpoint <= 500`, `fallback <= 16`, `title <= 100`, `referer <= 500` (trim) | `{text}` |
| `storageSave` | `workspace <= 1024`, `pluginsDirectory <= 1024`, `pluginsEnabled: bool`, `trusted <= 1024` (trim) | `{text}` после подтверждения |
| `behavior` | `saveHistory`, `handsFree`, `autoSpeak`, `captions`: bool | `{text}` |
| `cloudClear` | — | `{text}` после подтверждения |
| `cloud` | `provider 1..32`, `endpoint 0..500`, `model 0..200`, `key 0..512` | `{text, cloud}` |
| `search` | `provider 1..256`, `endpoint 0..500`, `allowInsecureHttp?: bool` | `{text, search}` |
| `mode` | `mode 1..256` | `{text, mode, model}` |
| `ask` | `text 1..4096` (не пустой/пробельный), `autoOpen?: bool` | `{text, actions, toolCalls?}`, поток `delta` |
| `voice` | — | `{text}`, события `level`, `partial`, `recognizing` |
| `speak` | `text 1..400` | `{audio, rate}` |
| `stop` | — | ответа нет |
| `cancel` | — | ответа нет; отменяет запрос с тем же `id` |
| `decision` | `key: guid`, `allow: bool` | ответа нет; завершает `confirm` |
| `commandList` | — | `{commands: [...], tools: [...]}` |
| `commandAdd` | `phrase 1..512`, `actions: string[1..4]` (строки 1..512) | `{text}` |
| `commandSave` | `phrase 1..512`, `originalPhrase 0..512`, `actions: pluginActions[1..4]`, `aliases?: string[]` (1..512) | `{text}` |
| `commandRemove` | `phrase 1..512` | `{text}` |
| `historySearch` | `query <= 256`, `offset: int >= 0` | `ChatPreview[]` (`{chat, preview, at}`) |
| `historyPage` | `offset: int >= 0` | `Turn[]` (`{question, answer}`), по 30 |
| `chatPin` | `chat 1..64`, `pinned: bool` | `{text}` |
| `chatDelete` | `chat 1..64` | `{deleted: bool}` после подтверждения |
| `historyClear` | — | `{deleted: bool}` после подтверждения |
| `historyExport` | — | `{path}` после подтверждения (`""` при отказе) |
| `toolSettings` | — | `ToolSettings` |
| `toolToggle` | `target: "tool"|"plugin"`, `name 1..512` без управляющих, `enabled: bool` | `ToolSettings` |
| `toolRun` | `name 1..512` без управляющих, `arguments: string` с JSON-объектом | `ChatToolResult` (`{toolName, status, detail}`) |
| `voiceSettings` | — | настройки голоса и каталоги |
| `voiceSave` | `settings: VoiceSettings` | настройки голоса и каталоги |
| `voicePreview` | `settings: VoiceSettings` | `{audio, rate}` |

`pluginActions` в `commandSave` — массив из 1..4 объектов ровно с тремя
полями: `toolName` (непустая строка без пробельных), `arguments` (строка с
JSON-объектом, глубина не более 16, без дубликатов ключей),
`openFoundSite: bool`. `aliases` — необязательный массив непустых строк до
512 символов. `commandAdd` принимает `actions` как массив строк до 512
символов.

`shortcuts` в `desktopSave` должен содержать ровно 11 ключей:
`toggleWindow`, `activateVoice`, `chat`, `voice`, `history`, `settings`,
`newChat`, `search`, `cancel`, `send`, `lineBreak`; значения — строки до 32
символов. Глобальные `toggleWindow`/`activateVoice` требуют `Ctrl` или `Alt`,
`F12` запрещён; локальным действиям нужен `Ctrl`/`Alt` либо функциональная
клавиша, исключения — `Escape` и `Enter`/`Shift+Enter` для `send`/`lineBreak`.
Дубликаты привязок отклоняются. Повреждённый `desktop.json` заменяется
умолчаниями с предупреждением.

`VoiceSettings` — объект ровно из 8 полей: `microphone` (<=128),
`recognizer` (<=300), `speaker` (<=300), `silenceMs` (400..3000),
`maxSeconds` (5..60), `speed` (70..150), `pitch` (-6..6), `volume` (0..100).
`voiceSave` проверяет выбранные модель/голос/микрофон и атомарно пишет
`voice.json`; `voicePreview` не сохраняет настройки.

## Снимок состояния `state`

```json
{
  "mode": "CommandOnly",
  "modes": ["CommandOnly", "Local", "Cloud"],
  "preferences": {
    "models": {
      "localModel": "",
      "localEndpoint": "http://localhost:11434/",
      "fallback": "",
      "title": "",
      "referer": ""
    },
    "storage": {
      "workspace": "C:\\...\\Workspace",
      "pluginsDirectory": "C:\\...\\plugins",
      "pluginsEnabled": true,
      "trusted": ""
    },
    "restartRequired": false,
    "behavior": {
      "saveHistory": false,
      "handsFree": false,
      "autoSpeak": true,
      "captions": true
    },
    "dataDirectory": "C:\\Users\\...\\AppData\\Local\\AnyaAssistant"
  },
  "startupWarning": null,
  "pins": [],
  "user": { "name": "", "preferences": "", "chat": "Основной" },
  "chats": ["Основной"],
  "workspace": "C:\\...\\Workspace",
  "tools": ["..."],
  "searchProviders": ["duckduckgo", "google", "bing", "searxng", "custom"],
  "history": [{ "question": "...", "answer": "..." }],
  "undoPath": null,
  "voice": true,
  "microphone": "Микрофон",
  "model": "command-only",
  "cloud": { "provider": "openrouter", "endpoint": "...", "model": "...", "hasKey": true },
  "search": { "provider": "duckduckgo", "endpoint": "", "allowInsecureHttp": false }
}
```

`cloud` и `search` могут быть `null` при ошибке чтения конфигурации.
`history` содержит последние 8 пар; более старые загружаются через
`historyPage` с шагом 30. Поиск по истории (`historySearch`) возвращает до 50
записей; при `offset: 0` и выключенном сохранении истории в начало добавляется
синтетическая запись чата «Основной» с пустой датой (`at` начинается с
`0001`), которую WebUI отличает от реальных записей. История чата «Основной»
по умолчанию живёт в памяти, именованные чаты пишутся в SQLite.

## Ответы обработчиков

- `state` — см. выше. `desktop` — `{settings, defaults, warning?}`;
  `desktopSave` применяет настройки окна и клавиш; `desktopHide` просит трей
  скрыть окно. Без desktop-callback (например, `--smoke-test`) `desktop`
  возвращает умолчания, а `desktopSave`/`desktopHide` возвращают ошибку.
- `profile` сохраняет имя и текст профиля, `modelSave` проверяет пути,
  резервный режим и переменные `ANYA_*`, атомарно применяет режим и модели,
  `behavior` сохраняет переключатели, `storageSave` требует подтверждения,
  проверяет существование каталогов и выставляет `restartRequired`.
- `cloud` сохраняет провайдера/адрес/модель, ключ — в Windows Credential
  Manager; ответ содержит только `hasKey`, не сам ключ. `cloudClear` после
  подтверждения удаляет сохранённый ключ, сбрасывает облачный fallback и при
  необходимости переводит режим в `CommandOnly`.
- `search` сохраняет провайдера и endpoint в `search.json`. Провайдеры по
  умолчанию: `duckduckgo`, `google`, `bing`, `searxng`, `custom`, а также
  `plugin.<id>`. `searxng`/`custom` требуют endpoint; HTTP допустим только для
  localhost или при `allowInsecureHttp` (или `WebSearch:AllowInsecureHttp`).
- `mode` применяет режим сразу, без перезапуска, и сохраняет выбор в
  `preferences.json`. Ошибка применения возвращается как `error`.
- `commandList` возвращает `{commands, tools}`; команды содержат `phrase`,
  `aliases` и `actions` с `arguments` в виде исходной JSON-строки.
- `history*` — см. таблицу. Удаление и экспорт требуют `confirm`; отказ
  возвращает `{deleted:false}` или `{path:""}`. Экспорт пишет
  `Exports/history-<UTC>.json`.
- `toolSettings` и `toolToggle` работают с `ToolSettings`:
  `{plugins:[{id,name,version,enabled,trusted,tools:[{name,description,parametersJsonSchema,risk,enabled}]}],failures:[{directory,message}],providerLocked,endpointLocked,forcedAllowInsecureHttp}`.
  `toolRun` выполняет инструмент через `AgentService` с подтверждением и
  возвращает `{toolName,status,detail}`; ручной запуск не включает
  автооткрытие и требует отдельного подтверждения для критических действий.
- `voiceSettings`/`voiceSave` возвращают
  `{settings, defaults, microphones, recognizers, speakers, modelsDirectory, warning}`.
  Предупреждение появляется, если `voice.json` повреждён; выбираемые значения
  проверяются по каталогу моделей и списку микрофонов.
- `voice` требует установленную модель sherpa-onnx, иначе ошибка. Во время
  записи отправляются `level` (уровень), `partial` (промежуточный текст) и
  `recognizing: true`; итог — `{text}`.
- `ask` передаёт вопрос в `StudioSession.Ask`, стримит `delta` и возвращает
  `{text, actions, toolCalls?}`. `toolCalls` содержат `toolName`, `status`,
  `detail`. Во время выполнения могут приходить `confirm` и `delta`.

## События хоста

| `type` | `data` | Назначение |
| --- | --- | --- |
| `confirm` | `{key, prompt}` | запрос подтверждения; ответ — `decision` |
| `delta` | строка | часть потокового ответа `ask` |
| `level` | число | уровень микрофона в `voice` |
| `partial` | строка | промежуточное распознавание |
| `recognizing` | `true` | запись завершена, идёт финальное распознавание |
| `desktopAction` | `{action}` с `id: 0` | глобальная команда из трея/хука |

## Связка с Runtime

`StudioSession` — тонкая оболочка над `ChatSession` и сервисами Runtime.
Пользовательские настройки хранятся в `preferences.json` (`Mode`, `Models`,
`Storage`, `Behavior`, `Pins`) и перекрываются переменными `ANYA_*`
(`ANYA_Brain__*`, `ANYA_SAVE_HISTORY`, `ANYA_WebSearch__*` и т.д.).
Явные переменные блокируют изменение соответствующего поля из WebUI с
понятной ошибкой. `cloud.json`, `search.json`, `voice.json`, `desktop.json`
и `preferences.json` лежат в каталоге данных; ключ API — только в Windows
Credential Manager. При смене `saveHistory` память встроенного хранилища
очищается, чтобы старые записи не смешивались с сохранёнными.

Голосовой ввод из фона: глобальный хук `activateVoice` (по умолчанию
`Ctrl+Alt+Space`) отправляет `desktopAction` с `activateVoice`; WebUI
вызывает `A.voice.activate()`, переходит на экран голоса и запускает запись.
В режиме «Диалог без рук» после ответа снова включается микрофон, пока открыт
голосовой экран. При уходе со вкладки или скрытии окна захват прекращается.
Озвучивание ответов и расшифровка управляются `behavior` и кнопками экрана
голоса; `speak` синтезирует фрагменты ответа.

## Проверка и ограничения

- Регрессионные тесты WebUI-протокола и Runtime лежат в
  `tests/AnyaAssistant.Studio.Tests` (`HistoryTests`, `SettingsRegressionTests`,
  `BridgeReliabilityTests`, `DesktopSettingsTests`, `VoiceSettingsTests`,
  `ToolSettingsTests`, `ModeSwitchTests`, `SearchSettingsTests` и др.).
- JS-тестового рантайма в репозитории нет; синтаксис проверяется
  `node --check` по всем `WebUI/**/*.js`.
- Полная ручная проверка отображения на реальных DPI/разрешениях и голосового
  железа (микрофон, системные голоса, sherpa-onnx) остаётся задачей ручного
  прогона: автоматические проверки покрывают сборку, протокол и smoke-test.
