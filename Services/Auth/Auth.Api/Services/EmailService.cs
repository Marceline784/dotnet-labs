using System.Collections.Concurrent;

namespace Auth.Api.Services;

public interface IEmailService
{
    Task SendAsync(string to, string subject, string body, CancellationToken ct = default);
}

public sealed record MailMessageRecord(DateTime SentAt, string To, string Subject, string Body);

/// <summary>Поштова скринька для розробки: листи не відправляються, а логуються й доступні в GET /auth/dev/mailbox (лише Development).</summary>
public sealed class DevMailbox
{
    private readonly ConcurrentQueue<MailMessageRecord> _messages = new();

    public void Add(MailMessageRecord message)
    {
        _messages.Enqueue(message);
        while (_messages.Count > 50 && _messages.TryDequeue(out _)) { }
    }

    public IReadOnlyList<MailMessageRecord> Latest => _messages.Reverse().ToList();
}

public sealed class MockEmailService(DevMailbox mailbox, ILogger<MockEmailService> logger) : IEmailService
{
    public Task SendAsync(string to, string subject, string body, CancellationToken ct = default)
    {
        mailbox.Add(new MailMessageRecord(DateTime.UtcNow, to, subject, body));
        logger.LogInformation("MOCK EMAIL to {To}: {Subject}. {Body}", to, subject, body);
        return Task.CompletedTask;
    }
}
