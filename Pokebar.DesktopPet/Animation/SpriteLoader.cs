using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using Pokebar.Core.Models;
using Pokebar.Core.Serialization;
using Pokebar.Core.Sprites;

namespace Pokebar.DesktopPet.Animation;

public enum AnimationType
{
    Walk = 0,
    Idle = 1,
    Sleep = 2,
    Fight = 3,
    Hop = 4,
    Sit = 5,
    Eat = 6,
    LookUp = 7,
    Lay = 8,
    DeepBreath = 9,
    Pose = 10,
    Nod = 11,
    Shock = 12,
    Wake = 13
}

public class SpriteLoader
{
    private static readonly string[] FightCandidates = SpriteFileNames.AttackAnimations;

    private readonly Dictionary<string, OffsetAdjustment> _offsets;
    private readonly string _spriteBasePath;
    private readonly object _gate = new();
    private readonly Dictionary<string, BitmapImage> _bitmapCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, HashSet<string>> _bitmapKeysByDex = new();
    private Func<int, string?>? _modPathResolver;

    public SpriteLoader(string offsetsJsonPath, string spriteBasePath)
    {
        _spriteBasePath = spriteBasePath;
        _offsets = File.Exists(offsetsJsonPath)
            ? new Dictionary<string, OffsetAdjustment>(FinalOffsets.Load(offsetsJsonPath))
            : new Dictionary<string, OffsetAdjustment>();
    }

    /// <summary>
    /// Sets a resolver that returns a mod sprite base path for a given dex number, or null.
    /// </summary>
    public void SetModPathResolver(Func<int, string?> resolver)
    {
        lock (_gate) { _modPathResolver = resolver; }
    }

    /// <summary>
    /// Merges additional offsets from a mod's offsets file.
    /// Mod offsets override base offsets for matching UniqueIds.
    /// </summary>
    public int MergeOffsets(string offsetsJsonPath)
    {
        if (!File.Exists(offsetsJsonPath))
            return 0;

        var modOffsets = FinalOffsets.Load(offsetsJsonPath);
        var count = 0;
        foreach (var (key, value) in modOffsets)
        {
            lock (_gate) { _offsets[key] = value; }
            count++;
        }
        return count;
    }

    public bool TryGetOffset(string uniqueId, [NotNullWhen(true)] out OffsetAdjustment? offset)
    {
        bool ok;
        OffsetAdjustment? found;
        lock (_gate) { ok = _offsets.TryGetValue(uniqueId, out found); }
        if (ok)
        {
            offset = found;
            return true;
        }

        offset = null;
        return false;
    }

    public AnimationClip? LoadAnimation(
        int dex,
        string formId,
        AnimationType type,
        int[]? rowsToUse = null,
        int[]? columnsToUse = null,
        bool requireSelection = false,
        double frameTime = 0.1)
    {
        var uniqueId = new PokemonVariant(dex, formId).UniqueId;
        if (type == AnimationType.Fight)
        {
            return LoadFightAnimation(dex, formId, uniqueId, frameTime);
        }

        OffsetAdjustment? offset;
        lock (_gate) { _offsets.TryGetValue(uniqueId, out offset); }
        var spritePath = ResolveSpritePath(dex, formId, offset, type);
        return LoadClipFromPath(dex, formId, uniqueId, spritePath, offset, type, rowsToUse, columnsToUse, requireSelection, frameTime);
    }

