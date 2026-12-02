# Как участвовать в разработке

## Требования

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- Git

## Сборка и тесты

```bash
dotnet restore AnyaAssistant.slnx
dotnet build AnyaAssistant.slnx
dotnet test AnyaAssistant.slnx
```

## Правила проекта

### Контракты отдельно от реализаций

Модели, enum и интерфейсы живут в `AnyaAssistant.Abstractions`. Остальные проекты зависят
только от него, а не друг от друга.

### Плагины ссылаются только на SDK

Проект плагина может ссылаться исключительно на `AnyaAssistant.Abstractions`. Это правило
проверяется тестом архитектуры.

### Ядро без вызовов ОС

Поддерживаемая ОС — Windows 11 Pro x64. Всё, что зависит от Windows, стоит за
интерфейсами. Реализации лежат в `AnyaAssistant.Platform`.

### Асинхронность везде

Каждый метод с вводом-выводом принимает `CancellationToken`.

### Лицензии и заголовки

- Приложение и все проекты, кроме SDK, - GPL v3.
- `AnyaAssistant.Abstractions` - LGPL v3, чтобы плагины могли иметь любую лицензию.
- Лицензия и авторы задаются в `REUSE.toml`. Заголовок в файле не обязателен.
  Если ставишь его вручную, формат такой:

<!-- REUSE-IgnoreStart -->
```csharp
// SPDX-License-Identifier: GPL-3.0-or-later
```
<!-- REUSE-IgnoreEnd -->

Для файлов `AnyaAssistant.Abstractions` вместо этого пиши `LGPL-3.0-or-later`.
- Перед коммитом запускай `reuse lint`.

## Коммиты

Короткое сообщение в императиве: `Добавить реестр инструментов`.
Один коммит - одна логическая правка.
