using System.Net.Http.Headers;
using System.Net.Http.Json;
using MedCore.Application.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MedCore.Infrastructure.Messaging;

/// <summary>
/// Delivers through Resend when an API key is configured. Without a key it
/// writes the message to a local outbox folder, which is what developers and the
/// integration tests read: no real mail leaves the machine, and codes are never
/// written to the log.
/// </summary>
public class EmailSender : IEmailSender
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<EmailSender> _logger;
    private readonly string _outboxPath;

    public EmailSender(IHttpClientFactory httpClientFactory, IConfiguration configuration, ILogger<EmailSender> logger)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _logger = logger;
        _outboxPath = configuration["Storage:OutboxPath"] ?? Path.Combine(AppContext.BaseDirectory, "var", "outbox");
    }

    public async Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        var apiKey = _configuration["Email:ResendApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            await WriteToOutboxAsync(message, ct);
            return;
        }

        var client = _httpClientFactory.CreateClient("resend");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        var payload = new
        {
            from = _configuration["Email:From"] ?? "MedCore HMS <no-reply@medcore.local>",
            to = new[] { message.To },
            subject = message.Subject,
            html = message.HtmlBody,
            text = message.TextBody
        };

        var response = await client.PostAsJsonAsync("https://api.resend.com/emails", payload, ct);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            _logger.LogError("Resend rejected an email to {Recipient}: {Status} {Body}", Mask(message.To), (int)response.StatusCode, body);
            throw new InvalidOperationException($"Email delivery failed with status {(int)response.StatusCode}.");
        }
    }

    private async Task WriteToOutboxAsync(EmailMessage message, CancellationToken ct)
    {
        Directory.CreateDirectory(_outboxPath);
        var id = $"{DateTime.UtcNow:yyyyMMddTHHmmssfff}-{Guid.NewGuid():N}";
        var payload = new
        {
            id,
            to = message.To,
            subject = message.Subject,
            html = message.HtmlBody,
            text = message.TextBody,
            sentAt = DateTimeOffset.UtcNow
        };

        await File.WriteAllTextAsync(Path.Combine(_outboxPath, $"{id}.json"), System.Text.Json.JsonSerializer.Serialize(payload), ct);
        _logger.LogInformation("Email to {Recipient} written to the local outbox ({Id})", Mask(message.To), id);
    }

    private static string Mask(string email)
    {
        var at = email.IndexOf('@');
        return at <= 1 ? "***" : $"{email[0]}***{email[(at - 1)..]}";
    }
}