    private AnimationClip? LoadFightAnimation(int dex, string formId, string uniqueId, double frameTime)
    {
        OffsetAdjustment? offset;
        lock (_gate) { _offsets.TryGetValue(uniqueId, out offset); }
        var fightPath = ResolveFightSpritePath(dex, formId, offset);
        
        // Tenta carregar fight animation usando apenas linha 3 (direita, 0-based = 2)
        // Usaremos flip para virar quando necessário, igual ao walk fallback
        if (!string.IsNullOrEmpty(fightPath) && File.Exists(fightPath))
        {
            // Tenta carregar apenas linha 3 (direita)
            var fightRight = LoadClipFromPath(dex, formId, uniqueId, fightPath, offset, AnimationType.Fight, new[] { 2 }, null, false, frameTime);
            if (fightRight != null)
                return fightRight;
            
            // Se não funcionar, tenta carregar linha 4 (0-based = 3, frente)
            var fightFront = LoadClipFromPath(dex, formId, uniqueId, fightPath, offset, AnimationType.Fight, new[] { 3 }, null, false, frameTime);
            if (fightFront != null)
                return fightFront;
            
            // Último recurso: carrega primeira linha disponível
            var fightClip = LoadClipFromPath(dex, formId, uniqueId, fightPath, offset, AnimationType.Fight, new[] { 0 }, null, false, frameTime);
            if (fightClip != null)
                return fightClip;
        }

        // Fallback: usa walk animation linha 4 (0-based = 3) com colunas centrais
        var walkPath = ResolveSpritePath(dex, formId, offset, AnimationType.Walk);
        var walkFallback = LoadClipFromPath(
            dex,
            formId,
            uniqueId,
            walkPath,
            offset,
            AnimationType.Fight,
            new[] { 3 },
            new[] { 1, 2, 3 },
            true,
            frameTime);
        if (walkFallback != null)
            return walkFallback;

        return LoadAnimation(dex, formId, AnimationType.Idle, frameTime: frameTime);
    }

    private AnimationClip? LoadClipFromPath(
        int dex,
        string formId,
        string uniqueId,
        string? spritePath,
        OffsetAdjustment? offset,
        AnimationType type,
        int[]? rowsToUse,
        int[]? columnsToUse,
        bool requireSelection,
        double frameTime = 0.1)
    {
        if (string.IsNullOrWhiteSpace(spritePath) || !File.Exists(spritePath))
            return null;

        var sheet = LoadBitmap(spritePath, dex);
        var (grid, frame) = GetGridAndFrame(sheet, spritePath, offset, type);

        if (grid.Rows <= 0 || grid.Columns <= 0 || frame.Width <= 0 || frame.Height <= 0)
            return null;

        var rows = FilterSelection(rowsToUse, grid.Rows);
        var cols = FilterSelection(columnsToUse, grid.Columns);
        if (requireSelection)
        {
            if (rowsToUse != null && rows.Count == 0)
                return null;
            if (columnsToUse != null && cols.Count == 0)
                return null;
        }

        if (rows.Count == 0)
            rows = Enumerable.Range(0, grid.Rows).ToList();
        if (cols.Count == 0)
            cols = Enumerable.Range(0, grid.Columns).ToList();

            var (frames, groundLines) = BuildAnimationFrames(sheet, grid, frame, rows, cols, offset?.GroundOffsetY, offset?.FrameHeight);
            if (frames.Count == 0)
            return null;


        var clipName = $"{type}-{uniqueId}";
        return new AnimationClip(clipName, frames, groundLines, frameTime);
    }

    /// <summary>
    /// <summary>
    /// Verifica se existe o sprite de Walk para o dex informado.
    /// Usado pelo SpawnPoolBuilder para excluir Pokémon sem sprite do pool de spawn.
    /// </summary>
    public bool HasWalkSprite(int dex)
    {
        var dexPath = dex.ToString("D4");
        var modBase = _modPathResolver?.Invoke(dex);
        var dir     = Path.Combine(modBase ?? _spriteBasePath, dexPath);

        // Verificar se Walk-Anim.png existe (arquivo mais básico e sempre presente)
        if (File.Exists(Path.Combine(dir, "Walk-Anim.png"))) return true;

        // Fallback: verificar na pasta default quando mod override não tem
        if (modBase != null)
        {
            var defaultDir = Path.Combine(_spriteBasePath, dexPath);
            if (File.Exists(Path.Combine(defaultDir, "Walk-Anim.png"))) return true;
        }

        return false;
    }

