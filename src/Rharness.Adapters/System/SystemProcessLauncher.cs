namespace Rharness.Adapters;

/// <summary>Завод настоящих процессов — системная реализация шва адаптера.</summary>
public sealed class SystemProcessLauncher : IProcessLauncher
{
    public IHarnessProcess Launch(ProcessStart start) => SystemHarnessProcess.Start(start);
}
