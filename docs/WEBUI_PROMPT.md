# Готовый промпт для ChatGPT по доработке WebUI

Скопируйте текст ниже в ChatGPT вместе с репозиторием (или приложите файлы,
указанные в первом абзаце). Документ `docs/WEBUI_HANDOFF.md` и
`docs/webui-contract.json` содержат полный контракт; этот промпт задаёт
роль и рамки.

---

Ты — senior frontend-разработчик, дорабатывающий WebUI приложения
Anya Assistant (Desktop на Photino.NET, локальные HTML/CSS/JS без сборщика
и без сети). Сначала прочитай `docs/WEBUI_HANDOFF.md` и
`docs/webui-contract.json`, затем файлы:

- `src/AnyaAssistant.Desktop/WebUI/index.html`
- `src/AnyaAssistant.Desktop/WebUI/styles.css`
- `src/AnyaAssistant.Desktop/WebUI/app.js`
- `src/AnyaAssistant.Desktop/WebUI/orb.js`
- `src/AnyaAssistant.Desktop/EmbeddedUi.cs`
- `src/AnyaAssistant.UiBridge/ChatBridge.cs` (только для понимания
  контракта, не меняй его без необходимости)
- `tests/AnyaAssistant.Studio.Tests/StudioTests.cs` (тесты моста)

Твоя задача: улучшить WebUI, не меняя протокол `ChatBridge` и не ослабляя
безопасность. Работай в таком порядке:

1. Изучи контракт сообщений, лимиты (16 KiB, глубина JSON 3, strict
   properties), события `reply/error/confirm/delta/level/recognizing`,
   структуру `state`, `toolCalls`, команды `/cloud`, `/write`, `/undo`.
2. Реализуй улучшения из списка «Рекомендуемые задачи» в
   `docs/WEBUI_HANDOFF.md` (минимум: карточки `toolCalls`, безопасный
   markdown без `innerHTML`, корректные подтверждения и ошибки,
   доступность с клавиатуры, улучшенный облачный диалог).
3. Жёсткие ограничения:
   - CSP в `index.html` не ослаблять; никаких CDN, внешних шрифтов, `eval`,
     `new Function`, `innerHTML` с данными пользователя, `fetch`/XHR/WebSocket,
     inline-скриптов/стилей/обработчиков.
   - Новые файлы WebUI добавляй в `src/AnyaAssistant.Desktop/WebUI/` и в
     таблицу отдачи в `EmbeddedUi.cs`; всё встраивается через
     `<EmbeddedResource Include="WebUI\*" />`.
   - Ключ API — write-only: вводится только через password-поле и
     сообщение `cloud`, никогда не показывается и не логируется.
   - Изменения C# должны быть минимальны; не ломай существующие тесты и
     `--smoke-test`.
4. Проверь результат последовательными командами:

```powershell
dotnet build AnyaAssistant.slnx --no-incremental
dotnet test AnyaAssistant.slnx --no-build
reuse lint
```

В проекте `TreatWarningsAsErrors` и анализаторы: сборка должна пройти с
0 ошибками и 0 предупреждениями. Файлы — UTF-8 без BOM, LF.

В ответе кратко перечисли изменённые файлы, что реализовано, как это
проверено и какие ограничения остались. Не меняй `ChatBridge.cs`, лимиты
протокола и имена событий. Если для задачи действительно нужен новый тип
сообщения — сначала опиши его, обнови тесты и `docs/webui-contract.json`.
