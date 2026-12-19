using Pokebar.Core.Models;
using Pokebar.DesktopPet.Mischief;

namespace Pokebar.Tests;

public class TaskbarCarryControllerTests
{
    private static readonly TaskbarButtonInfo Btn = new("Btn", 500, 1040, 40, 40); // centro X = 520

    private static TaskbarCarryController Make(double dist = 250, double speed = 40)
        => new(new MischiefConfig { TaskbarCarryDistancePx = dist, TaskbarCarryWalkSpeed = speed });

    [Fact]
    public void TryStart_GoesToWalkingToButton()
    {
        var c = Make();
        Assert.True(c.TryStart(100, Btn, 1));
        Assert.Equal(TaskbarCarryPhase.WalkingToButton, c.Phase);
        var f = c.Update(0.016, false);
        Assert.Equal(520, f.PetTargetX);
        Assert.False(f.ShowOverlay);
    }

    [Fact]
    public void TryStart_WhileBusy_ReturnsFalse()
    {
        var c = Make();
        Assert.True(c.TryStart(100, Btn, 1));
        Assert.False(c.TryStart(100, Btn, 1));
    }

    [Fact]
    public void FullCycle_EndsAtOriginalXAndHidesOverlay()
    {
        var c = Make(100, 200);
        c.TryStart(100, Btn, 1);
        TaskbarCarryFrame last = default;
        bool sawOverlay = false;
        for (int i = 0; i < 5000 && !last.Finished; i++)
        {
            last = c.Update(0.016, false);
            sawOverlay |= last.ShowOverlay;
        }
        Assert.True(last.Finished);
        Assert.False(last.ShowOverlay);
        Assert.True(sawOverlay);
        Assert.Equal(TaskbarCarryPhase.Idle, c.Phase);
    }

    [Fact]
    public void CarryDistance_RespectsConfig()
    {
        var c = Make(150, 300);
        c.TryStart(520, Btn, -1);
        double maxDist = 0;
        for (int i = 0; i < 5000; i++)
        {
            var f = c.Update(0.016, false);
            if (f.ShowOverlay && f.OverlayX is double x) maxDist = Math.Max(maxDist, Math.Abs(x - 520));
            if (f.Finished) break;
        }
        Assert.InRange(maxDist, 149, 151);
    }

    [Fact]
    public void Blocked_EndsImmediatelyAndHides()
    {
        var c = Make();
        c.TryStart(100, Btn, 1);
        c.Update(0.016, false);
        var f = c.Update(0.016, true);
        Assert.True(f.Finished);
        Assert.False(f.ShowOverlay);
        Assert.Equal(TaskbarCarryPhase.Idle, c.Phase);
    }
}
