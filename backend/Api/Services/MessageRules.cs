public static class MessageRules
{
    public const int MaxBodyLength = 2000;

    // 400: текст сообщения не пустой и не длиннее 2000 символов
    public static void EnsureBodyValid(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
            throw new ValidationException("invalid_body", "Сообщение не может быть пустым");
        if (body.Length > MaxBodyLength)
            throw new ValidationException("invalid_body", "Сообщение не длиннее 2000 символов");
    }

    // 403: чат доступен только автору объявления и принятым участникам
    public static void EnsureHasChatAccess(bool hasAccess)
    {
        if (!hasAccess)
            throw new ForbiddenException("forbidden",
                "Чат доступен только автору объявления и принятым участникам");
    }

    // 409: чат доступен, только пока объявление активно (open или full)
    public static void EnsureChatActive(string announcementStatus)
    {
        if (!AnnouncementStatus.IsActive(announcementStatus))
            throw new ConflictException("chat_closed", "Чат недоступен: объявление закрыто");
    }

    // 404: уже удалённое сообщение считается несуществующим
    public static void EnsureNotDeleted(DateTimeOffset? deletedAt)
    {
        if (deletedAt is not null)
            throw new NotFoundException("not_found", "Сообщение не найдено");
    }

    // 403: удалить сообщение может автор объявления
    // или отправитель, у которого ещё есть доступ к чату
    public static void EnsureCanDelete(bool isAuthor, bool isSenderWithAccess)
    {
        if (!isAuthor && !isSenderWithAccess)
            throw new ForbiddenException("forbidden",
                "Удалить сообщение может его отправитель или автор объявления");
    }
}