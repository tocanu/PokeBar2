using Pokebar.Core.Models;

namespace Pokebar.DesktopPet.Mischief;

public enum TaskbarCarryPhase { Idle, WalkingToButton, Carrying, Returning }

public readonly record struct TaskbarCarryFrame(double? PetTargetX, double? OverlayX, bool ShowOverlay, bool Finished);

/// <summary>
/// Maquina de estados pura da travessura "carregar copia de botao da barra".
/// Simula internamente o X do pet (anda a TaskbarCarryWalkSpeed) para decidir alvos; nao toca em WPF/Win32.
/// </summary>
public sealed class TaskbarCarryController(MischiefConfig cfg)
{
    private double _x;
    private double _buttonCenterX;
    private int _direction = 1;
    private double _carryTargetX;

    public TaskbarCarryPhase Phase { get; private set; } = TaskbarCarryPhase.Idle;

    public bool TryStart(double petX, TaskbarButtonInfo target, int direction)
    {
        if (Phase != TaskbarCarryPhase.Idle) return false;
        _x = petX;
        _buttonCenterX = target.Left + target.Width / 2.0;
        _direction = direction < 0 ? -1 : 1;
        _carryTargetX = _buttonCenterX + _direction * Math.Max(0, cfg.TaskbarCarryDistancePx);
        Phase = TaskbarCarryPhase.WalkingToButton;
        return true;
    }

    public TaskbarCarryFrame Update(double dt, bool blocked)
    {
        if (Phase == TaskbarCarryPhase.Idle) return default;
        if (blocked) return End();

        double step = Math.Max(1, cfg.TaskbarCarryWalkSpeed) * Math.Max(0, dt);
        switch (Phase)
        {
            case TaskbarCarryPhase.WalkingToButton:
                if (MoveToward(_buttonCenterX, step)) Phase = TaskbarCarryPhase.Carrying;
                return new TaskbarCarryFrame(_buttonCenterX, null, false, false);

            case TaskbarCarryPhase.Carrying:
                if (MoveToward(_carryTargetX, step)) Phase = TaskbarCarryPhase.Returning;
                return new TaskbarCarryFrame(_carryTargetX, _x, true, false);

            default: // Returning
                if (MoveToward(_buttonCenterX, step)) return End();
                return new TaskbarCarryFrame(_buttonCenterX, _x, true, false);
        }
    }

    /// <summary>Anda ate o alvo; true se chegou.</summary>
    private bool MoveToward(double target, double step)
    {
        double d = target - _x;
        if (Math.Abs(d) <= step) { _x = target; return true; }
        _x += Math.Sign(d) * step;
        return false;
    }

    private TaskbarCarryFrame End()
    {
        Phase = TaskbarCarryPhase.Idle;
        return new TaskbarCarryFrame(null, null, false, true);
    }
}
