using Microsoft.Extensions.Options;

namespace LabTrack.Services.Email;

/// <summary>
/// Sends the queued emails in the background, one at a time. A failed email is tried twice more
/// (after 10 seconds, then 1 minute); after that it is logged and shown in Settings, and the next one goes.
/// </summary>
public sealed class EmailSenderService : BackgroundService
{
    private static readonly TimeSpan[] RetryAfter = [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1)];

    private readonly IEmailQueue _queue;
    private readonly IMailTransport _transport;
    private readonly EmailStatus _status;
    private readonly TimeProvider _clock;
    private readonly IOptionsMonitor<EmailOptions> _options;
    private readonly ILogger<EmailSenderService> _log;

    public EmailSenderService(IEmailQueue queue, IMailTransport transport, EmailStatus status, TimeProvider clock,
        IOptionsMonitor<EmailOptions> options, ILogger<EmailSenderService> log)
    {
        _queue = queue;
        _transport = transport;
        _status = status;
        _clock = clock;
        _options = options;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var message in _queue.Reader.ReadAllAsync(stoppingToken))
                await SendWithRetriesAsync(message, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // shutting down
        }
    }

    private async Task SendWithRetriesAsync(EmailMessage message, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            if (!_options.CurrentValue.Enabled) return; // turned off while it waited
            try
            {
                await _transport.SendAsync(message, ct);
                _status.Success(_clock.GetUtcNow().UtcDateTime);
                _log.LogInformation("Email \"{Subject}\" sent to {To}", message.Subject, message.ToAddress);
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                if (attempt < RetryAfter.Length)
                {
                    _log.LogWarning("Email to {To} failed ({Error}); trying again in {Delay}", message.ToAddress, ex.Message, RetryAfter[attempt]);
                    await Task.Delay(RetryAfter[attempt], ct);
                    continue;
                }
                var why = EmailRules.Explain(ex);
                _status.Failure(_clock.GetUtcNow().UtcDateTime, why);
                _log.LogError(ex, "Email \"{Subject}\" to {To} could not be sent: {Why}", message.Subject, message.ToAddress, why);
                return;
            }
        }
    }
}
