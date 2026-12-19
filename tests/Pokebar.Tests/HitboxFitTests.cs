using Pokebar.DesktopPet.Entities;

namespace Pokebar.Tests;

public class HitboxFitTests
{
    [Fact]
    public void SameFrameWidth_KeepsHitbox()
    {
        var (x, w) = BaseEntity.FitHitboxToFrame(4, 30, 40, 40);
        Assert.Equal(4, x);
        Assert.Equal(30, w);
    }

    [Fact]
    public void UnknownSourceWidth_KeepsHitbox()
    {
        var (x, w) = BaseEntity.FitHitboxToFrame(4, 30, 0, 40);
        Assert.Equal(4, x);
        Assert.Equal(30, w);
    }

    [Fact]
    public void WholeRowHitbox_BecomesCentered70PercentOfFrame()
    {
        // #794: hitbox medido na linha de 336 px, quadro real de 56 px
        var (x, w) = BaseEntity.FitHitboxToFrame(0, 336, 336, 56);
        Assert.Equal(56 * 0.7, w, 3);
        Assert.Equal((56 - 56 * 0.7) / 2, x, 3);
    }

    [Fact]
    public void PartialHitbox_IsRescaledToFrame()
    {
        var (x, w) = BaseEntity.FitHitboxToFrame(20, 80, 160, 40);
        Assert.Equal(5, x, 3);
        Assert.Equal(20, w, 3);
    }
}
