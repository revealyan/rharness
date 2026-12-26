using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Tests.Host;

/// <summary>Ключи командной строки (R0.5b): child без аргументов; <c>--standalone</c>, <c>--pipe</c>, <c>--idle-timeout</c>; негодные значения — ошибка запуска.</summary>
public class SupervisorArgumentsTests
{
    [Fact]
    public void БезАргументов_ChildРежим_ПайпОдинНаПользователя()
    {
        var arguments = SupervisorArguments.Parse([]);
        Assert.False(arguments.Standalone);
        Assert.StartsWith(SupervisorPipeName.Prefix, arguments.EffectivePipeName);
        if (OperatingSystem.IsWindows())
        {
            Assert.Contains("S-1-5-", arguments.EffectivePipeName); // SID текущего пользователя
        }

        Assert.Equal(TimeSpan.FromMinutes(30), arguments.IdleTimeout);
    }

    [Fact]
    public void Standalone_ИмяПайпаИТаймаут_Разобраны()
    {
        var arguments = SupervisorArguments.Parse(["--standalone", "--pipe", "rharness-tests-abc", "--idle-timeout", "0.2", "--root", "C:/r"]);
        Assert.True(arguments.Standalone);
        Assert.Equal(("rharness-tests-abc", TimeSpan.FromSeconds(12)), (arguments.EffectivePipeName, arguments.IdleTimeout));
        Assert.Equal("C:/r", arguments.Root);
    }

    [Fact]
    public void ПеременнаяОкруженияПереопределяетИмя_НегоднаяЗначениеОшибка_ЯвноеИмяВажнее()
    {
        var saved = Environment.GetEnvironmentVariable(SupervisorPipeName.OverrideVariable);
        try
        {
            Environment.SetEnvironmentVariable(SupervisorPipeName.OverrideVariable, "rharness-tests-env");
            Assert.Equal("rharness-tests-env", SupervisorArguments.Parse(["--standalone"]).EffectivePipeName);
            Assert.Equal("explicit", SupervisorArguments.Parse(["--standalone", "--pipe", "explicit"]).EffectivePipeName);

            Environment.SetEnvironmentVariable(SupervisorPipeName.OverrideVariable, "a\\b"); // не тихой откат на пользовательский пайп
            Assert.Throws<ArgumentException>(() => SupervisorArguments.Parse(["--standalone"]).EffectivePipeName);
        }
        finally
        {
            Environment.SetEnvironmentVariable(SupervisorPipeName.OverrideVariable, saved);
        }
    }

    [Theory]
    [InlineData("--pipe")]
    [InlineData("--pipe", "a\\b")]
    [InlineData("--idle-timeout", "0")]
    [InlineData("--idle-timeout", "-1")]
    [InlineData("--idle-timeout", "abc")]
    [InlineData("--unknown")]
    public void НегодныеЗначения_ОшибкаЗапуска(params string[] args)
    {
        Assert.Throws<ArgumentException>(() => SupervisorArguments.Parse(args));
    }
}
