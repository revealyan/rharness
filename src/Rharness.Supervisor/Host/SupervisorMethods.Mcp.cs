using Rharness.Protocol;
using Rharness.Supervisor.Mcp;

namespace Rharness.Supervisor.Host;

/// <summary>
/// Регистрация <c>mcp/*</c> в реестре методов (R0.8b, раздел 12 протокола): блок <see cref="McpMethods"/> подключён —
/// настоящие обработчики; не подключён — методы известны, но отвечают NOT_SUPPORTED.
/// </summary>
public static partial class SupervisorMethods
{
    public static readonly string[] McpMethodNames =
    [
        Methods.McpRegistry, Methods.McpList, Methods.McpAdd, Methods.McpUpdate, Methods.McpRemove, Methods.McpToggle,
    ];

    public static void RegisterMcp(this MethodRouter router, McpMethods mcp)
    {
        router.Register<McpRegistryParams, McpRegistryResult>(Methods.McpRegistry, mcp.RegistryAsync);
        router.Register<EmptyResult, McpListResult>(Methods.McpList, mcp.ListAsync);
        router.Register<McpAddParams, McpServerInfo>(Methods.McpAdd, mcp.AddAsync);
        router.Register<McpUpdateParams, McpServerInfo>(Methods.McpUpdate, mcp.UpdateAsync);
        router.Register<McpIdParams, EmptyResult>(Methods.McpRemove, mcp.RemoveAsync);
        router.Register<McpToggleParams, McpServerInfo>(Methods.McpToggle, mcp.ToggleAsync);
    }

    public static void RegisterMcpStubs(this MethodRouter router)
    {
        foreach (var method in McpMethodNames)
        {
            router.RegisterNotSupported(method);
        }
    }
}
