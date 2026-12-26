using System.Reflection;
using NetArchTest.Rules;

namespace Rharness.ArchTests;

/// <summary>
/// Границы слоёв из АДР-004 и АДР-002 — по одному тесту на правило.
/// Правило «слой X ссылается только на Y» записано как запрет на всё остальное.
/// Проверка идёт по использованию типов (NetArchTest): пока сборки пусты, тесты проходят тривиально
/// и начинают срабатывать по мере роста кода.
/// </summary>
public class LayerBoundaryTests
{
    // Имена сборок берём по DLL: у двух exe AssemblyName переименован (rharness-supervisor, rharness).
    private static readonly Types Protocol = Load("Rharness.Protocol");
    private static readonly Types Adapters = Load("Rharness.Adapters");
    private static readonly Types AdaptersClaude = Load("Rharness.Adapters.Claude");
    private static readonly Types AdaptersCodex = Load("Rharness.Adapters.Codex");
    private static readonly Types Supervisor = Load("rharness-supervisor");
    private static readonly Types Client = Load("Rharness.Client");
    private static readonly Types Presentation = Load("Rharness.Presentation");
    private static readonly Types Desktop = Load("rharness");

    [Fact]
    public void Protocol_НеСсылаетсяНиНаОдинПроектRharness() =>
        AssertPass(Protocol.ShouldNot().HaveDependencyOnAny(
            "Rharness.Adapters", "Rharness.Supervisor", "Rharness.Client", "Rharness.Presentation", "Rharness.Desktop"));

    [Fact]
    public void Adapters_И_AdaptersClaude_СсылаютсяТолькоНаProtocolИДругНаДруга()
    {
        AssertPass(Adapters.ShouldNot().HaveDependencyOnAny(
            "Rharness.Adapters.Claude", "Rharness.Supervisor", "Rharness.Client", "Rharness.Presentation", "Rharness.Desktop"));
        AssertPass(AdaptersClaude.ShouldNot().HaveDependencyOnAny(
            "Rharness.Supervisor", "Rharness.Client", "Rharness.Presentation", "Rharness.Desktop"));
    }

    /// <summary>R0.11a: нативный адаптер Codex — тот же слой, что и Claude: только ядро адаптеров и Protocol, не sibling-адаптер.</summary>
    [Fact]
    public void AdaptersCodex_СсылаетсяТолькоНаAdaptersИProtocol() =>
        AssertPass(AdaptersCodex.ShouldNot().HaveDependencyOnAny(
            "Rharness.Adapters.Claude", "Rharness.Supervisor", "Rharness.Client", "Rharness.Presentation", "Rharness.Desktop"));

    [Fact]
    public void AdaptersCore_НеСсылаетсяНаАдаптерыХарнесов() =>
        AssertPass(Adapters.ShouldNot().HaveDependencyOnAny("Rharness.Adapters.Codex"));

    [Fact]
    public void Supervisor_НеСсылаетсяНаКлиентскуюЧасть() =>
        AssertPass(Supervisor.ShouldNot().HaveDependencyOnAny("Rharness.Client", "Rharness.Presentation", "Rharness.Desktop"));

    [Fact]
    public void Client_СсылаетсяТолькоНаProtocol() =>
        AssertPass(Client.ShouldNot().HaveDependencyOnAny(
            "Rharness.Adapters", "Rharness.Supervisor", "Rharness.Presentation", "Rharness.Desktop"));

    [Fact]
    public void Presentation_СсылаетсяТолькоНаProtocolИClient() =>
        AssertPass(Presentation.ShouldNot().HaveDependencyOnAny("Rharness.Adapters", "Rharness.Supervisor", "Rharness.Desktop"));

    [Fact]
    public void Desktop_НеСсылаетсяНаСупервизорИАдаптеры() =>
        AssertPass(Desktop.ShouldNot().HaveDependencyOnAny("Rharness.Adapters", "Rharness.Supervisor"));

    [Fact]
    public void Avalonia_УпоминаетсяТолькоВDesktop()
    {
        AssertPass(Protocol.ShouldNot().HaveDependencyOnAny("Avalonia"));
        AssertPass(Adapters.ShouldNot().HaveDependencyOnAny("Avalonia"));
        AssertPass(AdaptersClaude.ShouldNot().HaveDependencyOnAny("Avalonia"));
        AssertPass(AdaptersCodex.ShouldNot().HaveDependencyOnAny("Avalonia"));
        AssertPass(Supervisor.ShouldNot().HaveDependencyOnAny("Avalonia"));
        AssertPass(Client.ShouldNot().HaveDependencyOnAny("Avalonia"));
        AssertPass(Presentation.ShouldNot().HaveDependencyOnAny("Avalonia"));
    }

    /// <summary>Установка и обновление (задача 15): Velopack — пакет оболочки; Presentation знает лишь свой IUpdater.</summary>
    [Fact]
    public void Velopack_УпоминаетсяТолькоВDesktop()
    {
        AssertPass(Protocol.ShouldNot().HaveDependencyOnAny("Velopack"));
        AssertPass(Adapters.ShouldNot().HaveDependencyOnAny("Velopack"));
        AssertPass(AdaptersClaude.ShouldNot().HaveDependencyOnAny("Velopack"));
        AssertPass(AdaptersCodex.ShouldNot().HaveDependencyOnAny("Velopack"));
        AssertPass(Supervisor.ShouldNot().HaveDependencyOnAny("Velopack"));
        AssertPass(Client.ShouldNot().HaveDependencyOnAny("Velopack"));
        AssertPass(Presentation.ShouldNot().HaveDependencyOnAny("Velopack"));
    }

    private static Types Load(string dllName) => Types.InAssembly(Assembly.Load(dllName));

    private static void AssertPass(NetArchTest.Rules.ConditionList condition)
    {
        var result = condition.GetResult();
        Assert.True(result.IsSuccessful, "Запрещённые зависимости у типов: " + string.Join(", ", result.FailingTypeNames ?? []));
    }
}
