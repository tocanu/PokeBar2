using System;
using System.IO;

namespace Pokebar.Core.Serialization;

/// <summary>
/// Gravação atômica e quarentena de arquivos ilegíveis.
/// </summary>
public static class SafeFile
{
    /// <summary>
    /// Grava em "path.tmp" e troca pelo destino, para nunca deixar o arquivo final truncado.
    /// </summary>
    public static void WriteAllTextAtomic(string path, string text)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        if (File.Exists(path))
            File.Replace(tmp, path, null);
        else
            File.Move(tmp, path, overwrite: true);
    }

    /// <summary>
    /// Copia um arquivo ilegível para "nome.corrupt-yyyyMMdd-HHmmss.ext" ao lado dele.
    /// Retorna o caminho da cópia, ou null se o arquivo não existir.
    /// </summary>
    public static string? QuarantineCorrupt(string path, DateTime now)
    {
        if (!File.Exists(path))
            return null;

        var dir = Path.GetDirectoryName(path) ?? string.Empty;
        var name = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        var target = Path.Combine(dir, $"{name}.corrupt-{now:yyyyMMdd-HHmmss}{ext}");
        File.Copy(path, target, overwrite: true);
        return target;
    }
}
