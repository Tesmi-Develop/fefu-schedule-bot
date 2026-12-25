using FefuScheduleBot.Models;
using FefuScheduleBot.Services;
using Hypercube.Utilities.Dependencies;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace FefuScheduleBot.TelegramBotComponents.Commands;

[Command("start", "Запустить бота", CommandPriority.Start)]
public class StartCommand : ICommand
{
    public async Task Execute(Message message, DependenciesContainer container)
    {
        var telegramBotService = container.Resolve<TelegramBotService>();
        await telegramBotService.Client.SendMessage(
            message.Chat.Id,
            "Привет! 👋 Я бот для удобного просмотра расписания.\n\n" +
            "📌 Как пользоваться:\n" +
            "• /my_schedule — получить расписание для вашей подгруппы (из настроек профиля)\n" +
            "• /schedule_subgroup — получить расписание для конкретной подгруппы\n" +
            "• /subgroups — настроить свои подгруппы по умолчанию\n" +
            "• /auto_schedule — включить автоматическую отправку расписания (для работы нужно настроить подгруппы)\n\n" +
            "Начните с настройки через /subgroups, чтобы получать расписание в один клик!"
        );
    }
}