    /// Verifica se existe uma pasta de sprite shiny para o dex informado.
    /// O sprite shiny deve estar em &lt;spriteBase&gt;/XXXX/shiny/.
    /// </summary>
    public bool HasShinySprite(int dex)
    {
        var dexPath = dex.ToString("D4");
        var modBase = _modPathResolver?.Invoke(dex);
        var baseDir = Path.Combine(modBase ?? _spriteBasePath, dexPath);
        if (Directory.Exists(Path.Combine(baseDir, "shiny"))) return true;
        // Fallback to default sprites dir when mod doesn't override
        if (modBase != null)
        {
            var defaultDir = Path.Combine(_spriteBasePath, dexPath);
            if (Directory.Exists(Path.Combine(defaultDir, "shiny"))) return true;
        }
        return false;
    }

    private string? ResolveSpritePath(int dex, string formId, OffsetAdjustment? offset, AnimationType type)
    {
        var dexPath = dex.ToString("D4");
        var modBase = _modPathResolver?.Invoke(dex);
        var dir = Path.Combine(modBase ?? _spriteBasePath, dexPath);
        if (!Directory.Exists(dir))
        {
            // Fallback to default sprites if mod doesn't have this dex
            if (modBase != null)
            {
                dir = Path.Combine(_spriteBasePath, dexPath);
                if (!Directory.Exists(dir))
                    return null;
            }
            else
                return null;
        }
        
        // Se não é forma base, procurar na subpasta
        if (formId != "0000")
        {
            var formDir = Path.Combine(dir, formId);
            if (Directory.Exists(formDir))
            {
                dir = formDir;
            }
        }

        var order = new List<string>();
        if (offset != null)
        {
            if (type == AnimationType.Walk && !string.IsNullOrWhiteSpace(offset.WalkSpriteFile))
                order.Add(offset.WalkSpriteFile);
            if (type == AnimationType.Idle && !string.IsNullOrWhiteSpace(offset.IdleSpriteFile))
                order.Add(offset.IdleSpriteFile);
            if (!string.IsNullOrWhiteSpace(offset.PrimarySpriteFile))
                order.Add(offset.PrimarySpriteFile);
        }

        if (type == AnimationType.Walk)
        {
            order.AddRange(new[] { "Walk-Anim.png", "Idle-Anim.png", "Sleep.png" });
        }
        else if (type == AnimationType.Idle)
        {
            order.AddRange(new[] { "Idle-Anim.png", "Walk-Anim.png", "Sleep.png" });
        }
        else if (type == AnimationType.Sleep)
        {
            order.AddRange(new[] { "Sleep-Anim.png", "Sleep.png", "EventSleep-Anim.png" });
        }
        else if (type == AnimationType.Hop)
        {
            order.Add("Hop-Anim.png");
        }
        else if (type == AnimationType.Sit)
        {
            order.Add("Sit-Anim.png");
        }
        else if (type == AnimationType.Eat)
        {
            order.Add("Eat-Anim.png");
        }
        else if (type == AnimationType.LookUp)
        {
            order.Add("LookUp-Anim.png");
        }
        else if (type == AnimationType.Lay)
        {
            order.Add("Laying-Anim.png");
        }
        else if (type == AnimationType.DeepBreath)
        {
            order.Add("DeepBreath-Anim.png");
        }
        else if (type == AnimationType.Pose)
        {
            order.Add("Pose-Anim.png");
        }
        else if (type == AnimationType.Nod)
        {
            order.Add("Nod-Anim.png");
        }
        else if (type == AnimationType.Shock)
        {
            order.Add("Shock-Anim.png");
        }
        else if (type == AnimationType.Wake)
        {
            order.Add("Wake-Anim.png");
        }
        else
        {
            order.AddRange(new[] { "Walk-Anim.png", "Idle-Anim.png", "Sleep.png" });
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in order)
        {
            if (string.IsNullOrWhiteSpace(name) || !seen.Add(name))
                continue;
            var path = Path.Combine(dir, name);
            if (File.Exists(path))
                return path;
        }

        return null;
    }

