using Pokebar.Core.Models;

namespace Pokebar.DesktopPet.Mischief;

public enum MouseStealState { Idle, Stealing, Cooldown }

public readonly record struct MouseStealInput
{
    public double CursorX { get; init; }
    public double CursorY { get; init; }
    /// <summary>Centro do pet em px de tela.</summary>
    public double PetX { get; init; }
    public double PetY { get; init; }
    public bool CursorOnPetTaskbar { get; init; }
    public bool UserClicked { get; init; }
    /// <summary>Tela cheia, pausa, bloqueio de spawns, arrasto ou combate.</summary>
    public bool Blocked { get; init; }
}

/// <summary>
/// Maquina de estados pura da travessura "roubar o mouse". Sem WPF nem Win32:
/// o chamador le o cursor, passa em <see cref="Update"/> e aplica o alvo devolvido (no maximo um SetCursorPos por frame).
/// </summary>
public sealed class MouseStealController(MischiefConfig cfg, Func<double> random)
{
    // Puxão suave: acelera em EaseInSeconds até MaxPullSpeedPx/s e desacelera perto do pet.
    internal const double MaxPullSpeedPx = 220;
    private const double EaseInSeconds = 0.35;
    private const double SlowRadiusPx = 40;
    private const double BobAmplitudePx = 2;
    private const double BobRadPerSecond = 9;

    private double _elapsed;
    private double _cooldownLeft;
    private bool _wasInZone;
    private (double X, double Y)? _lastTarget;
    private (double X, double Y) _pos;

    public MouseStealState State { get; private set; } = MouseStealState.Idle;

    public (double X, double Y)? Update(double dt, MouseStealInput input)
    {
        bool inZone = input.CursorOnPetTaskbar && Distance(input.CursorX, input.CursorY, input.PetX, input.PetY) <= cfg.MouseStealTriggerRadiusPx;
        bool entered = inZone && !_wasInZone;
        _wasInZone = inZone;

        switch (State)
        {
            case MouseStealState.Cooldown:
                _cooldownLeft -= dt;
                if (_cooldownLeft <= 0) State = MouseStealState.Idle;
                return null;

            case MouseStealState.Idle:
                if (!cfg.MouseStealEnabled || input.Blocked || !entered) return null;
                if (random() >= cfg.MouseStealChance) return null;
                State = MouseStealState.Stealing;
                _elapsed = 0;
                _lastTarget = null;
                _pos = (input.CursorX, input.CursorY);
                return Pull(dt, input);

            default: // Stealing
                _elapsed += dt;
                if (input.Blocked || input.UserClicked || !cfg.MouseStealEnabled || _elapsed > cfg.MouseStealDurationSeconds
                    || (_lastTarget is { } t && Distance(input.CursorX, input.CursorY, t.X, t.Y) > cfg.MouseStealReleaseDistancePx))
                {
                    Release();
                    return null;
                }
                return Pull(dt, input);
        }
    }

    /// <summary>Solta o cursor e entra em cooldown.</summary>
    public void Cancel() => Release();

    private void Release()
    {
        State = MouseStealState.Cooldown;
        _cooldownLeft = cfg.MouseStealCooldownSeconds;
        _lastTarget = null;
    }

    private (double X, double Y) Pull(double dt, MouseStealInput i)
    {
        // Posição interna em double: SetCursorPos arredonda, e ler o cursor de volta travava o movimento.
        double dx = i.PetX - _pos.X, dy = i.PetY - _pos.Y;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        if (dist > 0.5)
        {
            double ease = Math.Min(1, _elapsed / EaseInSeconds);
            ease = ease * ease * (3 - 2 * ease);
            double slow = Math.Min(1, dist / SlowRadiusPx);
            double speed = MaxPullSpeedPx * Math.Max(0.15, ease) * Math.Max(0.2, slow);
            double step = Math.Min(dist, speed * dt);
            _pos = (_pos.X + dx / dist * step, _pos.Y + dy / dist * step);
        }
        double bob = Math.Sin(_elapsed * BobRadPerSecond) * BobAmplitudePx;
        var target = (_pos.X, _pos.Y + bob);
        _lastTarget = target;
        return target;
    }

    private static double Distance(double ax, double ay, double bx, double by) => Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));
}
