using Rharness.Protocol;

namespace Rharness.Presentation.Remote;

/// <summary>
/// Форма включения (features 6.2 — способ выбирает пользователь) и применение ответа <c>remote/enable</c>:
/// «Позволить телефонам: только этот компьютер / локальная сеть / Tailscale» — «только этот компьютер» исключает сеть
/// (<c>bindToLan: false</c> → 127.0.0.1); галочки LAN и Tailscale выбирают, какие адреса машины показать и какой попадёт
/// в QR (сервер при выходе в сеть слушает все интерфейсы сразу — так решено в R0.10a). «Разрешить запуск сессий с телефона» —
/// по умолчанию выкл (решение владельца). TTL: 1 час / 4 часа (по умолчанию супервизора) / до выключения.
/// </summary>
public sealed partial class RemoteControlViewModel
{
    private bool _scopeThisComputer = true;
    private bool _scopeLan;
    private bool _scopeTailscale;
    private bool _allowStart;
    private TtlOption _selectedTtl;

    /// <summary>Селект TTL: 60 · 240 (по умолчанию) · 0 — пока не выключат.</summary>
    public static IReadOnlyList<TtlOption> TtlOptions { get; } =
    [
        new(60, "1 час"),
        new(240, "4 часа"),
        new(0, "до выключения"),
    ];

    /// <summary>«только этот компьютер»: слушать 127.0.0.1 — проба страницы на этой машине, в сеть не открыт.</summary>
    public bool ScopeThisComputer
    {
        get => _scopeThisComputer;
        set
        {
            if (Set(ref _scopeThisComputer, value) && value)
            {
                ScopeLan = false;
                ScopeTailscale = false;
            }
        }
    }

    public bool ScopeLan
    {
        get => _scopeLan;
        set
        {
            if (Set(ref _scopeLan, value) && value)
            {
                ScopeThisComputer = false;
            }
        }
    }

    public bool ScopeTailscale
    {
        get => _scopeTailscale;
        set
        {
            if (Set(ref _scopeTailscale, value) && value)
            {
                ScopeThisComputer = false;
            }
        }
    }

    /// <summary>Хотя бы одна сетевая галочка — <c>bindToLan</c>.</summary>
    public bool BindToLan => ScopeLan || ScopeTailscale;

    /// <summary>Разрешить телефону <c>session/start</c>; по умолчанию выкл (решение владельца: чтение, чат и апрувы — да, старт — явно).</summary>
    public bool AllowStart
    {
        get => _allowStart;
        set => Set(ref _allowStart, value);
    }

    public TtlOption SelectedTtl
    {
        get => _selectedTtl;
        set => Set(ref _selectedTtl, value);
    }

    /// <summary>«только этот компьютер» · «локальная сеть» · «локальная сеть и Tailscale» · «Tailscale» — по адресам действующего включения.</summary>
    public string ScopeText
    {
        get
        {
            if (!IsEnabled)
            {
                return string.Empty;
            }

            var lan = _addresses.Any(address => address.Kind == RemoteAddressKind.Lan);
            var tailscale = _addresses.Any(address => address.Kind == RemoteAddressKind.Tailscale);
            return (lan, tailscale) switch
            {
                (false, false) => "только этот компьютер",
                (true, false) => "локальная сеть",
                (false, true) => "Tailscale",
                _ => "локальная сеть и Tailscale",
            };
        }
    }

    /// <summary>Ответ <c>remote/enable</c>: адреса, срок, что разрешено; в QR — адрес отмеченной галочкой сети (иначе первый).</summary>
    private void Apply(RemoteEnableResult result)
    {
        Port = result.Port;
        BindAddress = result.BindAddress;
        ExpiresAt = result.ExpiresAt;
        AllowStartActive = result.AllowStart;
        Addresses = result.Addresses;
        SelectedAddress = PickAddress(result.Addresses);
        Url = SelectedAddress?.Url ?? result.Url;
        IsEnabled = true;
    }

    /// <summary>Адрес для QR: LAN, если отмечен, иначе Tailscale, если отмечен, иначе первый; без сетевых галочек — null (url результата).</summary>
    private RemoteAddress? PickAddress(RemoteAddress[] addresses)
    {
        if (addresses.Length == 0)
        {
            return null;
        }

        if (!BindToLan)
        {
            return addresses[0];
        }

        if (ScopeLan && addresses.FirstOrDefault(address => address.Kind == RemoteAddressKind.Lan) is { } lan)
        {
            return lan;
        }

        if (ScopeTailscale && addresses.FirstOrDefault(address => address.Kind == RemoteAddressKind.Tailscale) is { } tailscale)
        {
            return tailscale;
        }

        return addresses[0];
    }
}
