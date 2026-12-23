using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TimeTracker.Models;

/// <summary>
/// Глобальные настройки приложения (синглтон: всегда одна строка с Id = 1)
/// </summary>
[Table("app_settings")]
public class AppSettings
{
    /// <summary>
    /// Фиксированный идентификатор единственной строки настроек
    /// </summary>
    [Key]
    [Column("id")]
    public int Id { get; set; } = 1;

    /// <summary>
    /// Путь к мелодии сигнала «Обед» (null — использовать встроенную по умолчанию)
    /// </summary>
    [Column("lunch_sound_path")]
    public string? LunchSoundPath { get; set; }

    /// <summary>
    /// Путь к мелодии сигнала «Завершение работы» (null — использовать встроенную по умолчанию)
    /// </summary>
    [Column("end_work_sound_path")]
    public string? EndWorkSoundPath { get; set; }
}
