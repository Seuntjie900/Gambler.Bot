using Gambler.Bot.Classes.Charts;

namespace Gambler.Bot.Tests;

public class ChartRepaintGateTests
{
    [Fact]
    public void Data_added_while_visible_needs_no_forced_repaint()
    {
        var gate = new ChartRepaintGate();
        gate.DataChanged();

        Assert.False(gate.IsDirty);
        Assert.False(gate.VisibilityChanged(false));
        Assert.False(gate.VisibilityChanged(true));
        Assert.False(gate.IsRepaintPending);
    }

    [Fact]
    public void Hiding_and_showing_without_new_data_does_not_repaint()
    {
        var gate = new ChartRepaintGate();

        Assert.False(gate.VisibilityChanged(false));
        Assert.False(gate.VisibilityChanged(true));
        Assert.False(gate.IsRepaintPending);
    }

    [Fact]
    public void Data_added_while_hidden_repaints_once_when_shown()
    {
        var gate = new ChartRepaintGate();
        gate.VisibilityChanged(false);
        gate.DataChanged();
        gate.DataChanged();

        Assert.True(gate.IsDirty);
        Assert.True(gate.VisibilityChanged(true));
        Assert.False(gate.IsDirty);
        Assert.True(gate.IsRepaintPending);

        Assert.True(gate.TryStartAttempt());
        gate.Measured();
        Assert.False(gate.IsRepaintPending);
        Assert.False(gate.TryStartAttempt());

        // Hiding and showing again with nothing new does not repaint again.
        Assert.False(gate.VisibilityChanged(false));
        Assert.False(gate.VisibilityChanged(true));
    }

    [Fact]
    public void Never_attempts_a_repaint_while_hidden()
    {
        var gate = new ChartRepaintGate();
        gate.VisibilityChanged(false);
        gate.DataChanged();

        Assert.False(gate.TryStartAttempt());
        Assert.False(gate.IsRepaintPending);
    }

    [Fact]
    public void Repeating_the_same_visibility_does_not_start_a_second_repaint()
    {
        var gate = new ChartRepaintGate();
        gate.VisibilityChanged(false);
        gate.DataChanged();

        Assert.False(gate.VisibilityChanged(false));
        Assert.True(gate.VisibilityChanged(true));
        Assert.False(gate.VisibilityChanged(true));
    }

    [Fact]
    public void Retries_each_frame_until_measured_up_to_the_limit()
    {
        var gate = new ChartRepaintGate();
        gate.VisibilityChanged(false);
        gate.DataChanged();
        gate.VisibilityChanged(true);

        for (int i = 0; i < ChartRepaintGate.MaxAttempts; i++)
            Assert.True(gate.TryStartAttempt());
        Assert.False(gate.TryStartAttempt());
        Assert.False(gate.IsRepaintPending);
    }

    [Fact]
    public void Hiding_during_a_pending_repaint_stops_it_and_retries_on_next_show()
    {
        var gate = new ChartRepaintGate();
        gate.VisibilityChanged(false);
        gate.DataChanged();
        gate.VisibilityChanged(true);
        Assert.True(gate.TryStartAttempt());

        Assert.False(gate.VisibilityChanged(false));
        Assert.False(gate.IsRepaintPending);
        Assert.False(gate.TryStartAttempt());

        Assert.True(gate.VisibilityChanged(true));
        Assert.True(gate.TryStartAttempt());
    }

    [Fact]
    public void A_measure_while_hidden_keeps_the_chart_dirty()
    {
        var gate = new ChartRepaintGate();
        gate.VisibilityChanged(false);
        gate.DataChanged();
        gate.Measured();

        Assert.True(gate.IsDirty);
        Assert.True(gate.VisibilityChanged(true));
    }
}
