namespace Rharness.Presentation;

/// <summary>Экран приложения: главная или настройки. Настройки открываются поверх главной (features 0.1: кнопка баннера перебрасывает туда).</summary>
public enum AppPage
{
    Home,
    Settings,
}

/// <summary>
/// Соединение с супервизором: не подключались · подключаемся · работает · не удалось (текст — в <c>ConnectionError</c>) ·
/// потеряно (R0.5b: отдельный процесс перестал отвечать по каналу; «Переподключиться» идёт к тому же пайпу — сессии, если живы, на месте).
/// </summary>
public enum ConnectionState
{
    Disconnected,
    Connecting,
    Connected,
    Failed,
    Lost,
}
