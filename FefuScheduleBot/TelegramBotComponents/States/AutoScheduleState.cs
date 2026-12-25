using FefuScheduleBot.Models;
using FefuScheduleBot.Schemas;
using FefuScheduleBot.Services;
using FefuScheduleBot.Utils;
using Hypercube.Utilities.Dependencies;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;

namespace FefuScheduleBot.TelegramBotComponents.States;

[State]
public class AutoScheduleState : IChainState
{
    [Dependency] private readonly TelegramBotService _botService = null!;
    [Dependency] private readonly MongoService _mongoService = null!;
    [Dependency] private readonly Config _config = null!;
    [Dependency] private readonly FefuService _fefuService = null!;

    private readonly string _description = """
                                           <b>📅 Автоматическая отправка расписания 📅</b>

                                           Бот будет сам присылать расписание на следующую неделю каждое <b>воскресенье в 09:00</b>

                                           Для работы функции нужно настроить подгруппы через /subgroups
                                           """;

    private InlineKeyboardMarkup GenerateButtons(TelegramBotService generator, bool status)
    {
        var inlineMarkup = new InlineKeyboardMarkup();
        var callbackData = generator.GenerateTransferStateData<AutoScheduleState>($"Status={status}");
        
        return inlineMarkup.AddNewRow(InlineKeyboardButton.WithCallbackData(status ? "✅ Включено" : "❌ Выключено", callbackData));
    }

    private Dictionary<string, bool> GenerateStatuses(string[] subgroups)
    {
        var result = new Dictionary<string, bool>();
        
        foreach (var subgroupName in _config.Subgroups)
            result.Add(subgroupName, subgroups.Contains(subgroupName));

        return result;
    }
    
    public async Task Process(TelegramBotService generator, CallbackQuery callbackQuery, string data)
    {
        var userId = callbackQuery.From.Id;
        var parsedData = Utility.ParseQueryParams(data);
        
        var rawStatus = parsedData["Status"];

        if (!bool.TryParse(rawStatus, out var currentStatus))
            currentStatus = true;

        var nextStatus = !currentStatus;
        var userData = _mongoService.GetData<UserSetting>(userId.ToString());
        userData.Mutate(currentData =>
        {
            currentData.IsAutoScheduleSendEnabled = nextStatus;
            currentData.NextScheduleSendAt = nextStatus
                ? _fefuService.GetNextSendDateTime(_config.AutoScheduleSend.DayOfWeek, _config.AutoScheduleSend.Time)
                : DateTime.MinValue;
        });

        var buttons = GenerateButtons(generator, nextStatus);
        var chatId = callbackQuery.Message?.Chat.Id;
        var messageId = callbackQuery.Message?.MessageId;

        if (chatId is null || messageId is null)
            return;

        await _botService.Client.EditMessageText(
            chatId: chatId,
            messageId: messageId.Value,
            text: _description,
            parseMode: ParseMode.Html,
            replyMarkup: buttons
        );
    }

    public Task Start(TelegramBotService generator, ChatId chatId, long userId)
    {
        var data = _mongoService.GetData<UserSetting>(userId.ToString()).Data;
        var buttons = GenerateButtons(generator, data.IsAutoScheduleSendEnabled);
        
        return _botService.Client.SendMessage(chatId, _description, parseMode: ParseMode.Html, replyMarkup: buttons);
    }
}