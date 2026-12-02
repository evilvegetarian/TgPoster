using System.Globalization;
using Hangfire;
using Microsoft.Extensions.Logging;
using Shared.Services;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;
using SenderWorker = TgPoster.Worker.Domain.UseCases.SenderMessageWorker.SenderMessageWorker;

namespace TgPoster.Worker.Domain.UseCases.BotInbox;

internal sealed class BotInboxUpdateHandler(
	IBotInboxStorage storage,
	TimePostingService timePostingService,
	PendingBotPostStore pendingStore,
	BotConversationStateStore stateStore,
	BotScheduleManagementHandler managementHandler,
	IBackgroundJobClient backgroundJobClient,
	TimeProvider timeProvider,
	ILogger<BotInboxUpdateHandler> logger
)
{
	internal const string ScheduleButtonText = "📅 Расписание";
	internal const string ManageButtonText = "🛠 Управление";
	internal const string SettingsButtonText = "⚙️ Настройки";

	private static readonly TimeSpan OverdueMargin = TimeSpan.FromMinutes(2);

	/// <summary>
	///     Обрабатывает входящее обновление Telegram-бота (сообщение или нажатие inline-кнопки)
	/// </summary>
	/// <param name="botClient"></param>
	/// <param name="bot"></param>
	/// <param name="update"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	public async Task HandleUpdateAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		Update update,
		CancellationToken ct
	)
	{
		if (update.CallbackQuery is { } callback)
		{
			await HandleCallbackAsync(botClient, bot, callback, ct);
			return;
		}

		if (update.Message is not { } message)
		{
			return;
		}

		if (message.Chat.Type != ChatType.Private || message.Chat.Id != bot.OwnerChatId)
		{
			return;
		}

		if (message.ForwardOrigin is null && TryParseMenuAction(message.Text, out var action))
		{
			var hadActiveInput = stateStore.Clear(bot.BotId, message.Chat.Id);
			switch (action)
			{
				case MenuAction.Start:
					await SendStartAsync(botClient, bot, message.Chat.Id, ct);
					return;
				case MenuAction.Schedule:
					await SendScheduleMenuAsync(botClient, bot, message.Chat.Id, ct);
					return;
				case MenuAction.Manage:
					await managementHandler.OpenManageMenuAsync(botClient, bot, message.Chat.Id, ct);
					return;
				case MenuAction.Settings:
					await SendSettingsMenuAsync(botClient, bot, message.Chat.Id, ct);
					return;
				case MenuAction.Cancel:
					await botClient.SendMessage(
						message.Chat.Id,
						hadActiveInput ? "❌ Ввод отменён" : "Нет активного ввода",
						cancellationToken: ct);
					return;
			}
		}

		if (stateStore.TryGet(bot.BotId, message.Chat.Id, out var inputState) && inputState is not null)
		{
			if (message.ForwardOrigin is not null || string.IsNullOrWhiteSpace(message.Text))
			{
				await SendAwaitingInputHintAsync(botClient, message.Chat.Id, ct);
				return;
			}

			if (inputState.Kind == BotInputKind.TimeZoneOffset)
			{
				await HandleTimeZoneTextInputAsync(botClient, bot, message, ct);
				return;
			}

			await managementHandler.HandleInputAsync(botClient, bot, message, inputState, ct);
			return;
		}

		await HandlePostGroupAsync(botClient, bot, [message], ct);
	}

	/// <summary>
	///     Обрабатывает одиночный пост или собранный медиа-альбом от владельца бота
	/// </summary>
	/// <param name="botClient"></param>
	/// <param name="bot"></param>
	/// <param name="messages"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	public async Task HandlePostGroupAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		IReadOnlyList<Message> messages,
		CancellationToken ct
	)
	{
		if (messages.Count == 0)
		{
			return;
		}

		var ordered = messages.OrderBy(m => m.MessageId).ToList();
		var firstMessage = ordered[0];
		if (firstMessage.Chat.Type != ChatType.Private || firstMessage.Chat.Id != bot.OwnerChatId)
		{
			return;
		}

		if (stateStore.TryGet(bot.BotId, firstMessage.Chat.Id, out _))
		{
			await SendAwaitingInputHintAsync(botClient, firstMessage.Chat.Id, ct);
			return;
		}

		var (rawText, entities) = ExtractTextAndEntities(ordered);
		var media = ExtractMedia(ordered);

		if (string.IsNullOrWhiteSpace(rawText) && media.Count == 0)
		{
			await botClient.SendMessage(
				firstMessage.Chat.Id,
				"⚠️ Поддерживаются текст, фото, видео и альбомы",
				replyParameters: new ReplyParameters { MessageId = firstMessage.MessageId },
				cancellationToken: ct);
			return;
		}

		var schedules = await storage.GetActiveSchedulesAsync(bot.BotId, ct);
		if (schedules.Count == 0)
		{
			await botClient.SendMessage(
				firstMessage.Chat.Id,
				"⚠️ У этого бота нет активных расписаний",
				replyParameters: new ReplyParameters { MessageId = firstMessage.MessageId },
				cancellationToken: ct);
			return;
		}

		var settings = await storage.GetSettingsAsync(bot.BotId, ct);

		if (settings.ActiveScheduleId is { } activeScheduleId)
		{
			var activeSchedule = schedules.FirstOrDefault(s => s.Id == activeScheduleId);
			if (activeSchedule is not null)
			{
				var result = await SavePostToScheduleAsync(
					bot.BotId,
					activeSchedule.Id,
					rawText,
					entities,
					media,
					settings,
					ct);

				await SendSaveResultReplyAsync(
					botClient,
					firstMessage.Chat.Id,
					firstMessage.MessageId,
					result,
					settings,
					ct);
				return;
			}

			// Выбранное ранее расписание удалено или деактивировано — сбрасываем и спрашиваем заново
			settings = await storage.SaveSettingsAsync(bot.BotId, settings with { ActiveScheduleId = null }, ct);
		}

		var pending = pendingStore.Add(
			bot.BotId,
			firstMessage.Chat.Id,
			firstMessage.MessageId,
			rawText,
			entities,
			media);

		var promptText = BuildChooseSchedulePrompt(settings);
		var keyboard = BuildPendingScheduleKeyboard(pending.Id, schedules);

		await botClient.SendMessage(
			firstMessage.Chat.Id,
			promptText,
			replyParameters: new ReplyParameters { MessageId = firstMessage.MessageId },
			replyMarkup: keyboard,
			cancellationToken: ct);
	}

	private async Task HandleCallbackAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		CallbackQuery callback,
		CancellationToken ct
	)
	{
		if (callback.Message is not { Chat: { Type: ChatType.Private } chat } || chat.Id != bot.OwnerChatId)
		{
			return;
		}

		var data = callback.Data;
		if (string.IsNullOrWhiteSpace(data))
		{
			await SafeAnswerCallbackAsync(botClient, callback.Id, ct: ct);
			return;
		}

		if (data == "sch:ask")
		{
			var settings = await storage.GetSettingsAsync(bot.BotId, ct);
			var updated = await storage.SaveSettingsAsync(bot.BotId, settings with { ActiveScheduleId = null }, ct);
			var schedules = await storage.GetActiveSchedulesAsync(bot.BotId, ct);

			await SafeEditMessageAsync(
				botClient,
				chat.Id,
				callback.Message.MessageId,
				BuildScheduleMenuText(schedules, updated),
				BuildScheduleMenuKeyboard(schedules, updated),
				ct);
			await SafeAnswerCallbackAsync(botClient, callback.Id, "Включён выбор для каждого поста", ct: ct);
			return;
		}

		if (data.StartsWith("sch:", StringComparison.Ordinal)
		    && Guid.TryParseExact(data.AsSpan(4), "N", out var selectedScheduleId))
		{
			var schedule = await storage.GetActiveScheduleAsync(bot.BotId, selectedScheduleId, ct);
			var schedules = await storage.GetActiveSchedulesAsync(bot.BotId, ct);
			var settings = await storage.GetSettingsAsync(bot.BotId, ct);

			if (schedule is null)
			{
				if (settings.ActiveScheduleId == selectedScheduleId)
				{
					settings = await storage.SaveSettingsAsync(bot.BotId, settings with { ActiveScheduleId = null }, ct);
				}

				await SafeEditMessageAsync(
					botClient,
					chat.Id,
					callback.Message.MessageId,
					BuildScheduleMenuText(schedules, settings),
					BuildScheduleMenuKeyboard(schedules, settings),
					ct);
				await SafeAnswerCallbackAsync(botClient, callback.Id, "Расписание не найдено или неактивно", true, ct);
				return;
			}

			var updated = await storage.SaveSettingsAsync(
				bot.BotId,
				settings with { ActiveScheduleId = schedule.Id },
				ct);

			await SafeEditMessageAsync(
				botClient,
				chat.Id,
				callback.Message.MessageId,
				BuildScheduleMenuText(schedules, updated),
				BuildScheduleMenuKeyboard(schedules, updated),
				ct);
			await SafeAnswerCallbackAsync(botClient, callback.Id, $"Активное расписание: {schedule.Name}", ct: ct);
			return;
		}

		if (data == "inp:cancel")
		{
			stateStore.Clear(bot.BotId, chat.Id);
			await SafeEditMessageAsync(
				botClient,
				chat.Id,
				callback.Message.MessageId,
				"❌ Ввод отменён",
				null,
				ct);
			await SafeAnswerCallbackAsync(botClient, callback.Id, "Отменено", ct: ct);
			return;
		}

		if (data.StartsWith("cfg:", StringComparison.Ordinal))
		{
			await HandleSettingsCallbackAsync(botClient, bot, callback, chat.Id, data, ct);
			return;
		}

		if (data.StartsWith("tz:", StringComparison.Ordinal))
		{
			await HandleTimeZoneCallbackAsync(botClient, bot, callback, chat.Id, data, ct);
			return;
		}

		if (await managementHandler.TryHandleCallbackAsync(botClient, bot, callback, ct))
		{
			return;
		}

		if (data.StartsWith("ps:", StringComparison.Ordinal))
		{
			await HandlePendingScheduleSelectAsync(botClient, bot, callback, chat.Id, data, ct);
			return;
		}

		if (data.StartsWith("pc:", StringComparison.Ordinal))
		{
			var pendingId = data[3..];
			pendingStore.TryTake(bot.BotId, pendingId, out _);
			await SafeEditMessageAsync(
				botClient,
				chat.Id,
				callback.Message.MessageId,
				"❌ Добавление поста отменено",
				null,
				ct);
			await SafeAnswerCallbackAsync(botClient, callback.Id, "Отменено", ct: ct);
			return;
		}

		if (data.StartsWith("del:", StringComparison.Ordinal)
		    && Guid.TryParseExact(data.AsSpan(4), "N", out var messageId))
		{
			var deleted = await storage.DeletePendingMessageAsync(bot.BotId, messageId, ct);
			if (deleted)
			{
				await SafeEditMessageAsync(
					botClient,
					chat.Id,
					callback.Message.MessageId,
					"🗑 Пост удалён из очереди",
					null,
					ct);
				await SafeAnswerCallbackAsync(botClient, callback.Id, "Пост удалён", ct: ct);
			}
			else
			{
				await SafeAnswerCallbackAsync(botClient, callback.Id, "Пост уже отправлен или удалён", true, ct);
			}

			return;
		}

		if (data.StartsWith("now:", StringComparison.Ordinal)
		    && Guid.TryParseExact(data.AsSpan(4), "N", out var immediateMessageId))
		{
			var prepared = await storage.PrepareMessageForImmediateSendAsync(
				bot.BotId,
				immediateMessageId,
				timeProvider.GetUtcNow().AddSeconds(-1),
				ct);
			if (prepared)
			{
				backgroundJobClient.Enqueue<SenderWorker>(w => w.SendMessageAsync(immediateMessageId));
				await SafeEditMessageAsync(
					botClient,
					chat.Id,
					callback.Message.MessageId,
					"⚡ Пост отправляется в канал…",
					null,
					ct);
				await SafeAnswerCallbackAsync(botClient, callback.Id, "Пост отправляется", ct: ct);
			}
			else
			{
				await SafeAnswerCallbackAsync(
					botClient,
					callback.Id,
					"Пост уже отправлен, удалён или расписание на паузе",
					true,
					ct);
			}

			return;
		}

		await SafeAnswerCallbackAsync(botClient, callback.Id, ct: ct);
	}

	private async Task HandleSettingsCallbackAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		CallbackQuery callback,
		long chatId,
		string data,
		CancellationToken ct
	)
	{
		var settings = await storage.GetSettingsAsync(bot.BotId, ct);

		if (data == "cfg:tz")
		{
			await SafeEditMessageAsync(
				botClient,
				chatId,
				callback.Message!.MessageId,
				BuildTimeZoneMenuText(settings.TimeZoneOffsetMinutes),
				BuildTimeZoneKeyboard(),
				ct);
			await SafeAnswerCallbackAsync(botClient, callback.Id, ct: ct);
			return;
		}

		if (data == "cfg:back")
		{
			await SafeEditMessageAsync(
				botClient,
				chatId,
				callback.Message!.MessageId,
				BuildSettingsMenuText(),
				BuildSettingsKeyboard(settings),
				ct);
			await SafeAnswerCallbackAsync(botClient, callback.Id, ct: ct);
			return;
		}

		var (updated, answerText) = data switch
		{
			"cfg:text" => (settings with { RemoveText = !settings.RemoveText },
				!settings.RemoveText ? "Текст будет удаляться" : "Текст будет сохраняться"),
			"cfg:links" => (settings with { RemoveLinks = !settings.RemoveLinks },
				!settings.RemoveLinks ? "Ссылки будут удаляться" : "Ссылки будут сохраняться"),
			"cfg:mentions" => (settings with { RemoveMentions = !settings.RemoveMentions },
				!settings.RemoveMentions ? "Упоминания будут удаляться" : "Упоминания будут сохраняться"),
			"cfg:hashtags" => (settings with { RemoveHashtags = !settings.RemoveHashtags },
				!settings.RemoveHashtags ? "Хэштеги будут удаляться" : "Хэштеги будут сохраняться"),
			"cfg:media" => (settings with { RemoveMedia = !settings.RemoveMedia },
				!settings.RemoveMedia ? "Медиа будут удаляться" : "Медиа будут сохраняться"),
			"cfg:format" => (settings with { StripFormatting = !settings.StripFormatting },
				!settings.StripFormatting ? "Форматирование будет убираться" : "Форматирование сохраняется"),
			"cfg:reset" => (
				BotInboxSettingsDto.Default with
				{
					ActiveScheduleId = settings.ActiveScheduleId,
					TimeZoneOffsetMinutes = settings.TimeZoneOffsetMinutes
				},
				"Настройки обработки сброшены"),
			_ => (settings, string.Empty)
		};

		if (string.IsNullOrEmpty(answerText))
		{
			await SafeAnswerCallbackAsync(botClient, callback.Id, ct: ct);
			return;
		}

		var saved = await storage.SaveSettingsAsync(bot.BotId, updated, ct);
		await SafeEditMessageAsync(
			botClient,
			chatId,
			callback.Message!.MessageId,
			BuildSettingsMenuText(),
			BuildSettingsKeyboard(saved),
			ct);
		await SafeAnswerCallbackAsync(botClient, callback.Id, answerText, ct: ct);
	}

	private async Task HandleTimeZoneCallbackAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		CallbackQuery callback,
		long chatId,
		string data,
		CancellationToken ct
	)
	{
		if (data == "tz:custom")
		{
			stateStore.Set(bot.BotId, chatId, BotInputKind.TimeZoneOffset);
			await botClient.SendMessage(
				chatId,
				"🕒 Введите смещение часового пояса относительно UTC.\n"
				+ "Примеры: `+3`, `+5`, `-4`, `+5:30`, `0`",
				replyMarkup: new InlineKeyboardMarkup(
					InlineKeyboardButton.WithCallbackData("❌ Отмена", "inp:cancel")),
				cancellationToken: ct);
			await SafeAnswerCallbackAsync(botClient, callback.Id, ct: ct);
			return;
		}

		if (!int.TryParse(data.AsSpan(3), NumberStyles.Integer, CultureInfo.InvariantCulture, out var offsetMinutes)
		    || offsetMinutes is < -12 * 60 or > 14 * 60)
		{
			await SafeAnswerCallbackAsync(botClient, callback.Id, "Некорректный часовой пояс", true, ct);
			return;
		}

		var settings = await storage.GetSettingsAsync(bot.BotId, ct);
		var saved = await storage.SaveSettingsAsync(
			bot.BotId,
			settings with { TimeZoneOffsetMinutes = offsetMinutes },
			ct);

		await SafeEditMessageAsync(
			botClient,
			chatId,
			callback.Message!.MessageId,
			BuildSettingsMenuText(),
			BuildSettingsKeyboard(saved),
			ct);
		await SafeAnswerCallbackAsync(
			botClient,
			callback.Id,
			$"Часовой пояс: {BotScheduleTimeHelper.FormatOffset(offsetMinutes)}",
			ct: ct);
	}

	private async Task HandleTimeZoneTextInputAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		Message message,
		CancellationToken ct
	)
	{
		if (!BotScheduleTimeHelper.TryParseTimeZoneOffset(message.Text, out var offsetMinutes))
		{
			await botClient.SendMessage(
				message.Chat.Id,
				"⚠️ Некорректный часовой пояс. Примеры: `+3`, `+5`, `-4`, `+5:30`, `UTC`",
				replyMarkup: new InlineKeyboardMarkup(
					InlineKeyboardButton.WithCallbackData("❌ Отмена", "inp:cancel")),
				cancellationToken: ct);
			return;
		}

		stateStore.Clear(bot.BotId, message.Chat.Id);
		var settings = await storage.GetSettingsAsync(bot.BotId, ct);
		var saved = await storage.SaveSettingsAsync(
			bot.BotId,
			settings with { TimeZoneOffsetMinutes = offsetMinutes },
			ct);

		await botClient.SendMessage(
			message.Chat.Id,
			$"✅ Часовой пояс обновлён: {BotScheduleTimeHelper.FormatOffset(offsetMinutes)}",
			replyMarkup: BuildSettingsKeyboard(saved),
			cancellationToken: ct);
	}

	private Task SendAwaitingInputHintAsync(ITelegramBotClient botClient, long chatId, CancellationToken ct) =>
		botClient.SendMessage(
			chatId,
			"Сейчас ожидается текстовый ввод. Отправьте текст или нажмите «Отмена»",
			replyMarkup: new InlineKeyboardMarkup(
				InlineKeyboardButton.WithCallbackData("❌ Отмена", "inp:cancel")),
			cancellationToken: ct);

	private async Task HandlePendingScheduleSelectAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		CallbackQuery callback,
		long chatId,
		string data,
		CancellationToken ct
	)
	{
		var parts = data.Split(':', StringSplitOptions.RemoveEmptyEntries);
		if (parts.Length != 3 || !Guid.TryParseExact(parts[2], "N", out var scheduleId))
		{
			await SafeAnswerCallbackAsync(botClient, callback.Id, "Некорректная кнопка", true, ct);
			return;
		}

		if (!pendingStore.TryTake(bot.BotId, parts[1], out var post) || post is null)
		{
			await SafeEditMessageAsync(
				botClient,
				chatId,
				callback.Message!.MessageId,
				"⚠️ Пост устарел или уже обработан. Перешлите его ещё раз",
				null,
				ct);
			await SafeAnswerCallbackAsync(botClient, callback.Id, "Пост устарел", true, ct);
			return;
		}

		var settings = await storage.GetSettingsAsync(bot.BotId, ct);
		var result = await SavePostToScheduleAsync(
			bot.BotId,
			scheduleId,
			post.RawText,
			post.Entities,
			post.Media,
			settings,
			ct);

		var (text, markup) = FormatSaveResultMessage(result, settings);
		await SafeEditMessageAsync(botClient, chatId, callback.Message!.MessageId, text, markup, ct);

		var alert = result.Status == SavePostStatus.Success ? "Пост добавлен" : text;
		await SafeAnswerCallbackAsync(botClient, callback.Id, alert, result.Status != SavePostStatus.Success, ct);
	}

	private async Task SendStartAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		long chatId,
		CancellationToken ct
	)
	{
		var replyKeyboard = new ReplyKeyboardMarkup([
			[new KeyboardButton(ScheduleButtonText), new KeyboardButton(ManageButtonText)],
			[new KeyboardButton(SettingsButtonText)]
		])
		{
			ResizeKeyboard = true
		};

		await botClient.SendMessage(
			chatId,
			"Бот готов принимать посты. Перешлите или отправьте сюда текст, фото, видео или альбом.\n\n"
			+ "Используйте кнопки ниже для выбора расписания, настройки сетки/очереди/подписи и фильтров контента.",
			replyMarkup: replyKeyboard,
			cancellationToken: ct);

		await SendScheduleMenuAsync(botClient, bot, chatId, ct);
	}

	private async Task SendScheduleMenuAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		long chatId,
		CancellationToken ct
	)
	{
		var schedules = await storage.GetActiveSchedulesAsync(bot.BotId, ct);
		var settings = await storage.GetSettingsAsync(bot.BotId, ct);

		if (schedules.Count == 0)
		{
			await botClient.SendMessage(
				chatId,
				"⚠️ У этого бота пока нет активных расписаний",
				cancellationToken: ct);
			return;
		}

		await botClient.SendMessage(
			chatId,
			BuildScheduleMenuText(schedules, settings),
			replyMarkup: BuildScheduleMenuKeyboard(schedules, settings),
			cancellationToken: ct);
	}

	private async Task SendSettingsMenuAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		long chatId,
		CancellationToken ct
	)
	{
		var settings = await storage.GetSettingsAsync(bot.BotId, ct);

		await botClient.SendMessage(
			chatId,
			BuildSettingsMenuText(),
			replyMarkup: BuildSettingsKeyboard(settings),
			cancellationToken: ct);
	}

	private async Task<SavePostResult> SavePostToScheduleAsync(
		Guid botId,
		Guid scheduleId,
		string? rawText,
		IReadOnlyList<MessageEntity>? entities,
		IReadOnlyList<BotInboxMediaItem> media,
		BotInboxSettingsDto settings,
		CancellationToken ct
	)
	{
		var formattedText = TelegramMessageTextFormatter.Format(rawText, entities, settings);
		IReadOnlyList<BotInboxMediaItem> filteredMedia = settings.RemoveMedia ? [] : media;

		if (string.IsNullOrWhiteSpace(formattedText) && filteredMedia.Count == 0)
		{
			return SavePostResult.EmptyAfterFilters();
		}

		return await storage.ExecuteInScheduleLockAsync(scheduleId, async innerCt =>
		{
			var schedule = await storage.GetActiveScheduleAsync(botId, scheduleId, innerCt);
			if (schedule is null)
			{
				return SavePostResult.ScheduleUnavailable();
			}

			var scheduleTime = await storage.GetScheduleTimeAsync(scheduleId, innerCt);
			if (scheduleTime.Count == 0 || scheduleTime.Values.All(times => times.Count == 0))
			{
				logger.LogWarning("В расписании {ScheduleId} ({ScheduleName}) не настроено время публикаций",
					scheduleId, schedule.Name);
				return SavePostResult.NoConfiguredScheduleTime(schedule.Name);
			}

			var now = timeProvider.GetUtcNow();
			var occupied = await storage.GetOccupiedTimesAsync(scheduleId, now.AddMinutes(-schedule.TimeJitterMinutes), innerCt);
			var slot = FindNearestFreeSlot(scheduleTime, occupied, now.Add(OverdueMargin), schedule.TimeJitterMinutes);
			if (slot is null)
			{
				logger.LogWarning(
					"В расписании {ScheduleId} ({ScheduleName}) не удалось найти свободный слот (дней: {DaysCount}, занято: {OccupiedCount})",
					scheduleId, schedule.Name, scheduleTime.Count, occupied.Count);
				return SavePostResult.NoFreeSlots(schedule.Name);
			}

			var messageId = await storage.CreateMessageAsync(scheduleId, formattedText, slot.Value, filteredMedia,
				innerCt);
			return SavePostResult.Success(messageId, slot.Value, schedule.Name);
		}, ct);
	}

	private DateTimeOffset? FindNearestFreeSlot(
		Dictionary<DayOfWeek, List<TimeOnly>> scheduleTime,
		IReadOnlyCollection<DateTimeOffset> occupied,
		DateTimeOffset from,
		int jitterMinutes
	)
	{
		var searchFrom = from;
		var searchLimit = (occupied.Count > 0 ? occupied.Max() : from).AddDays(14);

		while (true)
		{
			var slots = timePostingService.GetFreeSlots(1, scheduleTime, occupied, searchFrom, jitterMinutes);
			if (slots.Count > 0)
			{
				return slots[0];
			}

			if (searchFrom > searchLimit)
			{
				return null;
			}

			// GetFreeSlots ищет только в окне 400 дней; сдвигаем границу так, чтобы 401-й день с 00:00 попал в следующее окно
			searchFrom = new DateTimeOffset(searchFrom.UtcDateTime.Date.AddDays(401), TimeSpan.Zero).AddTicks(-1);
		}
	}

	private static async Task SendSaveResultReplyAsync(
		ITelegramBotClient botClient,
		long chatId,
		int replyToMessageId,
		SavePostResult result,
		BotInboxSettingsDto settings,
		CancellationToken ct
	)
	{
		var (text, markup) = FormatSaveResultMessage(result, settings);
		await botClient.SendMessage(
			chatId,
			text,
			replyParameters: new ReplyParameters { MessageId = replyToMessageId },
			replyMarkup: markup,
			cancellationToken: ct);
	}

	private static (string Text, InlineKeyboardMarkup? Markup) FormatSaveResultMessage(
		SavePostResult result,
		BotInboxSettingsDto settings
	)
	{
		switch (result.Status)
		{
			case SavePostStatus.Success:
			{
				var timeStr = BotScheduleTimeHelper.FormatLocalDateTime(
					result.TimePosting!.Value, settings.TimeZoneOffsetMinutes);
				var text = $"✅ Пост добавлен в «{result.ScheduleName}»\n🕒 {timeStr}";
				var filtersSummary = BuildActiveFiltersSummary(settings);
				if (filtersSummary is not null)
				{
					text = $"{text}\n{filtersSummary}";
				}

				var keyboard = new InlineKeyboardMarkup([
					[
						InlineKeyboardButton.WithCallbackData("⚡ Опубликовать сейчас", $"now:{result.MessageId!.Value:N}"),
						InlineKeyboardButton.WithCallbackData("🗑 Удалить", $"del:{result.MessageId!.Value:N}")
					]
				]);
				return (text, keyboard);
			}
			case SavePostStatus.EmptyAfterFilters:
				return ("⚠️ Пост не добавлен: после применения настроек обработки не осталось ни текста, ни медиа",
					null);
			case SavePostStatus.ScheduleUnavailable:
				return ("⚠️ Выбранное расписание больше не активно или удалено", null);
			case SavePostStatus.NoConfiguredScheduleTime:
				return ($"⚠️ В расписании «{result.ScheduleName}» не настроены дни и время публикаций", null);
			case SavePostStatus.NoFreeSlots:
				return ($"⚠️ В расписании «{result.ScheduleName}» не найдено свободных слотов времени", null);
			default:
				return ("⚠️ Не удалось добавить пост", null);
		}
	}

	private static string BuildScheduleMenuText(
		IReadOnlyList<BotInboxScheduleItem> schedules,
		BotInboxSettingsDto settings
	)
	{
		var active = settings.ActiveScheduleId is { } id
			? schedules.FirstOrDefault(s => s.Id == id)
			: null;

		return active is not null
			? $"📅 Активное расписание: «{active.Name}» ({active.ChannelName})\nНовые посты сразу добавляются в него.\n\nВыберите другое расписание или режим выбора:"
			: "📅 Активное расписание не выбрано — бот спрашивает, куда добавить каждый пост.\n\nВыберите расписание, чтобы добавлять посты без лишних вопросов:";
	}

	private static InlineKeyboardMarkup BuildScheduleMenuKeyboard(
		IReadOnlyList<BotInboxScheduleItem> schedules,
		BotInboxSettingsDto settings
	)
	{
		List<InlineKeyboardButton[]> rows = [];
		foreach (var sch in schedules)
		{
			var prefix = settings.ActiveScheduleId == sch.Id ? "✅ " : string.Empty;
			rows.Add([
				InlineKeyboardButton.WithCallbackData($"{prefix}{sch.Name} ({sch.ChannelName})", $"sch:{sch.Id:N}")
			]);
		}

		var askPrefix = settings.ActiveScheduleId is null ? "✅ " : string.Empty;
		rows.Add([
			InlineKeyboardButton.WithCallbackData($"{askPrefix}❓ Спрашивать каждый пост", "sch:ask")
		]);

		return new InlineKeyboardMarkup(rows);
	}

	private static string BuildSettingsMenuText() =>
		"⚙️ Настройки обработки входящих постов\nПереключатели применяются ко всем новым постам:";

	private static InlineKeyboardMarkup BuildSettingsKeyboard(BotInboxSettingsDto s) =>
		new([
			[InlineKeyboardButton.WithCallbackData($"{Flag(s.RemoveText)} Удалять весь текст", "cfg:text")],
			[InlineKeyboardButton.WithCallbackData($"{Flag(s.RemoveLinks)} Удалять ссылки", "cfg:links")],
			[InlineKeyboardButton.WithCallbackData($"{Flag(s.RemoveMentions)} Удалять упоминания (@)", "cfg:mentions")],
			[InlineKeyboardButton.WithCallbackData($"{Flag(s.RemoveHashtags)} Удалять хэштеги (#)", "cfg:hashtags")],
			[InlineKeyboardButton.WithCallbackData($"{Flag(s.RemoveMedia)} Удалять медиа", "cfg:media")],
			[InlineKeyboardButton.WithCallbackData($"{Flag(s.StripFormatting)} Убирать форматирование", "cfg:format")],
			[InlineKeyboardButton.WithCallbackData(
				$"🕒 Часовой пояс: {BotScheduleTimeHelper.FormatOffset(s.TimeZoneOffsetMinutes)}", "cfg:tz")],
			[InlineKeyboardButton.WithCallbackData("🔄 Сбросить всё", "cfg:reset")]
		]);

	private static string BuildTimeZoneMenuText(int currentOffsetMinutes) =>
		$"🕒 Текущий часовой пояс бота: {BotScheduleTimeHelper.FormatOffset(currentOffsetMinutes)}\n"
		+ "Все даты и сетка времени в боте отображаются в этом поясе.\n\nВыберите часовой пояс или введите свой:";

	private static InlineKeyboardMarkup BuildTimeZoneKeyboard() =>
		new([
			[
				InlineKeyboardButton.WithCallbackData("UTC", "tz:0"),
				InlineKeyboardButton.WithCallbackData("UTC+2", "tz:120"),
				InlineKeyboardButton.WithCallbackData("UTC+3", "tz:180")
			],
			[
				InlineKeyboardButton.WithCallbackData("UTC+4", "tz:240"),
				InlineKeyboardButton.WithCallbackData("UTC+5", "tz:300"),
				InlineKeyboardButton.WithCallbackData("UTC+6", "tz:360")
			],
			[
				InlineKeyboardButton.WithCallbackData("UTC+7", "tz:420"),
				InlineKeyboardButton.WithCallbackData("UTC+8", "tz:480"),
				InlineKeyboardButton.WithCallbackData("UTC+9", "tz:540")
			],
			[InlineKeyboardButton.WithCallbackData("⌨️ Ввести вручную", "tz:custom")],
			[InlineKeyboardButton.WithCallbackData("⬅️ Назад", "cfg:back")]
		]);

	private static string Flag(bool enabled) => enabled ? "✅" : "⬜️";

	private static InlineKeyboardMarkup BuildPendingScheduleKeyboard(
		string pendingId,
		IReadOnlyList<BotInboxScheduleItem> schedules
	)
	{
		List<InlineKeyboardButton[]> rows = [];
		foreach (var sch in schedules)
		{
			rows.Add([
				InlineKeyboardButton.WithCallbackData($"{sch.Name} ({sch.ChannelName})", $"ps:{pendingId}:{sch.Id:N}")
			]);
		}

		rows.Add([InlineKeyboardButton.WithCallbackData("❌ Отмена", $"pc:{pendingId}")]);
		return new InlineKeyboardMarkup(rows);
	}

	private static string BuildChooseSchedulePrompt(BotInboxSettingsDto settings)
	{
		var text = "Куда добавить этот пост?";
		var filtersSummary = BuildActiveFiltersSummary(settings);
		if (filtersSummary is not null)
		{
			text = $"{text}\n{filtersSummary}";
		}

		return $"{text}\n\nЧтобы добавлять пачкой без выбора — нажмите «{ScheduleButtonText}».";
	}

	private static string? BuildActiveFiltersSummary(BotInboxSettingsDto s)
	{
		if (!s.HasAnyFilter)
		{
			return null;
		}

		List<string> active = [];
		if (s.RemoveText)
		{
			active.Add("удаление текста");
		}
		else
		{
			if (s.RemoveLinks)
			{
				active.Add("без ссылок");
			}

			if (s.RemoveMentions)
			{
				active.Add("без упоминаний");
			}

			if (s.RemoveHashtags)
			{
				active.Add("без хэштегов");
			}

			if (s.StripFormatting)
			{
				active.Add("без разметки");
			}
		}

		if (s.RemoveMedia)
		{
			active.Add("без медиа");
		}

		return active.Count > 0 ? $"Фильтры: {string.Join(", ", active)}" : null;
	}

	private static (string? RawText, IReadOnlyList<MessageEntity>? Entities) ExtractTextAndEntities(
		IReadOnlyList<Message> messages
	)
	{
		foreach (var message in messages)
		{
			if (!string.IsNullOrEmpty(message.Text))
			{
				return (message.Text, message.Entities);
			}

			if (!string.IsNullOrEmpty(message.Caption))
			{
				return (message.Caption, message.CaptionEntities);
			}
		}

		return (null, null);
	}

	private static List<BotInboxMediaItem> ExtractMedia(IReadOnlyList<Message> messages)
	{
		List<BotInboxMediaItem> media = [];
		foreach (var message in messages)
		{
			if (message.Photo is { Length: > 0 } photos)
			{
				var largest = photos.OrderByDescending(p => p.FileSize).First();
				media.Add(new BotInboxMediaItem(largest.FileId, "image/jpeg", false, null, null));
			}
			else if (message.Video is { } video)
			{
				var mimeType = string.IsNullOrWhiteSpace(video.MimeType) ? "video/mp4" : video.MimeType;
				TimeSpan? duration = video.Duration > 0 ? TimeSpan.FromSeconds(video.Duration) : null;
				media.Add(new BotInboxMediaItem(video.FileId, mimeType, true, duration, video.Thumbnail?.FileId));
			}
		}

		return media;
	}

	private static bool TryParseMenuAction(string? text, out MenuAction action)
	{
		action = default;
		if (string.IsNullOrWhiteSpace(text))
		{
			return false;
		}

		var trimmed = text.Trim();
		if (trimmed == ScheduleButtonText)
		{
			action = MenuAction.Schedule;
			return true;
		}

		if (trimmed == ManageButtonText)
		{
			action = MenuAction.Manage;
			return true;
		}

		if (trimmed == SettingsButtonText)
		{
			action = MenuAction.Settings;
			return true;
		}

		if (!trimmed.StartsWith('/'))
		{
			return false;
		}

		var firstToken = trimmed.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries)[0];
		var atIndex = firstToken.IndexOf('@');
		var command = (atIndex >= 0 ? firstToken[..atIndex] : firstToken).ToLowerInvariant();

		switch (command)
		{
			case "/start":
			case "/menu":
				action = MenuAction.Start;
				return true;
			case "/schedule":
				action = MenuAction.Schedule;
				return true;
			case "/manage":
				action = MenuAction.Manage;
				return true;
			case "/settings":
				action = MenuAction.Settings;
				return true;
			case "/cancel":
				action = MenuAction.Cancel;
				return true;
			default:
				return false;
		}
	}

	private async Task SafeEditMessageAsync(
		ITelegramBotClient botClient,
		long chatId,
		int messageId,
		string text,
		InlineKeyboardMarkup? markup,
		CancellationToken ct
	)
	{
		try
		{
			await botClient.EditMessageText(
				chatId,
				messageId,
				text,
				replyMarkup: markup,
				cancellationToken: ct);
		}
		catch (ApiRequestException ex) when (ex.Message.Contains("message is not modified",
			StringComparison.OrdinalIgnoreCase))
		{
			logger.LogDebug("Сообщение {MessageId} не изменено при обновлении меню", messageId);
		}
	}

	private async Task SafeAnswerCallbackAsync(
		ITelegramBotClient botClient,
		string callbackQueryId,
		string? text = null,
		bool showAlert = false,
		CancellationToken ct = default
	)
	{
		try
		{
			await botClient.AnswerCallbackQuery(
				callbackQueryId,
				text: text,
				showAlert: showAlert,
				cancellationToken: ct);
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			logger.LogDebug(ex, "Не удалось ответить на callback {CallbackQueryId}", callbackQueryId);
		}
	}

	private enum MenuAction
	{
		Start,
		Schedule,
		Manage,
		Settings,
		Cancel
	}

	private enum SavePostStatus
	{
		Success,
		EmptyAfterFilters,
		ScheduleUnavailable,
		NoConfiguredScheduleTime,
		NoFreeSlots
	}

	private sealed record SavePostResult(
		SavePostStatus Status,
		Guid? MessageId,
		DateTimeOffset? TimePosting,
		string? ScheduleName
	)
	{
		public static SavePostResult Success(Guid messageId, DateTimeOffset timePosting, string scheduleName) =>
			new(SavePostStatus.Success, messageId, timePosting, scheduleName);

		public static SavePostResult EmptyAfterFilters() =>
			new(SavePostStatus.EmptyAfterFilters, null, null, null);

		public static SavePostResult ScheduleUnavailable() =>
			new(SavePostStatus.ScheduleUnavailable, null, null, null);

		public static SavePostResult NoConfiguredScheduleTime(string scheduleName) =>
			new(SavePostStatus.NoConfiguredScheduleTime, null, null, scheduleName);

		public static SavePostResult NoFreeSlots(string scheduleName) =>
			new(SavePostStatus.NoFreeSlots, null, null, scheduleName);
	}
}
