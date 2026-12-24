using FefuScheduleBot.Schemas;
using FefuScheduleBot.ServiceRealisation;
using Hypercube.Utilities.Dependencies;

namespace FefuScheduleBot.Services;

[Service]
public sealed class NewYearGreetingSeedService : IStartable
{
    private const string RecordId = "newYear2027";
    private static readonly TimeZoneInfo VladivostokTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("Vladivostok Standard Time");

    [Dependency] private readonly MongoService _mongoService = null!;
    [Dependency] private readonly FefuService _fefuService = null!;

    public Task Start(CancellationToken token)
    {
        var localNow = _fefuService.LocalTime;
        var localTarget = DateTime.SpecifyKind(
            new DateTime(2026, 12, 31, 23, 59, 50),
            DateTimeKind.Unspecified);

        if (localNow >= localTarget || _mongoService.HaveData<ScheduledMessages>(RecordId))
            return Task.CompletedTask;

        var targetUtc = TimeZoneInfo.ConvertTimeToUtc(localTarget, VladivostokTimeZone);

        var contactIds = _mongoService.GetData<UserSetting>()
            .Select(wrapper => long.TryParse(wrapper.Data.Id, out var id) ? id : (long?)null)
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();

        var record = _mongoService.GetData<ScheduledMessages>(RecordId);

        record.Mutate(draft =>
        {
            draft.TargetData = targetUtc;
            draft.RetryCount = 0;
            draft.FailedContactIds = [];
            draft.ContactIds = contactIds;
            draft.Content = """
                            С Новым годом, {Name}
                            Желаю, чтобы Артемьева прочитала курсач по диагонали, пайплайн Решетнева не падал при билдинге, и оставалось время на сон
                            С любовью, бот по отправке расписания и его скромный механик Тесми
                            """;
        });

        return Task.CompletedTask;
    }
}