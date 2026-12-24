namespace FefuScheduleBot.Schemas;

using JetBrains.Annotations;

[Serializable, Collection("ScheduledMessages"), PublicAPI]
public class ScheduledMessages : Schema
{
    public string Content;
    public List<long> ContactIds;
    public DateTime TargetData;
    public List<long> FailedContactIds = [];
    public int RetryCount;
    
    public ScheduledMessages(string id) : base(id)
    {
    }
}
