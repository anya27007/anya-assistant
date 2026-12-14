namespace AnyaAssistant.Runtime;

public static class SessionErrors
{
    public static string Error(Exception e) => e switch
    {
        OperationCanceledException => "Запрос отменён или истекло время ожидания.",
        HttpRequestException => "Нет связи с выбранным сервисом. Проверьте подключение и настройки профиля.",
        IOException or ArgumentException or InvalidOperationException => e.Message,
        _ => "Ошибка обработки запроса. Проверьте настройки и повторите."
    };
}
