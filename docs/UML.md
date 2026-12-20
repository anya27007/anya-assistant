# UML · компоненты и сценарии

## Контракты расширений

```mermaid
classDiagram
    IAnyaPlugin <|.. CodePlugin
    IAnyaPlugin <|.. SystemPlugin
    IAnyaPlugin <|.. WebPlugin
    ISearchProviderFactory <|.. WebPlugin
    SearchRuntime ..> ISearchProviderFactory
    CodePlugin ..> ReviewedWriter
    IUndoableWriter <|.. ReviewedWriter
    ChatSession --> IUndoableWriter
    PluginLoader ..> IAnyaPlugin : API v1
    class IAnyaPlugin {
        <<interface>>
        +CreateTools() IReadOnlyCollection~ITool~
    }
    class IBrainPlugin {
        <<interface>>
        +string Model
        +CreateBrain() IBrain
    }
    class ISearchPlugin {
        <<interface>>
    }
    IAnyaPlugin <|-- IBrainPlugin
    IAnyaPlugin <|-- ISearchPlugin
    IWebSearchProvider <|-- ISearchPlugin
    ISearchRequestDescriber <|-- ISearchPlugin
    PluginLoader "1" o-- "0..*" IAnyaPlugin : trusted providers
    BrainRuntime ..> IBrainPlugin
    SearchRuntime ..> ISearchPlugin
    IBrainPlugin ..> IBrain
    ChatSession --> IBrain
    AgentService --> ToolRegistry
    ToolRegistry o-- ITool
```

## Выбор провайдера и выполнение поиска

```mermaid
sequenceDiagram
    actor U as Пользователь
    participant C as ChatSession
    participant S as SearchRuntime
    participant L as PluginLoader
    participant A as AgentService
    participant T as WebSearchTool
    participant P as ISearchPlugin
    U->>C: /search use plugin.demo
    C->>S: Save
    S->>L: ResolveProvider
    alt DLL недоступна
        L-->>C: Ошибка до записи настроек
    else Провайдер найден
        S-->>C: Сохранённый профиль
        U->>C: Поисковый запрос
        C->>A: Запрос с выбранным IBrain
        A->>T: DescribeAction
        T->>S: DescribeRequestUri
        S->>P: Описание без сети
        A-->>U: Запрос подтверждения
        alt Разрешено
            A->>T: ExecuteAsync
            T->>S: SearchAsync
            S->>P: SearchAsync
            P-->>A: Результаты через инструмент
        else Отклонено
            A-->>U: Отказ без вызова поиска
        end
    end
```

## Схема поставки

```mermaid
flowchart LR
    CLI --> Runtime
    Desktop --> UiBridge --> Runtime
    Runtime --> Application --> Abstractions
    Runtime --> Infrastructure
    Runtime --> Platform
    Application --> PluginLoader
    PluginLoader -. manifest .-> Code.dll
    PluginLoader -. manifest .-> System.dll
    PluginLoader -. manifest .-> Web.dll
    PluginLoader -. manifest .-> Provider.dll
    Code.dll & System.dll & Web.dll & Provider.dll --> Abstractions
```

Пунктир обозначает загрузку во время выполнения. Штатные пакеты находятся в plugins/bundled, пользовательские расширения в plugins. CodePlugin, SystemPlugin и WebPlugin обозначают классы Plugin в соответствующих пространствах имён.
