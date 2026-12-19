using System.Windows;
using Pokebar.DesktopPet.Services;

namespace Pokebar.Tests;

public class TaskbarGroundTests
{
    [Theory]
    [InlineData(1032, 48, 1074)] // 1080p, barra de 48 px
    [InlineData(1020, 60, 1072)] // DPI 125%
    public void BottomTaskbar_GroundIsInsideBar(double top, double height, double expected)
    {
        var t = new TaskbarService.TaskbarInfo { BoundsPx = new Rect(0, top, 1920, height), Position = TaskbarService.TaskbarPosition.Bottom };
        Assert.Equal(expected, t.GroundYPx);
    }
}
