using Microsoft.EntityFrameworkCore;
using TimeTracker.Data.Interfaces;
using TimeTracker.Models;

namespace TimeTracker.Data.Repositories;

public class AppSettingsRepository(AppDbContext db) : IAppSettingsRepository
{
    public async Task<AppSettings> GetOrCreateAsync(CancellationToken ct)
    {
        db.ChangeTracker.Clear();

        var settings = await db.AppSettings
            .FirstOrDefaultAsync(s => s.Id == 1, ct);

        if (settings == null)
        {
            settings = new AppSettings { Id = 1 };
            db.AppSettings.Add(settings);
            await db.SaveChangesAsync(ct);
        }

        return settings;
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        db.Entry(settings).State = EntityState.Modified;
        await db.SaveChangesAsync(ct);
    }
}
