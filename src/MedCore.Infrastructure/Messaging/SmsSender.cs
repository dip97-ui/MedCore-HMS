using System.Net.Http.Headers;
using System.Text;
using MedCore.Application.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MedCore.Infrastructure.Messaging;

public class SmsSender : ISmsSender
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<SmsSender> _logger;
    private readonly string _outboxPath;

    public SmsSender(IHttpClientFactory httpClientFactory, IConfiguration configuration, ILogger<SmsSender> logger)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _logger = logger;
        _outboxPath = configuration["Storage:OutboxPath"] ?? Path.Combine(AppContext.BaseDirectory, "var", "outbox");
    }

    public async Task SendAsync(SmsMessage message, CancellationToken ct = default)
    {
        var sid = _configuration["Sms:TwilioAccountSid"];
        var token = _configuration["Sms:TwilioAuthToken"];
        var from = _configuration["Sms:TwilioFrom"];

        if (string.IsNullOrWhiteSpace(sid) || string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(from))
        {
            await WriteToOutboxAsync(message, ct);
            return;
        }

        var client = _httpClientFactory.CreateClient("twilio");
        var credentials = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{sid}:{token}"));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", credentials);

        var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["To"] = message.To,
            ["From"] = from,
            ["Body"] = message.Body
        });

        var response = await client.PostAsync($"https://api.twilio.com/2010-04-01/Accounts/{sid}/Messages.json", content, ct);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogError("Twilio rejected an SMS: {Status}", (int)response.StatusCode);
            throw new InvalidOperationException($"SMS delivery failed with status {(int)response.StatusCode}.");
        }
    }

    private async Task WriteToOutboxAsync(SmsMessage message, CancellationToken ct)
    {
        Directory.CreateDirectory(_outboxPath);
        var id = $"{DateTime.UtcNow:yyyyMMddTHHmmssfff}-{Guid.NewGuid():N}";
        var payload = new { id, to = message.To, body = message.Body, sentAt = DateTimeOffset.UtcNow };
        await File.WriteAllTextAsync(Path.Combine(_outboxPath, $"sms-{id}.json"), System.Text.Json.JsonSerializer.Serialize(payload), ct);
        _logger.LogInformation("SMS written to the local outbox ({Id})", id);
    }
}
