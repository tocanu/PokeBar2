using System.Windows;
using Pokebar.DesktopPet;
using Pokebar.DesktopPet.Services;

namespace Pokebar.Tests;

public class MainWindowHelpersTests
{
    private static TaskbarService.TaskbarInfo Tb(double left, double width, double groundY) => new()
    {
        BoundsPx = new Rect(left, groundY - 40, width, 40),
        MonitorBoundsPx = new Rect(left, 0, width, groundY),
    };

    [Fact]
    public void FindLandingTaskbar_ReturnsTaskbarUnderX()
    {
        var a = Tb(0, 1920, 1080);
        var b = Tb(1920, 2560, 1440);
        Assert.Same(b, MainWindow.FindLandingTaskbar(new[] { a, b }, 2500));
        Assert.Same(a, MainWindow.FindLandingTaskbar(new[] { a, b }, 100));
    }

    [Fact]
    public void FindLandingTaskbar_NoTaskbarUnderX_ReturnsNearest()
    {
        var a = Tb(0, 1920, 1080);
        var b = Tb(2000, 1920, 1080);
        Assert.Same(b, MainWindow.FindLandingTaskbar(new[] { a, b }, 1990));
        Assert.Same(a, MainWindow.FindLandingTaskbar(new[] { a, b }, -300));
        Assert.Same(b, MainWindow.FindLandingTaskbar(new[] { a, b }, 9000));
    }

    [Fact]
    public void FindLandingTaskbar_Empty_ReturnsNull()
    {
        Assert.Null(MainWindow.FindLandingTaskbar(Array.Empty<TaskbarService.TaskbarInfo>(), 10));
    }

    [Fact]
    public void IsDue_RespectsInterval()
    {
        var t0 = new DateTime(2026, 1, 1, 12, 0, 0);
        Assert.True(MainWindow.IsDue(t0, DateTime.MinValue, 1000));
        Assert.False(MainWindow.IsDue(t0.AddMilliseconds(999), t0, 1000));
        Assert.True(MainWindow.IsDue(t0.AddMilliseconds(1000), t0, 1000));
        // Relógio voltou (ajuste de horário): não trava para sempre
        Assert.True(MainWindow.IsDue(t0.AddMinutes(-5), t0, 1000));
    }
}
