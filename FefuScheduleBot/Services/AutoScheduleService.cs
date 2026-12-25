using FefuScheduleBot.Models;
using FefuScheduleBot.Schemas;
using FefuScheduleBot.ServiceRealisation;
using FefuScheduleBot.TelegramBotComponents.States;
using Hypercube.Utilities.Dependencies;
using JetBrains.Annotations;
using Telegram.Bot.Exceptions;

namespace FefuScheduleBot.Services;

[Service, PublicAPI]
public class AutoScheduleService : IStartable
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(15);
    private const int MaxConcurrency = 8;

    [Dependency] private readonly MongoService _mongoService = null!;
    [Dependency] private readonly FefuService _fefuService = null!;
    [Dependency] private readonly Config _config = null!;
    [Dependency] private readonly DependenciesContainer _container = null!;

    private readonly SemaphoreSlim _sendLimiter = new(MaxConcurrency, MaxConcurrency);

    public async Task Start(CancellationToken token)
    {
        using var timer = new PeriodicTimer(PollInterval);

        await ProcessDueUsersAsync(token);

        while (await timer.WaitForNextTickAsync(token))
            await ProcessDueUsersAsync(token);
    }

    private async Task ProcessDueUsersAsync(CancellationToken token)
    {
        var nowUtc = DateTime.UtcNow;
        var dueUsers = _mongoService.GetData<UserSetting>()
            .Where(record =>
                record.Data is { IsAutoScheduleSendEnabled: true, Subgroups.Count: > 0, NextScheduleSendAt: { } nextSendAt } &&
                NormalizeUtc(nextSendAt) <= nowUtc)
            .ToList();

        if (dueUsers.Count == 0)
            return;

        var tasks = dueUsers
            .Select(userSettings => ProcessUserWithLimitAsync(userSettings, _config.AutoScheduleSend, nowUtc, token))
            .ToArray();

        await Task.WhenAll(tasks);
    }

    private async Task ProcessUserWithLimitAsync(
        DataWrapper<UserSetting> userSettings,
        AutoScheduleSendConfig autoSend,
        DateTime nowUtc,
        CancellationToken token)
    {
        await _sendLimiter.WaitAsync(token);

        try
        {
            await ProcessUserAsync(userSettings, autoSend, nowUtc, token);
        }
        finally
        {
            _sendLimiter.Release();
        }
    }

    private async Task ProcessUserAsync(
        DataWrapper<UserSetting> userSettings,
        AutoScheduleSendConfig autoSend,
        DateTime nowUtc,
        CancellationToken token)
    {
        if (token.IsCancellationRequested)
            return;

        if (!long.TryParse(userSettings.Data.Id, out var chatId))
            return;

        var personalSubgroups = userSettings.Data.Subgroups.ToArray();
        var sendScheduleState = new SendSchedule();
        _container.Inject(sendScheduleState);

        try
        {
            await sendScheduleState.StartSending(WeekType.Current, personalSubgroups, chatId);
        }
        catch (ApiRequestException ex) when (ex.ErrorCode == 429)
        {
            var retryAfter = ex.Parameters?.RetryAfter;
            var retryAtUtc = retryAfter.HasValue
                ? nowUtc.AddSeconds(retryAfter.Value + 1)
                : nowUtc.Add(GetRetryDelay(userSettings.Data.RetryCount + 1));

            RescheduleAt(userSettings, retryAtUtc, incrementRetry: false);
            return;
        }
        catch
        {
            RescheduleFailed(userSettings, nowUtc);
            return;
        }

        var nextSendAtUtc = _fefuService.GetNextSendDateTime(nowUtc, autoSend.DayOfWeek, autoSend.Time);

        userSettings.Mutate(draft =>
        {
            draft.NextScheduleSendAt = nextSendAtUtc;
            draft.RetryCount = 0;
        });
    }

    private static void RescheduleFailed(DataWrapper<UserSetting> record, DateTime nowUtc)
    {
        var delay = GetRetryDelay(record.Data.RetryCount + 1);
        RescheduleAt(record, nowUtc.Add(delay), incrementRetry: true);
    }

    private static void RescheduleAt(DataWrapper<UserSetting> record, DateTime retryAtUtc, bool incrementRetry)
    {
        var normalizedUtc = NormalizeUtc(retryAtUtc);

        record.Mutate(draft =>
        {
            if (incrementRetry)
                draft.RetryCount++;

            draft.NextScheduleSendAt = normalizedUtc;
        });
    }

    private static DateTime NormalizeUtc(DateTime value)
    {
        return value.Kind == DateTimeKind.Utc
            ? value
            : DateTime.SpecifyKind(value, DateTimeKind.Utc);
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