using Pokebar.Core.Models;
using Pokebar.DesktopPet.Mischief;

namespace Pokebar.Tests;

public class MouseStealControllerTests
{
    private static readonly MischiefConfig On = new() { MouseStealEnabled = true };

    private static MouseStealInput In(double cx = 100, double cy = 0, bool onTaskbar = true,
        bool clicked = false, bool blocked = false) =>
        new() { CursorX = cx, CursorY = cy, PetX = 0, PetY = 0, CursorOnPetTaskbar = onTaskbar, UserClicked = clicked, Blocked = blocked };

    private static MouseStealInput Far() => In(cx: 1000);

    private static MouseStealController Win(MischiefConfig? cfg = null) => new(cfg ?? On, () => 0.0);

    // entra na zona e ganha o sorteio
    private static (double X, double Y)? Steal(MouseStealController c) { c.Update(0.016, Far()); return c.Update(0.016, In()); }

    [Fact]
    public void Disabled_NeverSteals()
    {
        var c = new MouseStealController(new MischiefConfig(), () => 0.0);
        c.Update(0.016, Far());
        Assert.Null(c.Update(0.016, In()));
        Assert.Equal(MouseStealState.Idle, c.State);
    }

    [Fact]
    public void CursorEntersZone_WinsRoll_StartsStealing()
    {
        var c = Win();
        var t = Steal(c);
        Assert.Equal(MouseStealState.Stealing, c.State);
        Assert.NotNull(t);
        Assert.True(t!.Value.X < 100); // puxa em direcao ao pet (x=0)
    }

    [Fact]
    public void RollOncePerEntry()
    {
        int calls = 0;
        var c = new MouseStealController(On, () => { calls++; return 0.99; });
        c.Update(0.016, Far());
        for (int i = 0; i < 100; i++) c.Update(0.016, In());
        Assert.Equal(1, calls);
        Assert.Equal(MouseStealState.Idle, c.State);
        c.Update(0.016, Far());
        c.Update(0.016, In());
        Assert.Equal(2, calls);
    }

    [Fact]
    public void UserFightsBack_ReleasesAndCoolsDown()
    {
        var c = Win();
        var t = Steal(c)!.Value;
        var r = c.Update(0.016, In(cx: t.X + 100, cy: t.Y));
        Assert.Null(r);
        Assert.Equal(MouseStealState.Cooldown, c.State);
    }

    [Fact]
    public void Click_Releases()
    {
        var c = Win();
        var t = Steal(c)!.Value;
        Assert.Null(c.Update(0.016, In(cx: t.X, cy: t.Y, clicked: true)));
        Assert.Equal(MouseStealState.Cooldown, c.State);
    }

    [Fact]
    public void Blocked_ReleasesImmediately()
    {
        var c = Win();
        var t = Steal(c)!.Value;
        Assert.Null(c.Update(0.016, In(cx: t.X, cy: t.Y, blocked: true)));
        Assert.Equal(MouseStealState.Cooldown, c.State);
    }

    [Fact]
    public void Duration_Expires()
    {
        var c = Win();
        var t = Steal(c)!.Value;
        Assert.Null(c.Update(2.0, In(cx: t.X, cy: t.Y)));
        Assert.Equal(MouseStealState.Cooldown, c.State);
    }

    [Fact]
    public void Cooldown_ThenIdleAgain()
    {
        var c = Win();
        var t = Steal(c)!.Value;
        c.Update(0.016, In(cx: t.X, cy: t.Y, clicked: true));
        Assert.Equal(MouseStealState.Cooldown, c.State);
        // durante o cooldown nunca rouba
        Assert.Null(c.Update(10, Far()));
        Assert.Null(c.Update(10, In()));
        Assert.Equal(MouseStealState.Cooldown, c.State);
        c.Update(100, Far());
        Assert.Equal(MouseStealState.Idle, c.State);
        Assert.NotNull(c.Update(0.016, In()));
        Assert.Equal(MouseStealState.Stealing, c.State);
    }

    [Fact]
    public void CursorOnOtherTaskbar_NeverTriggers()
    {
        var c = Win();
        c.Update(0.016, Far());
        Assert.Null(c.Update(0.016, In(onTaskbar: false)));
        Assert.Equal(MouseStealState.Idle, c.State);
    }

    [Fact]
    public void Cancel_GoesToCooldown()
    {
        var c = Win();
        Steal(c);
        c.Cancel();
        Assert.Equal(MouseStealState.Cooldown, c.State);
    }

    [Fact]
    public void Pull_IsSmooth_AndReachesPet()
    {
        var c = Win();
        var prev = Steal(c)!.Value;
        Assert.True(Math.Abs(prev.X - 100) < 5, "primeiro quadro não pode dar tranco");
        double maxStep = 0;
        for (int f = 0; f < 90; f++) // 1,44 s a 60 fps
        {
            var cur = c.Update(0.016, In(cx: Math.Round(prev.X), cy: Math.Round(prev.Y)));
            if (cur is null) break;
            maxStep = Math.Max(maxStep, Math.Abs(cur.Value.X - prev.X));
            prev = cur.Value;
        }
        Assert.True(maxStep <= MouseStealController.MaxPullSpeedPx * 0.016 + 0.5, $"passo {maxStep}");
        Assert.True(Math.Abs(prev.X) < 10, $"terminou em {prev.X}");
    }
}
