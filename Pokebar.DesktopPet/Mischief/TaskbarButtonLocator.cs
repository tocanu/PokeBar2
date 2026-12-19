using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Media.Imaging;

namespace Pokebar.DesktopPet.Mischief;

public readonly record struct TaskbarButtonInfo(string Name, int Left, int Top, int Width, int Height);

/// <summary>
/// Localiza botoes da barra de tarefas via UI Automation (fora da UI thread, cache de 30 s) e captura
/// uma imagem deles. Somente leitura: nunca move, clica ou reordena nada. Nunca lanca.
/// </summary>
public sealed class TaskbarButtonLocator
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(30);
    private static readonly IReadOnlyList<TaskbarButtonInfo> Empty = Array.Empty<TaskbarButtonInfo>();

    private readonly object _lock = new();
    private IntPtr _cachedHandle;
    private DateTime _cachedAt = DateTime.MinValue;
    private IReadOnlyList<TaskbarButtonInfo> _cache = Empty;
    private Task<IReadOnlyList<TaskbarButtonInfo>>? _inflight;

    public Task<IReadOnlyList<TaskbarButtonInfo>> GetButtonsAsync(IntPtr taskbarHandle)
    {
        try
        {
            if (taskbarHandle == IntPtr.Zero) return Task.FromResult(Empty);
            lock (_lock)
            {
                if (_cachedHandle == taskbarHandle && DateTime.UtcNow - _cachedAt < CacheTtl)
                    return Task.FromResult(_cache);
                if (_inflight != null && _cachedHandle == taskbarHandle) return _inflight;

                _cachedHandle = taskbarHandle;
                var t = Task.Run(() => Scan(taskbarHandle)).ContinueWith(prev =>
                {
                    IReadOnlyList<TaskbarButtonInfo> result = prev.IsCompletedSuccessfully ? prev.Result : Empty;
                    lock (_lock)
                    {
                        if (_cachedHandle == taskbarHandle) { _cache = result; _cachedAt = DateTime.UtcNow; }
                        _inflight = null;
                    }
                    return result;
                }, TaskScheduler.Default);
                _inflight = t;
                return t;
            }
        }
        catch
        {
            return Task.FromResult(Empty);
        }
    }

    private static IReadOnlyList<TaskbarButtonInfo> Scan(IntPtr taskbar)
    {
        try
        {
            if (!GetWindowRect(taskbar, out var bar)) return Empty;
            // Bandeja + relogio: tudo a direita do inicio da TrayNotifyWnd e ignorado.
            int trayLeft = int.MaxValue;
            var tray = FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
            if (tray != IntPtr.Zero && GetWindowRect(tray, out var tr)) trayLeft = tr.Left;

            var root = AutomationElement.FromHandle(taskbar);
            var all = root.FindAll(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));

            var list = new List<TaskbarButtonInfo>();
            foreach (AutomationElement el in all)
            {
                try
                {
                    if (el.Current.IsOffscreen) continue;
                    // Win11: bandeja, relógio e notificações são "SystemTray.*" — só apps e Iniciar
                    var cls = el.Current.ClassName ?? "";
                    var autoId = el.Current.AutomationId ?? "";
                    if (cls.StartsWith("SystemTray", StringComparison.OrdinalIgnoreCase)
                        || autoId is "SystemTrayIcon" or "NotifyItemIcon") continue;
                    var r = el.Current.BoundingRectangle;
                    if (r.IsEmpty || r.Width < 8 || r.Height < 8) continue;
                    int l = (int)r.Left, t = (int)r.Top, w = (int)r.Width, h = (int)r.Height;
                    if (l < bar.Left || t < bar.Top || l + w > bar.Right || t + h > bar.Bottom) continue;
                    if (l + w / 2 >= trayLeft) continue;
                    list.Add(new TaskbarButtonInfo(el.Current.Name ?? "", l, t, w, h));
                }
                catch { /* elemento sumiu durante a varredura */ }
            }
            return list;
        }
        catch
        {
            return Empty;
        }
    }

    /// <summary>Captura a area do botao na tela; null em qualquer erro. Bitmap congelado.</summary>
    public static BitmapSource? Capture(TaskbarButtonInfo b)
    {
        try
        {
            if (b.Width <= 0 || b.Height <= 0) return null;
            using var bmp = new Bitmap(b.Width, b.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
                g.CopyFromScreen(b.Left, b.Top, 0, 0, new System.Drawing.Size(b.Width, b.Height));

            IntPtr hbmp = bmp.GetHbitmap();
            try
            {
                var src = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(
                    hbmp, IntPtr.Zero, System.Windows.Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                src.Freeze();
                return src;
            }
            finally { DeleteObject(hbmp); }
        }
        catch
        {
            return null;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? cls, string? title);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
}
