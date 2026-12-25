using FefuScheduleBot.Models;
using FefuScheduleBot.Services;
using FefuScheduleBot.Utils;
using FefuScheduleBot.Utils.Extensions;
using Hypercube.Utilities.Debugging.Logger;
using Hypercube.Utilities.Dependencies;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace FefuScheduleBot.TelegramBotComponents.States;

[State]
public class SendSchedule : IChainState
{
    [Dependency] private readonly TelegramBotService _botService = null!;
    [Dependency] private readonly ExcelService _excelService = null!;
    [Dependency] private readonly FefuService _fefuService = null!;
    [Dependency] private readonly ImageService _imageService = null!;
    [Dependency] private readonly CacheService _cacheService = null!;
    [Dependency] private readonly Config _config = null!;
    [Dependency] private readonly Logger _logger = null!;

    private async Task<bool> TrySendScheduleFromCache(Week week, string[] subgroups, Schedule schedule, ChatId chatId)
    {
        var scheduleCache = await _cacheService.GetScheduleCache(week, subgroups, schedule);
        if (scheduleCache is null)
            return false;
        
        _logger.Debug($"Sending schedule from cache for week: {week}");
        await _botService.Client.SendPhoto(chatId, new InputFileId(scheduleCache.FileId));
        
        return true;
    }
    
    private async Task<bool> TrySendScheduleFromCache(Week week, string[] subgroups, ChatId chatId)
    {
        var scheduleCache = await _cacheService.GetScheduleCacheWithoutCash(week, subgroups);
        if (scheduleCache is null)
            return false;
        
        _logger.Debug($"Sending schedule from cache for week: {week}");
        await _botService.Client.SendPhoto(chatId, new InputFileId(scheduleCache.FileId));
        
        return true;
    }

    private async Task SendNewSchedule(Week week, Schedule schedule, string[] subgroups, ChatId chatId)
    {
        var fileName = $"Расписание {_fefuService.LocalTime.ToStringWithCulture("d")}.xlsx";
        
        using var streamTable = _excelService.GenerateStreamTable(schedule);
        using var resultStream = new MemoryStream();
        streamTable.Position = 0;

        var tableImage = _imageService.GenerateStreamFromTable(streamTable);
        tableImage = _imageService.ApplyBackground(tableImage, _fefuService.LocalTime);
        await tableImage.CopyToAsync(resultStream);

        resultStream.Position = 0;
        var message = await _botService.Client.SendPhoto(chatId, InputFile.FromStream(resultStream, fileName));
        var fileId = message.Photo?.LastOrDefault()?.FileId;

        if (fileId is not null)
            await _cacheService.SafeSaveSchedule(week, subgroups, schedule, fileId, week.End.AddDays(1) - _fefuService.LocalTime);
        
        _logger.Info("Sent new schedule");
    }
    
    public async Task StartSending(WeekType weekType, string[] subgroups, ChatId chat)
    {
        var week = _fefuService.GetStudyWeek(weekType);
        Schedule schedule;
        
        try
        {
            schedule = await _fefuService.GetSchedule(weekType);
            schedule = _fefuService.FilterBySubgroups(schedule, subgroups);
        }
        catch (Exception e)
        {
            await _botService.SendSafeMessage(chat,
                "Не удалось получить новое расписание. Попытка вернуть расписание из кеша");
            
            if (await TrySendScheduleFromCache(week, subgroups, chat))
                return;

            throw;
        }

        if (await TrySendScheduleFromCache(week, subgroups, schedule, chat))
            return;

        _logger.Debug($"Cache miss for week {week}. Generating and sending a new schedule");
        await SendNewSchedule(week, schedule, subgroups, chat);
    }
    
    public async Task Process(TelegramBotService generator, CallbackQuery callbackQuery, string data)
    {
        var parsedData = Utility.ParseQueryParams(data);
        var weekType = (WeekType)Enum.Parse(typeof(WeekType), parsedData["WeekType"]!);
        var subgroups = Utility.DecodeSubgroups(parsedData["Subgroups"] ?? string.Empty, _config.Subgroups);
        
        await _botService.Client.EditMessageText(
            callbackQuery.Message!.Chat,
            callbackQuery.Message.MessageId,
            "Расписание будет отправлено в ближайшее время"
            );

        try
        {
            await StartSending(weekType, subgroups, callbackQuery.Message!.Chat);
        }
        catch (Exception e)
        {
            _logger.Error(e.ToString());
            await _botService.SendSafeMessage(callbackQuery.Message!.Chat,
                "Не удалось получить расписание. Попробуйте позже");
        }
    }
}