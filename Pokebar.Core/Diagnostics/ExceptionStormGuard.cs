namespace Pokebar.Core.Diagnostics;

public enum StormVerdict { ShowDialog, Suppress, Shutdown }

/// <summary>
/// Evita enxurrada de dialogos de erro: um dialogo por vez e encerramento
/// quando ocorrem erros demais dentro de uma janela de tempo.
/// </summary>
public sealed class ExceptionStormGuard(int maxErrors = 5, TimeSpan? window = null)
{
    private readonly TimeSpan _window = window ?? TimeSpan.FromSeconds(10);
    private readonly Queue<DateTime> _errors = new();
    private bool _dialogOpen;

    public StormVerdict Record(DateTime now)
    {
        _errors.Enqueue(now);
        while (_errors.Count > 0 && now - _errors.Peek() > _window)
            _errors.Dequeue();

        if (_errors.Count >= maxErrors)
            return StormVerdict.Shutdown;
        if (_dialogOpen)
            return StormVerdict.Suppress;

        _dialogOpen = true;
        return StormVerdict.ShowDialog;
    }

    public void DialogClosed() => _dialogOpen = false;
}
