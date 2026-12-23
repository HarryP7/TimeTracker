using TimeTracker.Models;

namespace TimeTracker.Data.Interfaces;

public interface IAppSettingsRepository
{
    /// <summary>
    /// Получить глобальные настройки (при отсутствии — создать строку по умолчанию).
    /// </summary>
    Task<AppSettings> GetOrCreateAsync(CancellationToken ct);

    /// <summary>
    /// Сохранить (обновить) глобальные настройки.
    /// </summary>
    Task SaveAsync(AppSettings settings, CancellationToken ct);
}
