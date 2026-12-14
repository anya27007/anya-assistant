# Аня Studio для Windows x64

## Готовая сборка

Распакуйте архив целиком. Нужны .NET 10 Runtime x64 и Microsoft Edge WebView2.
Оставьте каталог app рядом с файлами запуска.

| Файл | Что открывается |
| --- | --- |
| Desktop.cmd | Окно Photino с голосовым вводом и текстовым чатом |
| Console.cmd | Консоль с теми же чатами, профилем и командами |

В окне нажмите на шар и произнесите команду. Пауза завершает запись.
Повторное нажатие завершает фразу вручную, Esc отменяет запись.
В режиме «Диалог без рук» после ответа включается следующая запись.
Одна запись длится до 30 секунд. Vosk распознаёт речь на ПК.
Без дополнительной модели для озвучивания используется русский голос Windows.

## Локальные нейроголоса

Для некоммерческого использования можно установить [Silero TTS v5_6_ru](https://github.com/snakers4/silero-models)
от Silero Team. Лицензия модели CC BY-NC. Веса скачиваются отдельно.
На Windows x64 с установленным uv запустите из корня репозитория в PowerShell

```powershell
$voice = Join-Path $env:LOCALAPPDATA 'AnyaStudio\voices\silero-v5_6'
New-Item -ItemType Directory -Force -Path $voice | Out-Null
$python = Join-Path $voice 'env\Scripts\python.exe'
if (!(Test-Path $python)) { uv venv --python 3.12 (Join-Path $voice 'env') }
uv pip install --python $python --index https://download.pytorch.org/whl/cpu 'torch==2.9.1+cpu' 'numpy==2.2.6'
$weights = Join-Path $voice 'v5_6_ru.pt'
Invoke-WebRequest 'https://models.silero.ai/models/tts/ru/v5_6_ru.pt' -OutFile "$weights.part"
if ((Get-FileHash "$weights.part").Hash -ne '04cc9b1d08ce38bcaa9d02c488d80d3e6806d17f7eaa7c95982f36a3cbf50b2e') { throw 'Unexpected Silero package' }
Move-Item -LiteralPath "$weights.part" -Destination $weights -Force
```

Перезапустите Desktop. В меню выберите «Голос Ани» и нажмите «Послушать голос».
Выбор сохраняется в voice.txt. По умолчанию выбрана Ксения. Первый ответ
занимает больше времени из-за загрузки модели. Далее процесс синтеза
используется повторно. Текст передаётся локально через стандартный ввод.
При ошибке синтеза Аня использует голос Windows.

Web UI работает внутри Photino. Стартовый HTML читается из сборки в память,
CSS и JavaScript запрашиваются через app://anya/. Веб-сервер и порт не нужны.
UI Bridge проверяет JSON до вызова сервисов. Отклонённые сообщения попадают
в аудит без содержимого.

## Команды и сайты

- «Сколько времени?» работает без сети и модели.
- «Открой блокнот» сначала проверяет каталог приложений Windows.
- «Запусти блокнот» ищет только приложение.
- «Открой сайт Википедия» ищет сайт сразу. «Открой Википедия» ищет сайт,
  если в каталоге нет подходящего приложения.
- «Открой wikipedia.org» сразу показывает адрес для подтверждения.

Поиск по названию требует разрешения на передачу запроса. По умолчанию
web.find_site запрашивает RSS у Bing через web.fetch. Если настроена
переменная ANYA_WebSearch__Endpoint, используется SearXNG с выдачей JSON.
Аня предлагает первый публичный HTTPS-адрес из выдачи. Проверьте домен перед
подтверждением. Результаты поиска могут меняться. После разрешения web.open
открывает показанный URL в системном браузере. Отказ прекращает цепочку.

## Профили

По умолчанию работает CommandOnly. Без резервного профиля неизвестная
команда не передаётся модели. Для локального резервного профиля запустите
Ollama с установленной моделью и выполните в PowerShell из папки сборки

```powershell
$env:ANYA_Brain__Fallback = "local"
$env:ANYA_Brain__Local__Model = "gpt-oss:20b"
.\Desktop.cmd
```

Вместо Desktop.cmd можно запустить Console.cmd в той же сессии.
Для явного выбора режима служит ANYA_Brain__Provider со значениями
command-only, local или cloud. Резервный профиль может быть только один.
Облачный профиль требует ANYA_Brain__Cloud__Model и ключа в диспетчере
учётных данных Windows для AnyaAssistant/api.openai.com либо настроенного
узла. Облачный сервис получает запрос и историю выбранного чата.
После ошибки соединения профиль автоматически не меняется.

## Данные

Профиль и история находятся в %LOCALAPPDATA%\AnyaStudio в открытом виде.
Не записывайте в них пароли и ключи. Для смены чата введите /chat Учёба.
Команды /name, /memory и /forget управляют профилем. /history показывает
историю, /tools выводит инструменты, /status показывает режим и рабочую папку.
Для записи используйте /write заметка.txt текст, для отмены последней записи
в этом сеансе используйте /undo. Обе операции требуют разрешения.
Выход из консоли выполняется командой /exit.
Загружайте только доверенные плагины из app\plugins.

## Сборка из исходников

В корне репозитория с .NET 10 SDK выполните

```powershell
dotnet test AnyaAssistant.slnx -c Release
.\Build-Studio.ps1
.\artifacts\Anya-Studio\Desktop.cmd
```

Скрипт требует новую папку назначения, загружает модель Vosk и проверяет SHA-256.
Параметр -ModelZip принимает локальный архив модели vosk-model-small-ru-0.22.
Для запуска из исходников без упаковки используйте одну из команд

```powershell
dotnet run --project src/AnyaAssistant.Desktop
dotnet run --project src/AnyaAssistant.Cli -- --studio
```

Голосовой ввод требует папки vosk-model-small-ru-0.22 рядом с исполняемым
файлом Desktop. В готовой сборке она уже есть.
