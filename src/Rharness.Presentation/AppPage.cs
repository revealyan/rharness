namespace Rharness.Presentation;

/// <summary>Экран приложения: главная или настройки. Настройки открываются поверх главной (features 0.1: кнопка баннера перебрасывает туда).</summary>
public enum AppPage
{
    Home,
    Settings,
}

/// <summary>Соединение с супервизором: не подключались · подключаемся · работает · не удалось (текст — в <c>ConnectionError</c>).</summary>
public enum ConnectionState
{
    Disconnected,
    Connecting,
    Connected,
    Failed,
}
