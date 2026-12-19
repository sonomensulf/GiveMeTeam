using static ApiHelpers;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;

public static class MessageEndpoints
{
    public static void MapMessageEndpoints(this WebApplication app)
    {
        app.MapGet("/announcements/{id:long}/messages", ListMessages)
            .RequireAuthorization()
            .WithTags("Messages")
            .WithSummary("Получение сообщений чата")
            .WithDescription("Возвращает сообщения чата с поддержкой курсорной пагинации.");

        app.MapPost("/announcements/{id:long}/messages", SendMessage)
            .RequireAuthorization()
            .WithTags("Messages")
            .WithSummary("Отправка сообщения в чат")
            .WithDescription("Отправляет сообщение автору объявления и принятым участникам.");

        app.MapDelete("/messages/{id:long}", DeleteMessage)
            .RequireAuthorization()
            .WithTags("Messages")
            .WithSummary("Удаление сообщения из чата")
            .WithDescription("Удаляет сообщение отправителя или автора объявления (если удаляет сам автор).");
    }

    private static async Task<IResult> ListMessages(
        long id,
        ClaimsPrincipal principal,
        MessageService service,
        CancellationToken ct,
        [FromQuery(Name = "before_id")] long? beforeId = null,
        [FromQuery(Name = "after_id")] long? afterId = null,
        [FromQuery(Name = "limit")] int? limit = null)
    {
        // id пользователя берём из cookie-сессии
        if (CurrentUserId(principal) is not long userId) return Unauthorized();

        var filter = new MessageListFilter(beforeId, afterId, limit);

        var result = await service.ListAsync(id, userId, filter, ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> SendMessage(
        long id,
        CreateMessageRequest request,
        ClaimsPrincipal principal,
        MessageService service,
        CancellationToken ct)
    {
        // id отправителя берём из cookie-сессии, а не из тела запроса
        if (CurrentUserId(principal) is not long userId) return Unauthorized();

        var result = await service.SendAsync(id, userId, request, ct);
        return Results.Created($"/announcements/{id}/messages", result);
    }

    private static async Task<IResult> DeleteMessage(
        long id,
        ClaimsPrincipal principal,
        MessageService service,
        CancellationToken ct)
    {
        if (CurrentUserId(principal) is not long userId) return Unauthorized();

        await service.DeleteAsync(id, userId, ct);
        return Results.NoContent();
    }
}

public record MessageListFilter(long? BeforeId, long? AfterId, int? Limit);

public record MessageSender(long Id, string Nickname);

public record MessageItem(
    long Id,
    MessageSender Sender,
    string Body,
    DateTimeOffset CreatedAt);

public record MessageListResponse(
    IReadOnlyList<MessageItem> Items,
    bool HasMore);

public record CreateMessageRequest(string? Body);