using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace MedCore.Api.Hubs;

/// <summary>
/// Realtime channel for notifications. Every connection joins a room for its
/// user and, when it has one, a room for its hospital, so a hospital-wide alert
/// reaches the right screens without a broadcast to everyone.
/// </summary>
[Authorize]
public class NotificationHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        var userId = Context.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        var hospitalId = Context.User?.FindFirst("hospital_id")?.Value;

        if (!string.IsNullOrWhiteSpace(userId)) await Groups.AddToGroupAsync(Context.ConnectionId, $"user:{userId}");
        if (!string.IsNullOrWhiteSpace(hospitalId)) await Groups.AddToGroupAsync(Context.ConnectionId, $"hospital:{hospitalId}");

        await base.OnConnectedAsync();
    }
}
