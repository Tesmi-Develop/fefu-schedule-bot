using FefuScheduleBot.Models;
using FefuScheduleBot.Services;
using Hypercube.Utilities.Dependencies;
using Telegram.Bot.Types;

namespace FefuScheduleBot.TelegramBotComponents.Commands;

[Command("subgroups", "Настроить подгруппы", CommandPriority.Default)]
public class SubgroupsCommand : ICommand
{
    public Task Execute(Message message, DependenciesContainer container)
    {
        if (message.From is null)
            return Task.CompletedTask;
        
        var telegramBotService = container.Resolve<TelegramBotService>();
        return telegramBotService.StartSubgroupsRequest(message.Chat, message.From.Id);
    }
}