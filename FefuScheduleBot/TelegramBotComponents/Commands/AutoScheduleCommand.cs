using FefuScheduleBot.Models;
using FefuScheduleBot.Services;
using Hypercube.Utilities.Dependencies;
using Telegram.Bot.Types;

namespace FefuScheduleBot.TelegramBotComponents.Commands;

[Command("auto_schedule", "Настроить авто-расписание", CommandPriority.Default)]
public class AutoScheduleCommand : ICommand
{
    public Task Execute(Message message, DependenciesContainer container)
    {
        if (message.From is null)
            return Task.CompletedTask;
        
        var telegramBotService = container.Resolve<TelegramBotService>();
        return telegramBotService.StartAutoScheduleRequest(message.Chat, message.From.Id);
    }
}