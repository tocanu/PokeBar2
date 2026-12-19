using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Pokebar.DesktopPet.Animation;
using Xunit;

namespace Pokebar.Tests;

public class SpriteLoaderCacheTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pokebar-sl-" + Guid.NewGuid().ToString("N"));

    public SpriteLoaderCacheTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    private string MakePng(string name)
    {
        var path = Path.Combine(_dir, name);
        var pixels = new byte[4 * 4 * 4];
        var src = BitmapSource.Create(4, 4, 96, 96, PixelFormats.Bgra32, null, pixels, 16);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(src));
        using var fs = File.Create(path);
        enc.Save(fs);
        return path;
    }

    private SpriteLoader NewLoader() => new(Path.Combine(_dir, "none.json"), _dir);

    [Fact]
    public void EvictDex_RemovesOnlyThatDex()
    {
        var loader = NewLoader();
        var a1 = MakePng("a1.png");
        var a2 = MakePng("a2.png");
        var b1 = MakePng("b1.png");
        loader.LoadBitmapForTests(a1, 25);
        loader.LoadBitmapForTests(a2, 25);
        loader.LoadBitmapForTests(b1, 4);
        Assert.Equal(3, loader.BitmapCacheCount);

        loader.EvictDex(25);

        Assert.Equal(1, loader.BitmapCacheCount);
        // dex 4 continua em cache: recarregar devolve a mesma instancia
        var again = loader.LoadBitmapForTests(b1, 4);
        Assert.Equal(1, loader.BitmapCacheCount);
        Assert.True(again.IsFrozen);
    }

    [Fact]
    public void LoadBitmap_ConcurrentAccess_IsSafe()
    {
        var loader = NewLoader();
        var paths = Enumerable.Range(0, 20).Select(i => MakePng($"p{i}.png")).ToArray();
        Parallel.For(0, 400, i =>
        {
            var idx = i % paths.Length;
            var bmp = loader.LoadBitmapForTests(paths[idx], idx % 5);
            Assert.True(bmp.IsFrozen);
            if (i % 50 == 0) loader.EvictDex(idx % 5);
        });
        Assert.True(loader.BitmapCacheCount <= paths.Length);
    }
}
