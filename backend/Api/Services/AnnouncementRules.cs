public static class AnnouncementRules
{
    public const int MaxAnnouncementsPerAuthor = 10;

    public static void EnsureAnnouncementLimit(int total)
    {
        if (total >= MaxAnnouncementsPerAuthor)
            throw new ConflictException("announcement_limit", "Нельзя иметь более 10 объявлений");
    }

    public static void EnsureAuthorAge(DateOnly birthDate, int minAge, DateOnly today)
    {
        if (AgeCalculator.FullYears(birthDate, today) < minAge)
            throw new ConflictException("age_restricted",
                "Ваш возраст не подходит для выбранной возрастной категории");
    }

    public static void EnsureNoOtherActiveAnnouncement(bool hasActiveAnnouncement)
    {
        if (hasActiveAnnouncement)
            throw new ConflictException("active_announcement_exists", "У вас уже есть активное объявление");
    }

    public static void EnsureAuthorNotInAcceptedGroup(bool hasAcceptedApplication)
    {
        if (hasAcceptedApplication)
            throw new ConflictException("already_in_group",
                "Вы уже состоите в группе и не можете создать или активировать объявление");
    }

    public static void EnsureMaxParticipants(int participants, int maxParticipants)
    {
        if (maxParticipants < participants)
            throw new ConflictException("max_participants_too_small",
                "Размер группы не может быть меньше текущего числа участников");
    }

    public static void EnsureFieldsEditable(bool restrictedFieldsChanged, bool hasApplications)
    {
        if (restrictedFieldsChanged && hasApplications)
            throw new ConflictException("fields_locked",
                "Игру, режим, возрастную категорию и языки нельзя менять, если есть заявки");
    }

    public static void EnsureCanDelete(string status)
    {
        if (status != AnnouncementStatus.Closed)
            throw new ConflictException("invalid_status_transition", "Удалять можно только закрытое объявление");
    }
}
