using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TimeTracker.Models;

/// <summary>
/// Накопленный баланс времени за все дни.
/// Хранится в единственной записи (Id = 1), чтобы не суммировать все дни каждый раз.
/// </summary>
[Table("time_balance_total")]
public class TimeBalanceTotal
{
    /// <summary>
    /// Фиксированный идентификатор единственной записи (всегда 1).
    /// </summary>
    [Key]
    [Column("id")]
    public int Id { get; set; } = 1;

    /// <summary>
    /// Суммарный баланс времени за все дни в секундах (может быть отрицательным).
    /// </summary>
    [Column("total_balance_seconds")]
    public int TotalBalanceSeconds { get; set; }
}
