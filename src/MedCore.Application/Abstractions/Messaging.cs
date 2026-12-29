namespace MedCore.Application.Abstractions;

public record EmailMessage(string To, string Subject, string HtmlBody, string TextBody);

public record SmsMessage(string To, string Body);

public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken ct = default);
}

public interface ISmsSender
{
    Task SendAsync(SmsMessage message, CancellationToken ct = default);
}

/// <summary>
/// Pushes realtime events to connected clients (SignalR in the API layer).
/// </summary>
public interface IRealtimeNotifier
{
    Task NotifyUserAsync(Guid userId, string eventName, object payload, CancellationToken ct = default);
    Task NotifyHospitalAsync(Guid hospitalId, string eventName, object payload, CancellationToken ct = default);
}
