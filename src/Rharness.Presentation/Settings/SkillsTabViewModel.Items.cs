using Rharness.Protocol;

namespace Rharness.Presentation.Settings;

/// <summary>Установка навыка из индекса (<c>skills/install</c>) и «Мои» (<c>skills/list</c> слиянием): карточки, отметки «установлен» в индексе.</summary>
public sealed partial class SkillsTabViewModel
{
    public async Task InstallAsync(SkillRegistryItemViewModel item)
    {
        if (item.IsInstalled || item.IsInstalling)
        {
            return;
        }

        item.Error = null;
        item.IsInstalling = true;
        try
        {
            var info = await _client.Skills.InstallAsync(item.Id).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                Upsert(info);
                item.IsInstalled = true;
                RaiseChanged();
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => item.Error = ErrorText.Describe(e));
        }
        finally
        {
            _dispatcher.Post(() => item.IsInstalling = false);
        }
    }

    private void ApplySkills(IReadOnlyList<SkillInfo> skills)
    {
        foreach (var gone in Skills.Where(item => skills.All(info => info.Id != item.Id)).ToList())
        {
            Skills.Remove(gone);
        }

        foreach (var info in skills)
        {
            Upsert(info);
        }

        UpdateInstalled();
        RaiseChanged(nameof(HasSkills));
    }

    private void Upsert(SkillInfo info)
    {
        var item = Skills.FirstOrDefault(candidate => candidate.Id == info.Id);
        if (item is null)
        {
            Skills.Add(new SkillItemViewModel(info, this));
        }
        else
        {
            item.Apply(info);
        }

        RaiseChanged(nameof(HasSkills));
    }

    private void UpdateInstalled()
    {
        var ids = Skills.Select(skill => skill.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var item in Registry)
        {
            item.IsInstalled = ids.Contains(item.Id);
        }
    }

    /// <summary>Вкл/выкл: включённый навык распаковывается и подаётся сессиям, выключенный остаётся архивом; ошибка — во вкладке.</summary>
    public async Task ToggleAsync(SkillItemViewModel item)
    {
        item.IsBusy = true;
        try
        {
            var info = await _client.Skills.ToggleAsync(item.Id, !item.IsEnabled).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                item.Apply(info);
                RaiseChanged();
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Fail(e));
        }
        finally
        {
            _dispatcher.Post(() => item.IsBusy = false);
        }
    }

    public async Task RemoveAsync(SkillItemViewModel item)
    {
        item.IsBusy = true;
        try
        {
            await _client.Skills.RemoveAsync(item.Id).ConfigureAwait(false);
            _dispatcher.Post(() =>
            {
                Skills.Remove(item);
                UpdateInstalled();
                RaiseChanged();
            });
        }
        catch (Exception e)
        {
            _dispatcher.Post(() => Fail(e));
        }
        finally
        {
            _dispatcher.Post(() => item.IsBusy = false);
        }
    }
}
