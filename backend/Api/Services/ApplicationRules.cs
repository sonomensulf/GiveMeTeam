public static class ApplicationRules
{
    public const int MaxPendingApplications = 5;

    // 403: действие доступно только автору объявления
    public static void EnsureIsAuthor(long authorId, long currentUserId, string message)
    {
        if (authorId != currentUserId)
            throw new ForbiddenException("forbidden", message);
    }

    // 403: действие доступно только заявителю
    public static void EnsureIsApplicant(long applicantId, long currentUserId, string message)
    {
        if (applicantId != currentUserId)
            throw new ForbiddenException("forbidden", message);
    }

    // Заявки принимаются только в объявление со статусом open
    public static void EnsureAnnouncementOpen(string announcementStatus)
    {
        if (announcementStatus != AnnouncementStatus.Open)
            throw new ConflictException("announcement_not_open",
                "Заявки принимаются только в объявления со статусом open");
    }

    public static void EnsureNotOwnAnnouncement(long authorId, long applicantId)
    {
        if (authorId == applicantId)
            throw new ConflictException("own_announcement",
                "Нельзя подать заявку на собственное объявление");
    }

    public static void EnsureApplicantAge(DateOnly birthDate, int minAge, DateOnly today)
    {
        if (AgeCalculator.FullYears(birthDate, today) < minAge)
            throw new ConflictException("age_restricted",
                "Ваш возраст не подходит для выбранной возрастной категории");
    }

    // Участник группы (есть заявка accepted) не может подавать заявки
    public static void EnsureApplicantNotInGroup(bool hasAcceptedApplication)
    {
        if (hasAcceptedApplication)
            throw new ConflictException("already_in_group",
                "Вы состоите в группе и не можете подавать заявки");
    }

    // Автор активного объявления не может подавать заявки
    public static void EnsureApplicantHasNoActiveAnnouncement(bool hasActiveAnnouncement)
    {
        if (hasActiveAnnouncement)
            throw new ConflictException("active_announcement_exists",
                "У вас есть активное объявление, вы не можете подавать заявки");
    }

    // После rejected повторная заявка на это объявление запрещена (после withdrawn разрешена)
    public static void EnsureNotRejectedBefore(bool hasRejectedApplication)
    {
        if (hasRejectedApplication)
            throw new ConflictException("application_rejected",
                "Ваша заявка на это объявление была отклонена, повторная подача запрещена");
    }

    public static void EnsureNoActiveApplication(bool hasActiveApplication)
    {
        if (hasActiveApplication)
            throw new ConflictException("application_exists",
                "Вы уже подали заявку на это объявление");
    }

    public static void EnsurePendingLimit(int pendingCount)
    {
        if (pendingCount >= MaxPendingApplications)
            throw new ConflictException("pending_limit",
                "Нельзя иметь более 5 заявок в ожидании");
    }

    // participants — автор + принятые заявки (до принятия новой)
    public static void EnsureFreeSlot(int participants, int maxParticipants)
    {
        if (participants >= maxParticipants)
            throw new ConflictException("group_full", "В группе нет свободных мест");
    }

    // При принятии: заявитель уже в другой группе
    public static void EnsureCandidateNotInOtherGroup(bool hasAcceptedApplication)
    {
        if (hasAcceptedApplication)
            throw new ConflictException("already_in_group",
                "Пользователь уже состоит в другой группе");
    }

    // При принятии: у заявителя есть собственное активное объявление
    public static void EnsureCandidateHasNoActiveAnnouncement(bool hasActiveAnnouncement)
    {
        if (hasActiveAnnouncement)
            throw new ConflictException("active_announcement_exists",
                "У пользователя есть активное объявление");
    }
}