    private string? ResolveFightSpritePath(int dex, string formId, OffsetAdjustment? offset)
    {
        var dexPath = dex.ToString("D4");
        var modBase = _modPathResolver?.Invoke(dex);
        var dir = Path.Combine(modBase ?? _spriteBasePath, dexPath);
        if (!Directory.Exists(dir))
        {
            // Fallback to default sprites if mod doesn't have this dex
            if (modBase != null)
            {
                dir = Path.Combine(_spriteBasePath, dexPath);
                if (!Directory.Exists(dir))
                    return null;
            }
            else
                return null;
        }
        
        // Se não é forma base, procurar na subpasta
        if (formId != "0000")
        {
            var formDir = Path.Combine(dir, formId);
            if (Directory.Exists(formDir))
            {
                dir = formDir;
            }
        }

        var order = new List<string>();
        if (!string.IsNullOrWhiteSpace(offset?.FightSpriteFile))
            order.Add(offset.FightSpriteFile!);
        order.AddRange(FightCandidates);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in order)
        {
            if (string.IsNullOrWhiteSpace(name) || !seen.Add(name))
                continue;
            var path = Path.Combine(dir, name);
            if (File.Exists(path))
                return path;
        }

        return null;
    }

    private static (List<BitmapSource> Frames, List<double> GroundLines) BuildAnimationFrames(
        BitmapSource sheet,
        SpriteGrid grid,
        FrameSize frame,
        IReadOnlyList<int> rows,
        IReadOnlyList<int> cols,
        double? storedGroundOffset,
        int? storedFrameHeight)
    {
        var frames = new List<BitmapSource>();
        var groundLines = new List<double>();

        foreach (var row in rows)
        {
            for (var col = 0; col < cols.Count; col++)
            {
                var srcX = cols[col] * frame.Width;
                var srcY = row * frame.Height;
                if (srcX + frame.Width > sheet.PixelWidth || srcY + frame.Height > sheet.PixelHeight)
                    continue;

                var frameRect = new Int32Rect(srcX, srcY, frame.Width, frame.Height);
                var cropped = new CroppedBitmap(sheet, frameRect);
                if (cropped.CanFreeze)
                    cropped.Freeze();

                var groundOffset = storedGroundOffset ?? 0;
                if (storedGroundOffset.HasValue && storedFrameHeight.HasValue && storedFrameHeight.Value > 0 && storedFrameHeight.Value != frame.Height)
                {
                    groundOffset = groundOffset * (frame.Height / (double)storedFrameHeight.Value);
                }

                var detected = ComputeGroundOffset(cropped);
                if (detected.HasValue)
                {
                    groundOffset = detected.Value;
                }

                groundOffset = Math.Clamp(groundOffset, 0, frame.Height);
                var groundLine = frame.Height - groundOffset;

                frames.Add(cropped);
                groundLines.Add(groundLine);
            }
        }

        return (frames, groundLines);
    }

    private static int? ComputeGroundOffset(BitmapSource frame)
    {
        var bitsPerPixel = frame.Format.BitsPerPixel;
        var bytesPerPixel = Math.Max(1, (bitsPerPixel + 7) / 8);
        var stride = (frame.PixelWidth * bitsPerPixel + 7) / 8;
        var buffer = new byte[stride * frame.PixelHeight];
        frame.CopyPixels(buffer, stride, 0);

        for (var y = frame.PixelHeight - 1; y >= 0; y--)
        {
            var rowHasPixel = false;
            var rowStart = y * stride;
            for (var x = 0; x < frame.PixelWidth; x++)
            {
                var idx = rowStart + (x * bytesPerPixel);
                var alpha = bytesPerPixel >= 4 ? buffer[idx + 3] : (byte)255;
                if (alpha > 0)
                {
                    rowHasPixel = true;
                    break;
                }
            }

            if (rowHasPixel)
            {
                return frame.PixelHeight - 1 - y;
            }
        }

        return null;
    }

    private BitmapImage LoadBitmap(string path, int dex)
    {
        var fullPath = Path.GetFullPath(path);
        lock (_gate)
        {
            if (_bitmapCache.TryGetValue(fullPath, out var cached))
                return cached;
        }

        // Decodifica fora do lock (I/O pesado)
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.UriSource = new Uri(fullPath, UriKind.Absolute);
        bitmap.EndInit();
        if (bitmap.CanFreeze)
            bitmap.Freeze();

        lock (_gate)
        {
            // Double-check: outra thread pode ter carregado enquanto decodificavamos
            if (_bitmapCache.TryGetValue(fullPath, out var existing))
                return existing;

            _bitmapCache[fullPath] = bitmap;
            if (!_bitmapKeysByDex.TryGetValue(dex, out var keys))
                _bitmapKeysByDex[dex] = keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            keys.Add(fullPath);
            return bitmap;
        }
    }

    internal BitmapImage LoadBitmapForTests(string path, int dex) => LoadBitmap(path, dex);

    internal int BitmapCacheCount
    {
        get { lock (_gate) { return _bitmapCache.Count; } }
    }

    /// <summary>
    /// Remove do cache as folhas de sprite de um dex (chamado quando o SpriteCache descarta o dex por LRU).
    /// </summary>
    public void EvictDex(int dex)
    {
        lock (_gate)
        {
            if (!_bitmapKeysByDex.Remove(dex, out var keys))
                return;
            foreach (var key in keys)
                _bitmapCache.Remove(key);
        }
    }

    /// <summary>
    /// Limpa o cache de bitmaps carregados (libera memória).
    /// </summary>
    public void ClearBitmapCache()
    {
        lock (_gate)
        {
            _bitmapCache.Clear();
            _bitmapKeysByDex.Clear();
        }
    }

    private static (SpriteGrid Grid, FrameSize Frame) GetGridAndFrame(
        BitmapSource sheet,
        string spritePath,
        OffsetAdjustment? offset,
        AnimationType type)
    {
        var preferStandardGrid = PreferStandardGrid(spritePath);
        if (TryGetFrameSizeFromXml(spritePath, out var xmlFrame) &&
            TryBuildGridFromFrame(sheet, xmlFrame, out var xmlGrid))
        {
            return (xmlGrid, xmlFrame);
        }

        var ignoreStoredGrid = type == AnimationType.Walk || type == AnimationType.Fight;
        if (!ignoreStoredGrid && offset != null && TryGetStoredFrameGrid(offset, sheet, out var storedGrid, out var storedFrame))
        {
            return (storedGrid, storedFrame);
        }

        var buffer = BuildPixelBuffer(sheet);
        var detected = SpriteSheetAnalyzer.DetectGrid(buffer, preferStandardGrid);
        if (ShouldFallbackToFrameSize(offset, sheet, detected))
        {
            var frameW = offset!.FrameWidth!.Value;
            var frameH = offset.FrameHeight!.Value;
            var cols = sheet.PixelWidth / frameW;
            var rows = sheet.PixelHeight / frameH;
            return (new SpriteGrid(cols, rows), new FrameSize(frameW, frameH));
        }

        return detected;
    }

    private static bool PreferStandardGrid(string spritePath)
    {
        var name = Path.GetFileName(spritePath);
        if (string.Equals(name, "Walk-Anim.png", StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(name, "Idle-Anim.png", StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static PixelBuffer BuildPixelBuffer(BitmapSource source)
    {
        var bitsPerPixel = source.Format.BitsPerPixel;
        var bytesPerPixel = Math.Max(1, (bitsPerPixel + 7) / 8);
        var stride = (source.PixelWidth * bitsPerPixel + 7) / 8;
        var buffer = new byte[stride * source.PixelHeight];
        source.CopyPixels(buffer, stride, 0);
        return new PixelBuffer(buffer, source.PixelWidth, source.PixelHeight, stride, bytesPerPixel);
    }

    private static bool TryGetStoredFrameGrid(OffsetAdjustment offset, BitmapSource sheet, out SpriteGrid grid, out FrameSize frame)
    {
        var frameW = offset.FrameWidth;
        var frameH = offset.FrameHeight;
        var cols = offset.GridColumns;
        var rows = offset.GridRows;

        if (frameW is null || frameH is null || cols is null || rows is null)
        {
            grid = new SpriteGrid(1, 1);
            frame = new FrameSize(0, 0);
            return false;
        }

        if (frameW <= 0 || frameH <= 0 || cols <= 0 || rows <= 0)
        {
            grid = new SpriteGrid(1, 1);
            frame = new FrameSize(0, 0);
            return false;
        }

        var totalW = frameW.Value * cols.Value;
        var totalH = frameH.Value * rows.Value;
        if (totalW != sheet.PixelWidth || totalH != sheet.PixelHeight)
        {
            grid = new SpriteGrid(1, 1);
            frame = new FrameSize(0, 0);
            return false;
        }

        grid = new SpriteGrid(cols.Value, rows.Value);
        frame = new FrameSize(frameW.Value, frameH.Value);
        return true;
    }

    private static List<int> FilterSelection(int[]? selection, int maxExclusive)
    {
        var result = new List<int>();
        if (selection == null)
            return result;

        foreach (var value in selection)
        {
            if (value < 0 || value >= maxExclusive)
                continue;
            if (!result.Contains(value))
                result.Add(value);
        }

        return result;
    }

    private static bool ShouldFallbackToFrameSize(OffsetAdjustment? offset, BitmapSource sheet, (SpriteGrid Grid, FrameSize Frame) detected)
    {
        if (offset?.FrameWidth is not > 0 || offset.FrameHeight is not > 0)
            return false;

        var frameW = offset.FrameWidth.Value;
        var frameH = offset.FrameHeight.Value;
        if (sheet.PixelWidth % frameW != 0 || sheet.PixelHeight % frameH != 0)
            return false;

        var cols = sheet.PixelWidth / frameW;
        var rows = sheet.PixelHeight / frameH;
        if (cols <= 0 || rows <= 0)
            return false;

        if (detected.Grid.Columns == 1 && detected.Grid.Rows == 1 && (cols > 1 || rows > 1))
            return true;

        return false;
    }

    private static bool TryBuildGridFromFrame(BitmapSource sheet, FrameSize frame, out SpriteGrid grid)
    {
        grid = new SpriteGrid(1, 1);
        if (frame.Width <= 0 || frame.Height <= 0)
            return false;

        if (sheet.PixelWidth % frame.Width != 0 || sheet.PixelHeight % frame.Height != 0)
            return false;

        var cols = sheet.PixelWidth / frame.Width;
        var rows = sheet.PixelHeight / frame.Height;
        if (cols <= 0 || rows <= 0)
            return false;

        grid = new SpriteGrid(cols, rows);
        return true;
    }

    private static bool TryGetFrameSizeFromXml(string spritePath, out FrameSize frame)
    {
        frame = new FrameSize(0, 0);
        var dir = Path.GetDirectoryName(spritePath);
        if (string.IsNullOrWhiteSpace(dir))
            return false;

        var animDataPath = Path.Combine(dir, "AnimData.xml");
        if (!File.Exists(animDataPath))
            return false;

        var name = Path.GetFileName(spritePath);
        var desiredNames = GetAnimNamesForFile(name);
        if (desiredNames.Count == 0)
            return false;

        try
        {
            var doc = XDocument.Load(animDataPath);
            var anims = doc.Descendants("Anim").ToList();
            foreach (var desired in desiredNames)
            {
                var match = FindAnimByName(anims, desired);
                if (match == null)
                    continue;

                if (TryResolveAnimFrame(match, anims, out frame))
                    return true;
            }
        }
        catch
        {
            return false;
        }

        return false;
    }

    private static List<string> GetAnimNamesForFile(string fileName)
    {
        var names = new List<string>();
        if (string.Equals(fileName, "Walk-Anim.png", StringComparison.OrdinalIgnoreCase))
        {
            names.Add("Walk");
            return names;
        }

        if (string.Equals(fileName, "Idle-Anim.png", StringComparison.OrdinalIgnoreCase))
        {
            names.Add("Idle");
            return names;
        }

        if (string.Equals(fileName, "Sleep.png", StringComparison.OrdinalIgnoreCase))
        {
            names.Add("Sleep");
            return names;
        }

        var isFight = false;
        if (string.Equals(fileName, "Attack-Anim.png", StringComparison.OrdinalIgnoreCase))
        {
            names.Add("Attack");
            isFight = true;
        }
        else if (string.Equals(fileName, "Strike-Anim.png", StringComparison.OrdinalIgnoreCase))
        {
            names.Add("Strike");
            isFight = true;
        }
        else if (string.Equals(fileName, "QuickStrike-Anim.png", StringComparison.OrdinalIgnoreCase))
        {
            names.Add("QuickStrike");
            isFight = true;
        }
        else if (string.Equals(fileName, "MultiStrike-Anim.png", StringComparison.OrdinalIgnoreCase))
        {
            names.Add("MultiStrike");
            names.Add("MultiScratch");
            isFight = true;
        }
        else if (string.Equals(fileName, "MultiScratch-Anim.png", StringComparison.OrdinalIgnoreCase))
        {
            names.Add("MultiScratch");
            names.Add("MultiStrike");
            isFight = true;
        }
        else if (string.Equals(fileName, "Scratch-Anim.png", StringComparison.OrdinalIgnoreCase))
        {
            names.Add("Scratch");
            isFight = true;
        }
        else
        {
            return names;
        }

        if (isFight && !names.Contains("Attack", StringComparer.OrdinalIgnoreCase))
            names.Add("Attack");

        return names;
    }

    private static XElement? FindAnimByName(IEnumerable<XElement> anims, string name)
    {
        return anims.FirstOrDefault(a =>
            string.Equals((string?)a.Element("Name"), name, StringComparison.OrdinalIgnoreCase));
    }

    private static bool TryResolveAnimFrame(XElement anim, List<XElement> anims, out FrameSize frame)
    {
        frame = new FrameSize(0, 0);
        if (TryParseFrame(anim, out frame))
            return true;

        var copyOf = (string?)anim.Element("CopyOf");
        if (string.IsNullOrWhiteSpace(copyOf))
            return false;

        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return TryResolveAnimFrameByName(copyOf, anims, visited, out frame);
    }

    private static bool TryResolveAnimFrameByName(string name, List<XElement> anims, HashSet<string> visited, out FrameSize frame)
    {
        frame = new FrameSize(0, 0);
        if (!visited.Add(name))
            return false;

        var match = FindAnimByName(anims, name);
        if (match == null)
            return false;

        if (TryParseFrame(match, out frame))
            return true;

        var copyOf = (string?)match.Element("CopyOf");
        if (string.IsNullOrWhiteSpace(copyOf))
            return false;

        return TryResolveAnimFrameByName(copyOf, anims, visited, out frame);
    }

    private static bool TryParseFrame(XElement anim, out FrameSize frame)
    {
        frame = new FrameSize(0, 0);
        if (int.TryParse(anim.Element("FrameWidth")?.Value, out var w) &&
            int.TryParse(anim.Element("FrameHeight")?.Value, out var h) &&
            w > 0 && h > 0)
        {
            frame = new FrameSize(w, h);
            return true;
        }

        return false;
    }
}
