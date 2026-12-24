using FefuScheduleBot.Schemas;
using FefuScheduleBot.ServiceRealisation;
using Hypercube.Utilities.Dependencies;
using Telegram.Bot;

namespace FefuScheduleBot.Services;

[Service]
public class ScheduledMessageService : IStartable
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(15);

    [Dependency] private readonly MongoService _mongoService = null!;
    [Dependency] private readonly TelegramBotService _botService = null!;

    public async Task Start(CancellationToken token)
    {
        using var timer = new PeriodicTimer(PollInterval);

        await ProcessDueMessagesAsync(token);

        while (await timer.WaitForNextTickAsync(token))
            await ProcessDueMessagesAsync(token);
    }

    private async Task ProcessDueMessagesAsync(CancellationToken token)
    {
        var nowUtc = DateTime.UtcNow;
        var dueMessages = _mongoService.GetData<ScheduledMessages>()
            .Where(record => record.Data.TargetData <= nowUtc)
            .ToList();

        foreach (var record in dueMessages)
        {
            if (token.IsCancellationRequested)
                return;

            var failedIds = await SendToRecipientsAsync(record.Data, token);

            if (failedIds.Count == 0)
            {
                await _mongoService.DeleteAsync<ScheduledMessages>(record.Data.Id, token);
                continue;
            }

            RescheduleFailed(record, failedIds, nowUtc);
        }
    }

    private async Task<List<long>> SendToRecipientsAsync(ScheduledMessages message, CancellationToken token)
    {
        var recipients = message.FailedContactIds is { Count: > 0 }
            ? message.FailedContactIds
            : message.ContactIds;

        var failedIds = new List<long>();

        foreach (var contactId in recipients)
        {
            if (token.IsCancellationRequested)
                return failedIds;

            var content = await FormatContentAsync(message.Content, contactId, token);
            var sent = await _botService.SendSafeMessage(contactId, content);
            if (!sent)
                failedIds.Add(contactId);
        }

        return failedIds;
    }

    private async Task<string> FormatContentAsync(string template, long contactId, CancellationToken token)
    {
        if (!template.Contains("{Name}", StringComparison.Ordinal))
            return template;

        var displayName = await ResolveDisplayNameAsync(contactId, token);
        return template.Replace("{Name}", displayName, StringComparison.Ordinal);
    }

    private async Task<string> ResolveDisplayNameAsync(long contactId, CancellationToken token)
    {
        try
        {
            var chat = await _botService.Client.GetChat(contactId, cancellationToken: token);

            if (!string.IsNullOrWhiteSpace(chat.FirstName) && !string.IsNullOrWhiteSpace(chat.LastName))
                return $"{chat.FirstName} {chat.LastName}";

            if (!string.IsNullOrWhiteSpace(chat.FirstName))
                return chat.FirstName;

            if (!string.IsNullOrWhiteSpace(chat.Title))
                return chat.Title;

            if (!string.IsNullOrWhiteSpace(chat.Username))
                return $"@{chat.Username}";
        }
        catch
        {
            return "друг";
        }

        return "друг";
    }

    private static void RescheduleFailed(
        DataWrapper<ScheduledMessages> record,
        List<long> failedIds,
        DateTime nowUtc)
    {
        var nextAttempt = record.Data.RetryCount + 1;
        var delay = GetRetryDelay(nextAttempt);

        record.Mutate(draft =>
        {
            draft.FailedContactIds = failedIds;
            draft.RetryCount = nextAttempt;
            draft.TargetData = nowUtc.Add(delay);
        });
    }

    private static TimeSpan GetRetryDelay(int attempt)
    {
        return attempt switch
        {
            1 => TimeSpan.FromMinutes(1),
            2 => TimeSpan.FromMinutes(5),
            3 => TimeSpan.FromMinutes(15),
            _ => TimeSpan.FromHours(1)
        };
    }
}