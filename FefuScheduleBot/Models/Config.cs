using System.Drawing;
using System.Text.Json.Serialization;

namespace FefuScheduleBot.Models;

[Serializable]
public class Config
{
    [JsonPropertyName("loggerTimeZoneId")]
    public required string LoggerTimeZoneId { get; set; }

    [JsonPropertyName("autoScheduleSend")]
    public AutoScheduleSendConfig AutoScheduleSend { get; set; }

    [JsonPropertyName("commonDisciplines")]
    public required int[] CommonDisciplines { get; set; }

    [JsonPropertyName("disciplines")]
    public required Dictionary<int, string> Disciplines { get; set; }

    [JsonPropertyName("typeDisciplinesByColors")]
    public required Dictionary<string, Color> TypeLessonByColors { get; set; }

    [JsonPropertyName("abbreviationTypeLessons")]
    public required Dictionary<string, string> AbbreviationTypeLessons { get; set; }

    [JsonPropertyName("subgroups")]
    public required string[] Subgroups { get; set; }

    [JsonPropertyName("maxButtonsInRow")]
    public required int MaxButtonsInRow { get; set; }
}

[Serializable]
public class AutoScheduleSendConfig
{
    [JsonPropertyName("dayOfWeek")]
    [JsonConverter(typeof(JsonStringEnumConverter<DayOfWeek>))]
    public required DayOfWeek DayOfWeek { get; set; }

    [JsonPropertyName("time")]
    public required TimeOnly Time { get; set; }
}