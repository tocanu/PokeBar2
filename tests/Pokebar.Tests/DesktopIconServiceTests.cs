using System.IO;
using Pokebar.Core.Models;
using Pokebar.DesktopPet.Services;

namespace Pokebar.Tests;

public class DesktopIconServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pokebar-icon-tests-" + Guid.NewGuid().ToString("N"));
    private string LayoutFile => Path.Combine(_dir, "desktop_icon_layout.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Fact]
    public void LoadOrCreateReferenceLayout_NoFile_CapturesAndPersists()
    {
        var calls = 0;
        var layout = DesktopIconService.LoadOrCreateReferenceLayout(LayoutFile, () =>
        {
            calls++;
            return new Dictionary<string, (int X, int Y)> { ["Lixeira"] = (10, 20) };
        });

        Assert.Equal(1, calls);
        Assert.Equal((10, 20), layout["Lixeira"]);
        Assert.True(File.Exists(LayoutFile));
    }

    [Fact]
    public void LoadOrCreateReferenceLayout_FileExists_KeepsOriginalAndDoesNotOverwrite()
    {
        DesktopIconService.LoadOrCreateReferenceLayout(LayoutFile,
            () => new Dictionary<string, (int X, int Y)> { ["Lixeira"] = (10, 20) });
        var before = File.ReadAllText(LayoutFile);

        // Segunda abertura: o pet já tinha movido o ícone; isso não pode virar o "original"
        var calls = 0;
        var layout = DesktopIconService.LoadOrCreateReferenceLayout(LayoutFile, () =>
        {
            calls++;
            return new Dictionary<string, (int X, int Y)> { ["Lixeira"] = (500, 20) };
        });

        Assert.Equal(0, calls);
        Assert.Equal((10, 20), layout["Lixeira"]);
        Assert.Equal(before, File.ReadAllText(LayoutFile));
    }

    [Fact]
    public void Dispose_ClearsEventSubscriptions_AndIsIdempotent()
    {
        var svc = new DesktopIconService(new DesktopIconConfig());
        var fired = 0;
        svc.PlayEnded += () => fired++;
        svc.Dispose();
        svc.Dispose();
        Assert.Equal(0, svc.SubscriberCountForTest);
    }
}
