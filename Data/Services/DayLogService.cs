using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography.Xml;
using TimeTracker.Data.Interfaces;
using TimeTracker.Models;

namespace TimeTracker.Data.Services;

// TODO: Убрать дублирующие методы
/// <summary>
/// Сервис для работы с дневными логами времени
/// </summary>
public class DayLogService(AppDbContext db) : IDayLogService
{
    public async Task AddOrUpdateGeneralInfoAsync(GeneralInfoTimeDay dayInfo, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var exists = await db.GeneralInfoTimeDays
            .AnyAsync(d => d.Date == dayInfo.Date, ct);

        if (!exists)
        {
            db.GeneralInfoTimeDays.Add(dayInfo);
        }
        else
        {
            db.Entry(dayInfo).State = EntityState.Modified;
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task UpdateLunchStatusAsync(GeneralInfoTimeDay? currentDayInfo, bool hasLunch, CancellationToken ct)
    {
        /*var dayInfo = await db.GeneralInfoTimeDays
            .FirstOrDefaultAsync(d => d.Date == date, ct);*/

        if (currentDayInfo != null)
        {
            currentDayInfo.HasLunch = hasLunch;
            db.Entry(currentDayInfo).State = EntityState.Modified;
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task<GeneralInfoTimeDay> StartWorkDayAsync(
        GeneralInfoTimeDay? currentDayInfo,
        DateOnly date,
        CancellationToken ct)
    {
        if (currentDayInfo is not null && currentDayInfo.WorkStartTime is not null)
        {
            return currentDayInfo;
        }
        var dbCurrentDayInfo = await db.GeneralInfoTimeDays
            .FirstOrDefaultAsync(d => d.Date == date, ct);

        var startTime = DateTime.UtcNow;

        if (dbCurrentDayInfo == null)
        {
            dbCurrentDayInfo = new GeneralInfoTimeDay
            {
                Date = date,
                WorkStartTime = startTime,
                TotalPauseSeconds = 0,
                HasLunch = false
            };
            db.GeneralInfoTimeDays.Add(dbCurrentDayInfo);
        }
        else if (dbCurrentDayInfo.WorkStartTime == null)
        {
            dbCurrentDayInfo.WorkStartTime = startTime;
        }

        //db.Entry(currentDayInfo).State = EntityState.Modified;
        await db.SaveChangesAsync(ct);

        return dbCurrentDayInfo;
    }

    public async Task AddPauseTimeAsync(DateOnly date, int pauseSeconds, CancellationToken ct)
    {
        var dayInfo = await db.GeneralInfoTimeDays
            .FirstOrDefaultAsync(d => d.Date == date, ct);

        if (dayInfo != null)
        {
            dayInfo.TotalPauseSeconds += pauseSeconds;
            db.Entry(dayInfo).State = EntityState.Modified;
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task<GeneralInfoTimeDay> CompleteWorkDayAsync(
        GeneralInfoTimeDay? currentDayInfo,
        DateOnly date,
        CancellationToken ct)
    {
        db.ChangeTracker.Clear();

        var endTime = DateTime.UtcNow;

        var dayInfo = currentDayInfo
            ?? await db.GeneralInfoTimeDays.FirstOrDefaultAsync(d => d.Date == date, ct);

        if (dayInfo == null)
        {
            dayInfo = new GeneralInfoTimeDay
            {
                Date = date,
                WorkEndTime = endTime
            };
            db.GeneralInfoTimeDays.Add(dayInfo);
        }
        else
        {
            dayInfo.WorkEndTime = endTime;
            db.Entry(dayInfo).State = EntityState.Modified;
        }

        await db.SaveChangesAsync(ct);

        return dayInfo;
    }

    /// <summary>
    /// Получить накопленный баланс времени за все дни (в секундах).
    /// При первой инициализации выполняет разовый backfill суммой по всем дням.
    /// </summary>
    public async Task<int> GetTotalBalanceAsync(CancellationToken ct)
    {
        db.ChangeTracker.Clear();

        var total = await db.TimeBalanceTotals
            .FirstOrDefaultAsync(t => t.Id == 1, ct);

        if (total == null)
        {
            // Разовая инициализация: суммируем баланс по всем уже завершённым дням
            var sum = await db.GeneralInfoTimeDays.SumAsync(d => (int?)d.TimeBalanceSeconds, ct) ?? 0;

            total = new TimeBalanceTotal
            {
                Id = 1,
                TotalBalanceSeconds = sum
            };
            db.TimeBalanceTotals.Add(total);
            await db.SaveChangesAsync(ct);
        }

        return total.TotalBalanceSeconds;
    }

    /// <summary>
    /// Прибавить дельту к накопленному балансу за все дни.
    /// Используется при завершении/пересчёте дня, чтобы не суммировать все дни заново.
    /// </summary>
    public async Task AddBalanceDeltaAsync(int deltaSeconds, CancellationToken ct)
    {
        if (deltaSeconds == 0) return;

        db.ChangeTracker.Clear();

        var total = await db.TimeBalanceTotals
            .FirstOrDefaultAsync(t => t.Id == 1, ct);

        if (total == null)
        {
            // Если синглтон ещё не инициализирован — сначала делаем backfill,
            // иначе дельта применится к нулю и потеряет уже накопленные дни.
            var sum = await db.GeneralInfoTimeDays.SumAsync(d => (int?)d.TimeBalanceSeconds, ct) ?? 0;

            total = new TimeBalanceTotal
            {
                Id = 1,
                TotalBalanceSeconds = sum + deltaSeconds
            };
            db.TimeBalanceTotals.Add(total);
        }
        else
        {
            total.TotalBalanceSeconds += deltaSeconds;
            db.Entry(total).State = EntityState.Modified;
        }

        await db.SaveChangesAsync(ct);
    }
}
