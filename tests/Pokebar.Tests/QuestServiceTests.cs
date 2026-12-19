using System;
using System.Linq;
using Pokebar.Core.Models;
using Pokebar.DesktopPet.Services;
using Xunit;

namespace Pokebar.Tests;

public class QuestServiceTests
{
    private static QuestConfig Config() => new QuestConfig { Enabled = true, DailyQuestsEnabled = true };

    [Fact]
    public void CheckDailyReset_SameLocalDayLateEvening_DoesNotRegenerate()
    {
        var now = new DateTime(2026, 12, 19, 10, 0, 0);
        var svc = new QuestService(Config(), () => now);
        svc.EnsureInitialQuests();
        var ids = svc.DailyQuestIds.ToList();
        Assert.NotEmpty(ids);

        now = new DateTime(2026, 12, 19, 22, 30, 0);
        svc.CheckDailyReset();

        Assert.Equal(ids, svc.DailyQuestIds);
    }

    [Fact]
    public void CheckDailyReset_NextLocalDay_Regenerates()
    {
        var now = new DateTime(2026, 12, 19, 22, 0, 0);
        var svc = new QuestService(Config(), () => now);
        svc.EnsureInitialQuests();

        now = new DateTime(2026, 12, 20, 0, 5, 0);
        svc.CheckDailyReset();

        Assert.Equal(new DateTime(2026, 12, 20), svc.LastDailyGeneratedDate!.Value.Date);
    }

    [Fact]
    public void CheckDailyReset_ClaimedYesterday_KeepsStreak()
    {
        var now = new DateTime(2026, 12, 20, 9, 0, 0);
        var svc = new QuestService(Config(), () => now);
        svc.RestoreFromSave(new SaveData
        {
            DailyStreak = 3,
            LastDailyDate = new DateTime(2026, 12, 19, 21, 0, 0),
            LastDailyGeneratedDate = new DateTime(2026, 12, 19, 8, 0, 0)
        });

        svc.CheckDailyReset();

        Assert.Equal(3, svc.DailyStreak);
    }
}
