using JetBrains.Annotations;

namespace FefuScheduleBot.Schemas;

[Serializable, Collection("UserSettings"), PublicAPI]
public class UserSetting : Schema
{
    public List<string> Subgroups = [];
    public bool IsAutoScheduleSendEnabled;
    public DateTime NextScheduleSendAt = DateTime.MinValue;
    public int RetryCount;
    
    public UserSetting(string id) : base(id)
    {
    }
}