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

    [Theory]
    // player vinha da direita andando p/ esquerda, inimigo da esquerda p/ direita; centros já se cruzaram
    [InlineData(100, -40, 110, 30, false)]
    // player vinha da esquerda andando p/ direita; centros já se cruzaram
    [InlineData(110, 40, 100, -30, true)]
    // inimigo alcança o player por trás (ambos p/ direita, inimigo mais rápido, vindo da esquerda)
    [InlineData(100, 20, 105, 60, false)]
    // ambos parados: decide pela posição
    [InlineData(100, 0, 200, 0, true)]
    public void StartCombat_KeepsSidesFromApproach(double px, double pv, double ex, double ev, bool playerOnLeft)
    {
        var (mgr, p, e) = Setup();
        p.X = px; p.VelocityX = pv;
        e.X = ex; e.VelocityX = ev;

        mgr.StartCombatForTest(p, e);

        Assert.Equal(playerOnLeft, p.X < e.X);
        Assert.Equal(playerOnLeft, p.FacingRight);
        Assert.Equal(!playerOnLeft, e.FacingRight);
    }

    [Fact]
    public void Update_NewFightsBlocked_DoesNotStartFight()
    {
        var (mgr, p, e) = Setup();
        mgr.Update(0.016, p, new[] { e }, allowNewFights: false);
        Assert.False(mgr.IsActive);
    }
}
