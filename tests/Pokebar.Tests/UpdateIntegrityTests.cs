using System.IO;
using Pokebar.DesktopPet.Services;
using Xunit;

namespace Pokebar.Tests;

public class UpdateIntegrityTests
{
    private const string Name = "PokeBar-Setup-1.2.3.exe";
    private static readonly string Hex = new string('a', 64);

    [Fact]
    public void ParseSha256_FromAsset()
    {
        var asset = $"{Hex.ToUpperInvariant()}  {Name}\n";
        Assert.Equal(Hex, UpdateIntegrity.ParseSha256("sem hash aqui", asset, Name));
    }

    [Fact]
    public void ParseSha256_FromBodyLine()
    {
        var other = new string('b', 64);
        Assert.Equal(Hex, UpdateIntegrity.ParseSha256($"Notas\nSHA256: {Hex}\n", null, Name));
        Assert.Equal(Hex, UpdateIntegrity.ParseSha256($"{other}  Outro.exe\n{Hex}  {Name}\n", null, Name));
    }

    [Fact]
    public void ParseSha256_Missing_ReturnsNull()
    {
        Assert.Null(UpdateIntegrity.ParseSha256("apenas notas", "lixo", Name));
        Assert.Null(UpdateIntegrity.ParseSha256(null, null, Name));
    }

    [Fact]
    public void Matches_TrueAndFalse()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
            var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(new byte[] { 1, 2, 3 }));
            Assert.True(UpdateIntegrity.Matches(path, hash.ToLowerInvariant()));
            Assert.True(UpdateIntegrity.Matches(path, hash));
            Assert.False(UpdateIntegrity.Matches(path, Hex));
        }
        finally { File.Delete(path); }
    }
}
