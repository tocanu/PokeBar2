using System;
using System.IO;
using Pokebar.Core.Models;
using Pokebar.Core.Serialization;
using Xunit;

namespace Pokebar.Tests;

public class SafeFileTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pokebar-safefile-" + Guid.NewGuid().ToString("N"));

    public SafeFileTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }

    [Fact]
    public void WriteAllTextAtomic_CreatesAndOverwrites()
    {
        var path = Path.Combine(_dir, "a.json");
        SafeFile.WriteAllTextAtomic(path, "um");
        Assert.Equal("um", File.ReadAllText(path));
        SafeFile.WriteAllTextAtomic(path, "dois");
        Assert.Equal("dois", File.ReadAllText(path));
    }

    [Fact]
    public void WriteAllTextAtomic_LeavesNoTmp()
    {
        var path = Path.Combine(_dir, "a.json");
        SafeFile.WriteAllTextAtomic(path, "x");
        SafeFile.WriteAllTextAtomic(path, "y");
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void QuarantineCorrupt_CopiesWithTimestampName()
    {
        var path = Path.Combine(_dir, "save.json");
        File.WriteAllText(path, "lixo");
        var result = SafeFile.QuarantineCorrupt(path, new DateTime(2026, 12, 19, 10, 30, 5));
        Assert.Equal(Path.Combine(_dir, "save.corrupt-20261219-103005.json"), result);
        Assert.Equal("lixo", File.ReadAllText(result!));
        Assert.True(File.Exists(path));
    }

    [Fact]
    public void QuarantineCorrupt_MissingFile_ReturnsNull()
    {
        Assert.Null(SafeFile.QuarantineCorrupt(Path.Combine(_dir, "nao.json"), DateTime.Now));
    }

    [Fact]
    public void GameplayConfigLoader_CorruptFile_IsQuarantined()
    {
        var path = Path.Combine(_dir, "gameplay.json");
        File.WriteAllText(path, "{ isso nao e json");
        var cfg = GameplayConfigLoader.Load(path);
        Assert.NotNull(cfg);
        Assert.Single(Directory.GetFiles(_dir, "gameplay.corrupt-*.json"));
    }
}
