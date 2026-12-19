namespace Pokebar.Core.Models;

/// <summary>
/// Travessuras opcionais na barra de tarefas. Tudo desligado por padrão.
/// </summary>
public record MischiefConfig
{
    /// <summary>Pet agarra o cursor quando ele passa na barra perto dele.</summary>
    public bool MouseStealEnabled { get; init; } = false;

    /// <summary>Chance de roubar, sorteada uma vez a cada entrada do cursor na zona.</summary>
    public double MouseStealChance { get; init; } = 0.35;

    /// <summary>Raio (px) em volta do pet em que o cursor dispara o sorteio.</summary>
    public double MouseStealTriggerRadiusPx { get; init; } = 120;

    /// <summary>Duração máxima do roubo em segundos.</summary>
    public double MouseStealDurationSeconds { get; init; } = 1.5;

    /// <summary>Espera mínima entre dois roubos, em segundos.</summary>
    public double MouseStealCooldownSeconds { get; init; } = 90;

    /// <summary>Se o cursor real se afastar mais que isso do alvo do pet, o usuário "brigou" e o pet solta.</summary>
    public double MouseStealReleaseDistancePx { get; init; } = 40;

    /// <summary>Pet carrega uma cópia visual de um botão da barra (a barra real não muda).</summary>
    public bool TaskbarCarryEnabled { get; init; } = false;

    /// <summary>"never", "rarely", "sometimes", "always" — mesmas chances do DesktopIconConfig.Frequency.</summary>
    public string TaskbarCarryFrequency { get; init; } = "rarely";

    /// <summary>Distância (px) que o pet anda carregando a cópia antes de devolver.</summary>
    public double TaskbarCarryDistancePx { get; init; } = 250;

    /// <summary>Velocidade (px/s) do pet durante a travessura.</summary>
    public double TaskbarCarryWalkSpeed { get; init; } = 40;
}
