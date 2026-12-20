# Как добавить свой поиск или модель

Для OpenAI-совместимой модели достаточно профиля Cloud с провайдером `custom`, адресом chat completions и именем модели. См. [настройку Cloud](../README-BRAINS-SETUP.md). Для собственного протокола используйте DLL.

Для выполнения поиска нужен [плагин Web](PLUGINS.md). Провайдер модели может работать без штатных плагинов.

## Проверка на примере без сети

Соберите пример из корня репозитория в PowerShell. Используйте отдельный каталог для проверки, чтобы сохранить действующий список плагинов и контрольных сумм.

```powershell
dotnet build samples/AnyaAssistant.Plugins.Sample
$root = Join-Path $env:TEMP ([guid]::NewGuid().ToString())
$dir = New-Item -ItemType Directory -Path "$root/plugins/demo"
Copy-Item samples/AnyaAssistant.Plugins.Sample/bin/Debug/net10.0/AnyaAssistant.Plugins.Sample.dll $dir.FullName
@{
  apiVersion = 1
  id = 'demo'
  name = 'Offline demo'
  version = '1.0.0'
  assembly = 'AnyaAssistant.Plugins.Sample.dll'
  entryType = 'AnyaAssistant.Plugins.Sample.ProviderExample'
  enabled = $true
} | ConvertTo-Json | Set-Content "$dir/plugin.json" -Encoding utf8
$env:ANYA_Plugins__Directory = "$root/plugins"
$env:ANYA_Plugins__Trusted = 'demo'
$env:ANYA_DATA = "$root/data"
```

Запустите CLI или Studio из этого же окна. В чате выполните по одной команде.

```text
/mode
/mode plugin.demo
/search
/search use plugin.demo
```

В списках появится plugin.demo. Модель возвращает offline-demo и сама не инициирует вызовов инструментов. Поиск формирует тестовый результат example.org. Для возврата выполните `/mode CommandOnly` и `/search use google`. Переменные окружения из примера действуют в текущем процессе PowerShell и его дочерних процессах.

## Контракт DLL

Ориентиры — [исходник примера](../samples/AnyaAssistant.Plugins.Sample/ProviderExample.cs) и [интерфейсы](../src/AnyaAssistant.Abstractions/Interfaces/ProviderPlugins.cs). Библиотека net10.0 ссылается на AnyaAssistant.Abstractions. Загрузчик разделяет эту сборку с хостом. Пространство имён типов поиска сохранено для совместимости исходников. Старые бинарные клиенты, использующие эти типы из Plugins.Web, следует пересобрать.

- Открытый класс с конструктором без параметров реализует IBrainPlugin, ISearchPlugin или оба. CreateTools возвращает пустую коллекцию, если инструментов нет.
- Для модели укажите Model и верните IBrain из CreateBrain. ProcessAsync получает BrainRequest и возвращает BrainResponse с текстом и/или запросами инструментов. Исполнение инструментов оставьте агенту.
- Для поиска реализуйте DescribeRequestUri без сетевого доступа и SearchAsync с учётом отмены и maxResults. Показывайте фактический адрес без секретов. Экземпляр поиска разделяется между запросами. Настройки подключения DLL читает самостоятельно.
- ID из манифеста задаёт имя `plugin.<id>`. Один ID даёт максимум один источник каждого вида. Для выбора при запуске задайте `ANYA_Brain__Provider` или `ANYA_WebSearch__Provider`. Явная конфигурация поиска имеет приоритет над search.json.
- Установка требует перезапуска. При удалении сначала переключитесь на доступный источник. Если осталась ссылка на удалённый поиск, выполните `/search use google` и проверьте окружение.

## Доверие

В Plugins:Trusted перечисляются ID без префикса plugin. через запятую. Только доверенные пакеты дают провайдеры. Доверие распространяется и на инструменты пакета. Загрузчик может выполнить конструктор и CreateTools даже у недоверенной DLL. AssemblyLoadContext разделяет зависимости, но не ограничивает права процесса. Устанавливайте только проверенные сборки. При обновлении сверяйте SHA-256 с доверенным источником до изменения plugins.lock.
