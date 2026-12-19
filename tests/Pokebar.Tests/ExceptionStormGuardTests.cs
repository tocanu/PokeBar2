using Pokebar.Core.Diagnostics;

namespace Pokebar.Tests;

public class ExceptionStormGuardTests
{
    private static readonly DateTime T0 = new(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void FirstError_ShowsDialog()
    {
        var guard = new ExceptionStormGuard();
        Assert.Equal(StormVerdict.ShowDialog, guard.Record(T0));
    }

    [Fact]
    public void SecondErrorWhileDialogOpen_Suppressed()
    {
        var guard = new ExceptionStormGuard();
        guard.Record(T0);
        Assert.Equal(StormVerdict.Suppress, guard.Record(T0.AddMilliseconds(16)));
    }

    [Fact]
    public void FiveErrorsWithinTenSeconds_Shutdown()
    {
        var guard = new ExceptionStormGuard();
        StormVerdict last = default;
        for (int i = 0; i < 5; i++)
            last = guard.Record(T0.AddSeconds(i));
        Assert.Equal(StormVerdict.Shutdown, last);
    }

    [Fact]
    public void ErrorsSpreadOverMinutes_NeverShutdown()
    {
        var guard = new ExceptionStormGuard();
        for (int i = 0; i < 10; i++)
        {
            var verdict = guard.Record(T0.AddSeconds(30 * i));
            Assert.NotEqual(StormVerdict.Shutdown, verdict);
            guard.DialogClosed();
        }
    }
}
