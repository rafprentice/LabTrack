using System.Threading.Channels;

namespace LabTrack.Services.Email;

/// <summary>One email waiting to go out.</summary>
public sealed record EmailMessage(string ToAddress, string ToName, string Subject, string Html, string Text);

/// <summary>
/// Emails wait here and a background sender (EmailSenderService) sends them one by one,
/// so a slow mail server never slows down a page.
/// </summary>
public interface IEmailQueue
{
    /// <summary>False when the queue is full (hundreds waiting: the mail server is down), so this one is skipped.</summary>
    bool TryEnqueue(EmailMessage message);
    ChannelReader<EmailMessage> Reader { get; }
    int Waiting { get; }
}

public sealed class EmailQueue : IEmailQueue
{
    public const int Capacity = 500;

    private readonly Channel<EmailMessage> _channel = Channel.CreateBounded<EmailMessage>(new BoundedChannelOptions(Capacity)
    {
        FullMode = BoundedChannelFullMode.Wait, // TryWrite returns false when full
        SingleReader = true
    });

    public bool TryEnqueue(EmailMessage message) => _channel.Writer.TryWrite(message);
    public ChannelReader<EmailMessage> Reader => _channel.Reader;
    public int Waiting => _channel.Reader.Count;
}

/// <summary>What happened to the emails since LabTrack started (shown to the Admin in Settings).</summary>
public sealed class EmailStatus
{
    private readonly object _lock = new();
    public int Sent { get; private set; }
    public int Failed { get; private set; }
    public DateTime? LastSentAtUtc { get; private set; }
    public DateTime? LastFailedAtUtc { get; private set; }
    public string? LastError { get; private set; }

    public void Success(DateTime atUtc) { lock (_lock) { Sent++; LastSentAtUtc = atUtc; } }

    public void Failure(DateTime atUtc, string error) { lock (_lock) { Failed++; LastFailedAtUtc = atUtc; LastError = error; } }
}
