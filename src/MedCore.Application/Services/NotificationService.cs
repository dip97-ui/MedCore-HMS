using MedCore.Application.Abstractions;
using MedCore.Application.Common;
using MedCore.Application.Dtos;
using MedCore.Application.Repositories;
using MedCore.Domain;
using MedCore.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MedCore.Application.Services;

/// <summary>
/// One place that turns a domain event into the channels the PRD asks for:
/// an in-app row, a realtime push, and optionally email or SMS. Handlers are
/// independent, so a failed SMS never swallows the email.
/// </summary>
public class NotificationService(
    INotificationRepository notifications,
    IUserRepository users,
    IRealtimeNotifier realtime,
    IEmailSender emailSender,
    ISmsSender smsSender,
    IUnitOfWork unitOfWork,
    ILogger<NotificationService> logger)
{
    public async Task NotifyAsync(
        Guid? userId,
        Guid hospitalId,
        NotificationType type,
        string title,
        string body,
        string? entityType = null,
        string? entityId = null,
        bool sendEmail = false,
        bool sendSms = false,
        CancellationToken ct = default)
    {
        if (userId is null) return;

        var user = await users.FindAsync(userId.Value, ct);
        if (user is null) return;

        var row = new Notification
        {
            HospitalId = hospitalId,
            UserId = user.Id,
            Type = type,
            Channel = NotificationChannel.InApp,
            Title = title,
            Body = body,
            EntityType = entityType,
            EntityId = entityId,
            SentAt = DateTimeOffset.UtcNow
        };
        await notifications.AddAsync(row, ct);
        await unitOfWork.SaveChangesAsync(ct);

        await SafeRealtimeAsync(user.Id, row, ct);

        if (sendEmail && !string.IsNullOrWhiteSpace(user.Email))
        {
            await SafeAsync(() => emailSender.SendAsync(
                new EmailMessage(user.Email, title, $"<p>{body}</p>", body), ct), "email", user.Id);
        }

        if (sendSms && !string.IsNullOrWhiteSpace(user.Phone))
        {
            await SafeAsync(() => smsSender.SendAsync(new SmsMessage(user.Phone!, body), ct), "sms", user.Id);
        }
    }

    public async Task NotifyRoleAsync(
        Guid hospitalId, Role role, NotificationType type, string title, string body,
        string? entityType = null, string? entityId = null, CancellationToken ct = default)
    {
        var recipients = await users.Query()
            .Where(u => u.HospitalId == hospitalId && u.Role == role && u.IsActive && u.DeletedAt == null)
            .Select(u => u.Id)
            .ToListAsync(ct);

        foreach (var recipientId in recipients)
            await NotifyAsync(recipientId, hospitalId, type, title, body, entityType, entityId, ct: ct);
    }

    public async Task<PagedResult<NotificationDto>> ListAsync(Guid userId, bool unreadOnly, int page, int pageSize, CancellationToken ct = default)
    {
        var query = notifications.Query().Where(n => n.UserId == userId);
        if (unreadOnly) query = query.Where(n => n.ReadAt == null);

        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(n => n.CreatedAt)
            .Skip((Math.Max(page, 1) - 1) * pageSize).Take(pageSize).ToListAsync(ct);

        return new PagedResult<NotificationDto>(
            rows.Select(n => new NotificationDto(n.Id, n.Type, n.Channel, n.Title, n.Body, n.EntityType, n.EntityId, n.CreatedAt, n.ReadAt)).ToList(),
            Math.Max(page, 1), pageSize, total);
    }

    public async Task<int> UnreadCountAsync(Guid userId, CancellationToken ct = default) =>
        await notifications.UnreadCountAsync(userId, ct);

    public async Task MarkReadAsync(Guid userId, Guid notificationId, CancellationToken ct = default)
    {
        var row = await notifications.FindAsync(notificationId, ct);
        if (row is null || row.UserId != userId) return;
        row.ReadAt ??= DateTimeOffset.UtcNow;
        notifications.Update(row);
        await unitOfWork.SaveChangesAsync(ct);
    }

    public async Task MarkAllReadAsync(Guid userId, CancellationToken ct = default)
    {
        var rows = await notifications.Query().Where(n => n.UserId == userId && n.ReadAt == null).ToListAsync(ct);
        foreach (var row in rows)
        {
            row.ReadAt = DateTimeOffset.UtcNow;
            notifications.Update(row);
        }
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task SafeRealtimeAsync(Guid userId, Notification row, CancellationToken ct) =>
        await SafeAsync(() => realtime.NotifyUserAsync(userId, "notification", new
        {
            id = row.Id,
            type = row.Type.ToString(),
            title = row.Title,
            body = row.Body,
            entityType = row.EntityType,
            entityId = row.EntityId,
            createdAt = row.CreatedAt
        }, ct), "realtime", userId);

    private async Task SafeAsync(Func<Task> action, string channel, Guid userId)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            // Delivery is best effort: the in-app row is already stored and the
            // caller's business transaction must not fail because a provider is down.
            logger.LogWarning(ex, "Notification {Channel} delivery failed for user {UserId}", channel, userId);
        }
    }
}
