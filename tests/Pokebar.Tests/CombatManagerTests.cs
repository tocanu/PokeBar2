using Pokebar.Core.Models;
using Pokebar.DesktopPet.Combat;
using Pokebar.DesktopPet.Entities;

namespace Pokebar.Tests;

public class CombatManagerTests
{
    private static (CombatManager mgr, PlayerPet p, EnemyPet e) Setup()
    {
        var cfg = new CombatConfig();
        return (new CombatManager(cfg), new PlayerPet(25), new EnemyPet(19, seed: 1));
    }

    [Fact]
    public void Update_ActiveFight_ResolvesEvenWhenNewFightsBlocked()
    {
        var (mgr, p, e) = Setup();
        var cfg = new CombatConfig();
        var ended = 0;
        mgr.BattleEnded += _ => ended++;
        mgr.StartCombatForTest(p, e);
        Assert.True(mgr.IsActive);

        var total = cfg.RoundDurationSeconds * cfg.RoundsPerFight;
        for (double t = 0; t < total + 1; t += 0.1)
            mgr.Update(0.1, p, new[] { e }, allowNewFights: false);

        Assert.False(mgr.IsActive);
        Assert.Equal(1, ended);
    }

    [Fact]
    public void Update_NewFightsBlocked_DoesNotStartFight()
    {
        var (mgr, p, e) = Setup();
        mgr.Update(0.016, p, new[] { e }, allowNewFights: false);
        Assert.False(mgr.IsActive);
    }
}
