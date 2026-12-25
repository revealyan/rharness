using Rharness.Presentation;
using Rharness.Presentation.Session;

namespace Rharness.Presentation.Tests;

/// <summary>«Normal ▾» (feature 10.3): режим хранится в сессии и влияет только на видимость размышлений.</summary>
public partial class SessionViewModelTests
{
    [Fact]
    public void РежимТранскрипта_ТриПункта_НормалПрячетРазмышления_ThinkingИVerboseПоказывают()
    {
        var session = new SessionViewModel(null!, SynchronousDispatcher.Instance);
        ChoiceChipViewModel chip = session.Mode;
        Assert.Equal(["Normal", "Thinking", "Verbose"], chip.Options.Select(option => option.Value).ToArray());
        Assert.Equal(("Normal", false), (chip.SelectedValue, session.ShowsThinking));

        var raised = 0;
        session.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SessionViewModel.ShowsThinking))
            {
                raised++;
            }
        };

        chip.SelectedValue = "Thinking"; // как в контроле
        Assert.True(session.ShowsThinking);
        session.Mode.SelectedValue = "Verbose";
        Assert.True(session.ShowsThinking);
        session.Mode.SelectedValue = "Normal";
        Assert.False(session.ShowsThinking);
        Assert.Equal(3, raised);
        Assert.Equal(TranscriptMode.Normal, session.Mode.Selected!.Value);
    }
}
