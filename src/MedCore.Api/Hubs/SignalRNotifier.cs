using MedCore.Application.Abstractions;
using Microsoft.AspNetCore.SignalR;

namespace MedCore.Api.Hubs;

public class SignalRNotifier(IHubContext<NotificationHub> hub) : IRealtimeNotifier
{
    public Task NotifyUserAsync(Guid userId, string eventName, object payload, CancellationToken ct = default) =>
        hub.Clients.Group($"user:{userId}").SendAsync(eventName, payload, ct);

    public Task NotifyHospitalAsync(Guid hospitalId, string eventName, object payload, CancellationToken ct = default) =>
        hub.Clients.Group($"hospital:{hospitalId}").SendAsync(eventName, payload, ct);
}
