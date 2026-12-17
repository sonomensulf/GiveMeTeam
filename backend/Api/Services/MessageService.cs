using GiveMeTeam.Data;
using GiveMeTeam.Data.Entities;
using Microsoft.EntityFrameworkCore;

public class MessageService(AppDbContext db, TimeProvider time)
{
    private const int DefaultLimit = 20;
    private const int MaxLimit = 100;
    private const int MaxBodyLength = 2000;

    public async Task<MessageListResponse> ListAsync(
        long announcementId, long currentUserId, MessageListFilter f, CancellationToken ct)
    {
        // ── 1. Проверка параметров без обращения к базе ──
        var limit = f.Limit ?? DefaultLimit;
        if (limit is < 1 or > MaxLimit)
            throw new ValidationException("invalid_limit", "Размер порции от 1 до 100");

        if (f.BeforeId is not null && f.AfterId is not null)
            throw new ValidationException("invalid_cursor",
                "Нельзя указывать before_id и after_id одновременно");

        if (f.BeforeId is < 1 || f.AfterId is < 1)
            throw new ValidationException("invalid_cursor", "Курсор должен быть не меньше 1");

        // ── 2. Объявление существует? Берём только автора и статус ──
        var announcement = await db.Announcements
            .AsNoTracking()
            .Where(a => a.Id == announcementId)
            .Select(a => new { a.AuthorId, a.Status })
            .SingleOrDefaultAsync(ct);
        if (announcement is null)
            throw new NotFoundException("not_found", "Объявление не найдено");

        // ── 3. Доступ: автор или участник с заявкой accepted ──
        var hasAccess = announcement.AuthorId == currentUserId
            || await db.Applications.AnyAsync(x =>
                x.AnnouncementId == announcementId
                && x.ApplicantId == currentUserId
                && x.Status == ApplicationStatus.Accepted, ct);
        if (!hasAccess)
            throw new ForbiddenException("forbidden",
                "Чат доступен только автору объявления и принятым участникам");

        // ── 4. Чат доступен, только пока объявление активно ──
        if (!AnnouncementStatus.IsActive(announcement.Status))
            throw new ConflictException("chat_closed", "Чат недоступен: объявление закрыто");

        // ── 5. Базовый запрос: сообщения этого чата без удалённых ──
        var query = db.Messages
            .AsNoTracking()
            .Where(m => m.AnnouncementId == announcementId && m.DeletedAt == null);

        // ── 6. Курсор определяет, какие сообщения брать и в каком порядке ──
        if (f.AfterId is long after)
        {
            // Опрос: сообщения новее курсора. Берём ближайшие к курсору
            // (по возрастанию id), чтобы при накоплении более limit сообщений
            // не пропустить промежуточные. Разворачиваем ниже.
            query = query.Where(m => m.Id > after).OrderBy(m => m.Id);
        }
        else
        {
            // Открытие чата (без курсоров) или прокрутка вверх (before_id):
            // берём хвост, то есть самые новые из подходящих, по убыванию id
            if (f.BeforeId is long before)
                query = query.Where(m => m.Id < before);

            query = query.OrderByDescending(m => m.Id);
        }

        // ── 7. limit + 1: лишняя запись нужна только чтобы узнать has_more ──
        var items = await query
            .Take(limit + 1)
            .Select(m => new MessageItem(
                m.Id,
                new MessageSender(m.SenderId, m.Sender.Nickname),
                m.Body,
                m.CreatedAt))
            .ToListAsync(ct);

        var hasMore = items.Count > limit;
        if (hasMore)
            items.RemoveAt(items.Count - 1);   // отбрасываем лишнюю запись

        // ── 8. Для after_id выборка шла по возрастанию, а отдаём всегда новыми первыми ──
        if (f.AfterId is not null)
            items.Reverse();

        return new MessageListResponse(items, hasMore);
    }

