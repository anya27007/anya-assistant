namespace AnyaAssistant.Runtime;

public static class SessionErrors
{
    public static string Error(Exception e) => e switch
    {
        OperationCanceledException => "Запрос отменён или истекло время ожидания.",
        HttpRequestException { StatusCode: { } status } => $"Сервис ответил HTTP {(int)status}. " + ((int)status switch
        {
            400 or 422 => "Проверьте модель и параметры запроса.",
            401 => "Проверьте ключ API для выбранного сервиса.",
            402 => "Проверьте баланс и лимит расходов ключа.",
            403 => "Сервис запретил доступ. Проверьте права ключа.",
            404 => "Проверьте адрес API и название модели.",
            429 => "Превышен лимит запросов. Повторите позже.",
            >= 500 => "Ошибка на стороне сервиса. Повторите позже.",
            _ => "Сервис отклонил запрос."
        }),
        HttpRequestException => "Нет связи с выбранным сервисом. Проверьте подключение и настройки профиля.",
        IOException or ArgumentException or InvalidOperationException => e.Message,
        _ => "Ошибка обработки запроса. Проверьте настройки и повторите."
    };
}
