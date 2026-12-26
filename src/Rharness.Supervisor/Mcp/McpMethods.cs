using Rharness.Protocol;
using Rharness.Supervisor.Host;

namespace Rharness.Supervisor.Mcp;

/// <summary>
/// Обработчики <c>mcp/*</c>: прокси публичного реестра, свой реестр (SQLite + секреты), пересборка <c>mcp\config.json</c>
/// после каждого изменения (<paramref name="onChange"/>). Секреты в ответах — масками (<see cref="McpSecrets.Mask"/>).
/// </summary>
public sealed class McpMethods(McpRegistryClient registry, McpServerStore store, McpSecrets secrets, Action onChange)
{
    public Task<McpRegistryResult> RegistryAsync(McpRegistryParams parms, CancellationToken ct) =>
        registry.SearchAsync(parms.Query, parms.Cursor, ct);

    public Task<McpListResult> ListAsync(EmptyResult _, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(new McpListResult(store.List().Select(ToInfo).ToArray()));
    }

    public async Task<McpServerInfo> AddAsync(McpAddParams parms, CancellationToken ct)
    {
        var name = RequireName(parms.Name);
        if (store.FindByName(name) is not null)
        {
            throw RegistryErrors.InvalidSpec("nameTaken", "name", name);
        }

        McpSpecDocument spec;
        McpSecretBlob blob;
        if (parms.Spec is { } manual)
        {
            spec = McpSpecFactory.Manual(name, manual);
            blob = new McpSecretBlob(manual.Env, manual.Headers);
        }
        else if (parms.RegistryId is { } registryId)
        {
            var entry = await registry.GetAsync(registryId, parms.RegistryVersion ?? "latest", ct);
            (spec, blob) = McpSpecFactory.FromRegistry(entry, parms.Env, parms.Headers);
        }
        else
        {
            throw RegistryErrors.Missing("spec");
        }

        var record = new McpServerRecord(McpIds.New(), name, spec, Enabled: true, DateTime.UtcNow);
        store.Add(record);
        secrets.Set(record.Id, blob);
        onChange();
        return ToInfo(record, blob);
    }

    public Task<McpServerInfo> UpdateAsync(McpUpdateParams parms, CancellationToken ct) => Task.FromResult(Update(parms));

    public Task<EmptyResult> RemoveAsync(McpIdParams parms, CancellationToken ct)
    {
        var record = Require(parms.Id);
        store.Remove(record.Id);
        secrets.Delete(record.Id);
        onChange();
        return Task.FromResult(new EmptyResult());
    }

    public Task<McpServerInfo> ToggleAsync(McpToggleParams parms, CancellationToken ct)
    {
        var record = Require(parms.Id);
        if (parms.Enabled is not { } enabled)
        {
            throw RegistryErrors.Missing("enabled");
        }

        store.SetEnabled(record.Id, enabled);
        onChange();
        return Task.FromResult(ToInfo(record with { Enabled = enabled }, secrets.Get(record.Id)));
    }

    private McpServerInfo Update(McpUpdateParams parms)
    {
        var record = Require(parms.Id);
        var name = parms.Name is null ? record.Name : RequireName(parms.Name);
        if (!string.Equals(name, record.Name, StringComparison.Ordinal) && store.FindByName(name) is not null)
        {
            throw RegistryErrors.InvalidSpec("nameTaken", "name", name);
        }

        var spec = record.Spec;
        var blob = secrets.Get(record.Id);
        if (parms.Spec is { } manual)
        {
            // редактирование вручную: транспорт/команда/url новые, происхождение (реестр) сохраняем; секреты заменяются целиком
            var rebuilt = McpSpecFactory.Manual(name, manual);
            spec = rebuilt with { Source = record.Spec.Source, RegistryId = record.Spec.RegistryId, RegistryVersion = record.Spec.RegistryVersion };
            blob = new McpSecretBlob(manual.Env, manual.Headers);
            secrets.Set(record.Id, blob);
        }

        if (spec != record.Spec || name != record.Name)
        {
            record = record with { Name = name, Spec = spec };
            store.Update(record);
            onChange();
        }

        return ToInfo(record, blob);
    }

    private McpServerRecord Require(string? id) =>
        store.Get(RegistryErrors.Require(id, "id")) ?? throw RegistryErrors.NotFound(id!, RegistryErrors.McpServer);

    private static string RequireName(string? name)
    {
        if (string.IsNullOrEmpty(name))
        {
            throw RegistryErrors.Missing("name");
        }

        return McpIds.IsValidName(name) ? name : throw new RpcException(HostErrors.InvalidParams("name", "invalid"));
    }

    /// <summary>Env — только у stdio, headers — только у удалённых; значения масками.</summary>
    private McpServerInfo ToInfo(McpServerRecord record) => ToInfo(record, secrets.Get(record.Id));

    private static McpServerInfo ToInfo(McpServerRecord record, McpSecretBlob blob) => new(
        record.Id,
        record.Name,
        record.Spec.Transport,
        record.Enabled,
        record.Spec.Source,
        record.Spec.Command,
        record.Spec.Args,
        record.Spec.Transport == McpTransport.Stdio ? McpSecrets.Mask(blob.Env) : null,
        record.Spec.Url,
        record.Spec.Transport == McpTransport.Stdio ? null : McpSecrets.Mask(blob.Headers));
}