    public async Task<MessageItem> SendAsync(
        long announcementId, long currentUserId, CreateMessageRequest r, CancellationToken ct)
    {
        // ── 1. Проверка данных без обращения к базе ──
        if (string.IsNullOrWhiteSpace(r.Body))
            throw new ValidationException("invalid_body", "Сообщение не может быть пустым");
        if (r.Body.Length > MaxBodyLength)
            throw new ValidationException("invalid_body", "Сообщение не длиннее 2000 символов");

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // транзакция T9
        // 1) Блокируем объявление: закрытие, исключение, выход и другие отправки
        //    в этот чат будут ждать окончания нашей транзакции
        var a = await db.Announcements
            .FromSqlInterpolated($"SELECT * FROM announcements WHERE id = {announcementId} FOR UPDATE")
            .SingleOrDefaultAsync(ct);
        if (a is null)
            throw new NotFoundException("not_found", "Объявление не найдено");

        // 2) Доступ: автор или участник с заявкой accepted
        var hasAccess = a.AuthorId == currentUserId
            || await db.Applications.AnyAsync(x =>
                x.AnnouncementId == announcementId
                && x.ApplicantId == currentUserId
                && x.Status == ApplicationStatus.Accepted, ct);
        if (!hasAccess)
            throw new ForbiddenException("forbidden",
                "Чат доступен только автору объявления и принятым участникам");

        // 3) Чат доступен, только пока объявление активно
        if (!AnnouncementStatus.IsActive(a.Status))
            throw new ConflictException("chat_closed", "Чат недоступен: объявление закрыто");

        // 4) Никнейм отправителя нужен для ответа
        var nickname = await db.Users
            .Where(u => u.Id == currentUserId)
            .Select(u => u.Nickname)
            .SingleAsync(ct);

        // 5) Вставка сообщения (id и created_at заполнит база)
        var entity = new Message
        {
            AnnouncementId = announcementId,
            SenderId = currentUserId,
            Body = r.Body.Trim()
        };
        db.Messages.Add(entity);
        await db.SaveChangesAsync(ct);

        await tx.CommitAsync(ct);

        return new MessageItem(
            entity.Id,
            new MessageSender(currentUserId, nickname),
            entity.Body,
            entity.CreatedAt);
    }

    public async Task DeleteAsync(long messageId, long currentUserId, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // транзакция T9
        // 0) Узнаём объявление сообщения (без блокировки), чтобы заблокировать его первым
        var announcementId = await db.Messages
            .AsNoTracking()
            .Where(m => m.Id == messageId)
            .Select(m => (long?)m.AnnouncementId)
            .SingleOrDefaultAsync(ct);
        if (announcementId is null)
            throw new NotFoundException("not_found", "Сообщение не найдено");

        // 1) Блокируем объявление
        var a = await db.Announcements
            .FromSqlInterpolated($"SELECT * FROM announcements WHERE id = {announcementId} FOR UPDATE")
            .SingleOrDefaultAsync(ct);
        if (a is null)
            throw new NotFoundException("not_found", "Сообщение не найдено");

        // 2) Перечитываем сообщение уже под блокировкой
        var message = await db.Messages.SingleOrDefaultAsync(m => m.Id == messageId, ct);
        if (message is null)
            throw new NotFoundException("not_found", "Сообщение не найдено");

        // 3) Права: автор объявления или отправитель, у которого ещё есть доступ к чату
        var isAuthor = a.AuthorId == currentUserId;
        var isSenderWithAccess = message.SenderId == currentUserId
            && await db.Applications.AnyAsync(x =>
                x.AnnouncementId == a.Id
                && x.ApplicantId == currentUserId
                && x.Status == ApplicationStatus.Accepted, ct);
        if (!isAuthor && !isSenderWithAccess)
            throw new ForbiddenException("forbidden",
                "Удалить сообщение может его отправитель или автор объявления");

        // 4) Уже удалённое сообщение считаем несуществующим
        if (message.DeletedAt is not null)
            throw new NotFoundException("not_found", "Сообщение не найдено");

        // 5) Чат доступен, только пока объявление активно
        if (!AnnouncementStatus.IsActive(a.Status))
            throw new ConflictException("chat_closed", "Чат недоступен: объявление закрыто");

        // 6) Мягкое удаление
        message.DeletedAt = time.GetUtcNow();
        await db.SaveChangesAsync(ct);

        await tx.CommitAsync(ct);
    }
}