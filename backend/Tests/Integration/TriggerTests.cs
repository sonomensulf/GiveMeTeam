using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Tests;

public class TriggerTests(PostgresFixture fixture) : DbTestBase(fixture)
{
    [Fact]
    public async Task Announcements_UpdatedAtChanges_WhenRowIsUpdated()
    {
        var author = await AddUserAsync("author");
        var announcement = await AddAnnouncementAsync(author.Id);
        await using var db = NewContext();

        var before = await ReadAnnouncementTimesAsync(db, announcement.Id);
        await Task.Delay(100);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE announcements SET title = 'New title' WHERE id = {announcement.Id}");
        var after = await ReadAnnouncementTimesAsync(db, announcement.Id);

        Assert.True(after.UpdatedAt > before.UpdatedAt);
        Assert.Equal(before.CreatedAt, after.CreatedAt);   // created_at не трогается
    }

    [Fact]
    public async Task Announcements_TriggerOverridesManuallySetUpdatedAt()
    {
        var author = await AddUserAsync("author");
        var announcement = await AddAnnouncementAsync(author.Id);
        await using var db = NewContext();
        await Task.Delay(100);

        // Пытаемся «вернуть» updated_at назад — триггер должен перезаписать его на now()
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE announcements SET updated_at = created_at WHERE id = {announcement.Id}");

        var times = await ReadAnnouncementTimesAsync(db, announcement.Id);
        Assert.True(times.UpdatedAt > times.CreatedAt);
    }

    [Fact]
    public async Task Applications_UpdatedAtChanges_WhenStatusChanges()
    {
        var author = await AddUserAsync("author");
        var applicant = await AddUserAsync("applicant");
        var announcement = await AddAnnouncementAsync(author.Id);
        var application = await AddApplicationAsync(announcement.Id, applicant.Id);
        await using var db = NewContext();

        var before = await db.Applications.AsNoTracking()
            .Where(a => a.Id == application.Id).Select(a => a.UpdatedAt).SingleAsync();
        await Task.Delay(100);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE applications SET status = 'rejected' WHERE id = {application.Id}");
        var after = await db.Applications.AsNoTracking()
            .Where(a => a.Id == application.Id).Select(a => a.UpdatedAt).SingleAsync();

        Assert.True(after > before);
    }

    private static Task<(DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt)> ReadAnnouncementTimesAsync(
        GiveMeTeam.Data.AppDbContext db, long id) =>
        db.Announcements.AsNoTracking()
            .Where(a => a.Id == id)
            .Select(a => new ValueTuple<DateTimeOffset, DateTimeOffset>(a.CreatedAt, a.UpdatedAt))
            .SingleAsync();
}