using Avalonia.Controls;
using Rharness.Desktop.Controls;

namespace Rharness.Desktop.Tests;

/// <summary>
/// Бегущая полоса не анимируется, когда не видна (сам контроль или любой предок): анимация темы Fluent идёт по
/// псевдоклассу :indeterminate независимо от видимости и держит таймер рендера — в простое окно перерисовывало
/// кадры вхолостую (~33 % ядра). ProgressBar шаблона завязан на IsRunning.
/// </summary>
public sealed class ProgressLineTests : HeadlessTest
{
    [Fact]
    public async Task Indeterminate_runs_only_while_effectively_visible()
    {
        await OnUiAsync(() =>
        {
            var line = new ProgressLine { IsIndeterminate = true };
            var panel = new Panel { Children = { line } };
            var window = new Window { Width = 600, Height = 400, Content = panel };
            window.Show();
            try
            {
                window.UpdateLayout();
                var bar = line.Find<ProgressBar>()!;
                Assert.True(line.IsRunning);
                Assert.True(bar.IsIndeterminate);

                panel.IsVisible = false; // скрыли предка — сам line остаётся IsVisible
                Assert.True(line.IsVisible);
                Assert.False(line.IsRunning);
                Assert.False(bar.IsIndeterminate);

                panel.IsVisible = true;
                Assert.True(bar.IsIndeterminate);

                line.IsVisible = false;
                Assert.False(bar.IsIndeterminate);
                line.IsVisible = true;
                Assert.True(bar.IsIndeterminate);

                line.IsIndeterminate = false;
                Assert.False(bar.IsIndeterminate);
            }
            finally
            {
                window.Close();
            }

            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task Attached_into_hidden_parent_starts_stopped_and_retracks_after_detach()
    {
        await OnUiAsync(() =>
        {
            var line = new ProgressLine { IsIndeterminate = true };
            var hidden = new Panel { IsVisible = false, Children = { line } };
            var visible = new Panel();
            var window = new Window { Width = 600, Height = 400, Content = new Panel { Children = { hidden, visible } } };
            window.Show();
            try
            {
                window.UpdateLayout();
                Assert.False(line.IsRunning);

                hidden.Children.Remove(line);
                Assert.False(line.IsRunning); // вне дерева — не бежит
                visible.Children.Add(line); // переподключили к видимому предку — подписки пересобрались
                Assert.True(line.IsRunning);
                visible.IsVisible = false;
                Assert.False(line.IsRunning);

                visible.Children.Remove(line);
                hidden.Children.Add(line); // в скрытый — снова стоит
                Assert.False(line.IsRunning);
                hidden.IsVisible = true;
                Assert.True(line.IsRunning);
            }
            finally
            {
                window.Close();
            }

            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task Determinate_line_never_runs()
    {
        await OnUiAsync(() =>
        {
            var line = new ProgressLine { Percent = 40 };
            var window = new Window { Width = 600, Height = 400, Content = line };
            window.Show();
            try
            {
                window.UpdateLayout();
                Assert.False(line.IsRunning);
                Assert.False(line.Find<ProgressBar>()!.IsIndeterminate);
            }
            finally
            {
                window.Close();
            }

            return Task.CompletedTask;
        });
    }
}
