using System.Globalization;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using System.Text.Json;
using FefuScheduleBot.ServiceRealisation;
using FefuScheduleBot.Environments;
using FefuScheduleBot.Models;
using Hypercube.Utilities.Debugging.Logger;
using Hypercube.Utilities.Dependencies;
using JetBrains.Annotations;

// ReSharper disable CoVariantArrayConversion

namespace FefuScheduleBot.Services;

public enum WeekType
{
    Current,
    Next
}

[Service, PublicAPI]
public class FefuService : IInitializable
{
    public DateTime LocalTime => ToLocalTime(DateTime.Now);
    public event Action? CompletedRequest; 
    
    [Dependency] private readonly EnvironmentData _environmentData = null!;
    [Dependency] private readonly Config _config = null!;
    [Dependency] private readonly Logger _logger = null!;
    
    private const string Url = "https://univer.dvfu.ru/";
    private const string ScheduleApi = "schedule/get";
    private readonly TimeZoneInfo _localTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Vladivostok Standard Time");
    private readonly HttpClient _client = new();
    private readonly List<PropertyInfo> _allDateTimeProperties = []; 

    public Task<FefuEvent[]?> GetEvents(DateTime day)
    {
        return GetEvents(day, day);
    }

    public async Task<Dictionary<int, string>> CollectAllDisciplines()
    {
        var builder = new StringBuilder();
        var disciplines = new Dictionary<int, string>();
        var currentWeek = GetStudyWeek();
        var events1 = await GetEvents(currentWeek.Start, currentWeek.End) ?? [];
        
        var nextWeek = GetStudyWeek(WeekType.Next);
        var events2 = await GetEvents(nextWeek.Start, nextWeek.End) ?? [];

        foreach (var fefuEvent in events1.Concat(events2))
            disciplines.TryAdd(fefuEvent.DisciplineId, fefuEvent.Title);

        return disciplines;
    }

    public async Task<Dictionary<int, string>> GetDisciplinesMissingFromConfig()
    {
        return (await CollectAllDisciplines()).Where((kvp) => !_config.Disciplines.ContainsKey(kvp.Key)).ToDictionary();
    }

    public string FormatDisciplines(Dictionary<int, string> disciplines)
    {
        var builder = new StringBuilder();
        
        foreach (var (id, title) in disciplines)
            builder.AppendLine($"{id}: {title}");
        
        return builder.ToString();
    }
    
    public async Task<FefuEvent[]> GetEvents(DateTime start, DateTime end)
    {
        start = start.AddDays(-1);
        end = end.AddDays(1);

        if (start >= end)
            throw new ArgumentException("start cannot be >= end");
        
        var startDate = start.Date.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
        var endDate = end.Date.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
        
        var request = new HttpRequestMessage();

        request.RequestUri = new Uri($"{Url}{ScheduleApi}?type=agendaWeek&start={startDate}&end={endDate}&groups%5B%5D=6534&ppsGuid=&facilityId=0");
        request.Method = HttpMethod.Get;

        request.Headers.Add("Accept", "application/json, text/javascript, */*; q=0.01");
        request.Headers.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:69.0) Gecko/20100101 Firefox/69.0");
        request.Headers.Add("Accept-Encoding", "gzip, deflate, br, zstd");
        request.Headers.Add("Accept-Language", "ru-RU,ru;q=0.9,en-US;q=0.8,en;q=0.7");
        request.Headers.Add("Connection", "keep-alive");
        request.Headers.Add("Cookie", $"_univer_identity={_environmentData.UniverId};_jwts={_environmentData.Jwts};LtpaToken2={_environmentData.LtpaToken};");
        request.Headers.Add("X-Requested-With", "XMLHttpRequest");
        
        _logger.Info("Sending fefu request");
        var response = await _client.SendAsync(request);
        var content = await response.Content.ReadAsStringAsync();
        
        try
        {
            var returning = RepairFefuScheduleData(JsonSerializer.Deserialize<FefuScheduleData>(content)!).Events;
            _logger.Info("The data was successfully deserialized");
            CompletedRequest?.Invoke();
            
            return returning;
        }
        catch (Exception e)
        {
            throw new SerializationException($"An error occurred during data deserialization. Content:\n{content}");
        }
    }

    private FefuScheduleData RepairFefuScheduleData(FefuScheduleData data)
    {
        foreach (var @event in data.Events)
        {
            foreach (var property in _allDateTimeProperties)
            {
                var value = property.GetValue(@event);
                if (value is null) continue;
                
                property.SetValue(@event, ToLocalTime((DateTime)value));
            }   
        }
        
        return data;
    }

    public Week GetStudyWeek()
    {
        return GetStudyWeek(LocalTime);
    }
    
    public Week GetStudyWeek(WeekType weekType)
    {
        return weekType == WeekType.Current
            ? GetStudyWeek() 
            : GetStudyWeek(LocalTime.AddDays(7));
    }
    
    public Week GetStudyWeek(DateTime date, bool useSunday = false)
    {
        var myCal = CultureInfo.InvariantCulture.Calendar;
        var dayOfWeek = myCal.GetDayOfWeek(date);

        if (dayOfWeek != DayOfWeek.Sunday)
            return new Week(date.AddDays(-((int)dayOfWeek - 1)).Date, date.AddDays(6 + (useSunday ? 1 : 0) - (int)dayOfWeek).Date);
        
        if (useSunday)
            return new Week(date.AddDays(-6).Date, date.Date);
            
        var first = date.AddDays(1).Date;
        var end = first.AddDays(5).Date;
        return new Week(first, end);
    }

    public DateTime ToLocalTime(DateTime time, bool isUtc = false)
    {
        return TimeZoneInfo.ConvertTimeFromUtc(isUtc ? time : time.ToUniversalTime(), _localTimeZone);
    }

    public async Task<Schedule> GetSchedule(WeekType weekType)
    {
        var week = GetStudyWeek(weekType);
        var events = await GetEvents(week.Start, week.End);

        return new Schedule(week, events);
    }

    public DateTime GetNextSendDateTime(
        DateTime utcNow,
        DayOfWeek targetDayOfWeek,
        TimeOnly sendTime)
    {
        var normalizedNowUtc = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        var localNow = TimeZoneInfo.ConvertTimeFromUtc(normalizedNowUtc, _localTimeZone);

        var localCandidate = new DateTime(
            DateOnly.FromDateTime(localNow),
            sendTime,
            DateTimeKind.Unspecified);

        var daysUntilTarget = ((int)targetDayOfWeek - (int)localNow.DayOfWeek + 7) % 7;
        localCandidate = localCandidate.AddDays(daysUntilTarget);

        if (localCandidate <= localNow)
            localCandidate = localCandidate.AddDays(7);

        return TimeZoneInfo.ConvertTimeToUtc(localCandidate, _localTimeZone);
    }
    
    public DateTime GetNextSendDateTime(
        DayOfWeek targetDayOfWeek,
        TimeOnly sendTime)
    {
        return GetNextSendDateTime(DateTime.UtcNow, targetDayOfWeek, sendTime);
    }
    
    public Schedule FilterBySubgroups(Schedule schedule, string[] subgroups)
    {
        return schedule.UseSubgroups(subgroups, _config.CommonDisciplines);
    }
    
    public void Init()
    {
        var type = typeof(FefuEvent);
        var targetType = typeof(DateTime);
        
        foreach (var property in type.GetProperties())
        {
            if (property.PropertyType != targetType) continue;
            _allDateTimeProperties.Add(property);
        }
    }
}