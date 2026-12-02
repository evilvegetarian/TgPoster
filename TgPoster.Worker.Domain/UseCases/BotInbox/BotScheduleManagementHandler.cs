using System.Globalization;
using Shared.Services;
using Shared.Utilities;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.ReplyMarkups;

namespace TgPoster.Worker.Domain.UseCases.BotInbox;

internal sealed class BotScheduleManagementHandler(
	IBotInboxStorage storage,
	TimePostingService timePostingService,
	BotConversationStateStore stateStore,
	TimeProvider timeProvider
)
{
	private const int MaxSignatureLength = 1024;
	private const int MaxSameContentInRow = 2;
	private static readonly TimeSpan OverdueMargin = TimeSpan.FromMinutes(2);

	/// <summary>
	///     Открывает раздел управления расписанием (выбранным активным, единственным или списком)
	/// </summary>
	/// <param name="botClient"></param>
	/// <param name="bot"></param>
	/// <param name="chatId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	public async Task OpenManageMenuAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		long chatId,
		CancellationToken ct
	)
	{
		var schedules = await storage.GetAllBotSchedulesAsync(bot.BotId, ct);
		if (schedules.Count == 0)
		{
			await botClient.SendMessage(
				chatId,
				"⚠️ У этого бота пока нет расписаний",
				cancellationToken: ct);
			return;
		}

		var settings = await storage.GetSettingsAsync(bot.BotId, ct);
		var target = settings.ActiveScheduleId is { } activeId
			? schedules.FirstOrDefault(s => s.Id == activeId)
			: null;

		if (target is null && schedules.Count == 1)
		{
			target = schedules[0];
		}

		if (target is null)
		{
			await botClient.SendMessage(
				chatId,
				"🛠 Выберите расписание для настройки:",
				replyMarkup: BuildManageListKeyboard(schedules),
				cancellationToken: ct);
			return;
		}

		var now = timeProvider.GetUtcNow();
		var utcGrid = await storage.GetScheduleTimeAsync(target.Id, ct);
		var localGrid = BotScheduleTimeHelper.ToLocalSchedule(utcGrid, target.TimeZoneId, now);

		await botClient.SendMessage(
			chatId,
			BuildScheduleCardText(target, localGrid, now),
			replyMarkup: BuildScheduleCardKeyboard(target.Id, schedules.Count > 1),
			cancellationToken: ct);
	}

	/// <summary>
	///     Обрабатывает нажатия inline-кнопок управления расписанием, очередью и подписью
	/// </summary>
	/// <param name="botClient"></param>
	/// <param name="bot"></param>
	/// <param name="callback"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	public async Task<bool> TryHandleCallbackAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		CallbackQuery callback,
		CancellationToken ct
	)
	{
		var data = callback.Data;
		var message = callback.Message;
		if (string.IsNullOrWhiteSpace(data) || message is null)
		{
			return false;
		}

		var chatId = message.Chat.Id;

		if (data == "mng:list")
		{
			var schedules = await storage.GetAllBotSchedulesAsync(bot.BotId, ct);
			if (schedules.Count == 0)
			{
				await SafeEditMessageAsync(botClient, chatId, message.MessageId,
					"⚠️ У этого бота пока нет расписаний", null, ct);
			}
			else
			{
				await SafeEditMessageAsync(botClient, chatId, message.MessageId,
					"🛠 Выберите расписание для настройки:", BuildManageListKeyboard(schedules), ct);
			}

			await SafeAnswerCallbackAsync(botClient, callback.Id, ct: ct);
			return true;
		}

		if (TryParseGuidSuffix(data, "mng:", out var mngId))
		{
			await ShowScheduleCardAsync(botClient, bot, chatId, message.MessageId, callback.Id, mngId, ct);
			return true;
		}

		if (TryParseGuidSuffix(data, "mgd:", out var mgdId))
		{
			await ShowDaysMenuAsync(botClient, bot, chatId, message.MessageId, callback.Id, mgdId, ct);
			return true;
		}

		if (data.StartsWith("mds:", StringComparison.Ordinal))
		{
			await HandleDaySelectPromptAsync(botClient, bot, chatId, callback, data, ct);
			return true;
		}

		if (TryParseGuidSuffix(data, "mdc:", out var mdcId))
		{
			await ShowClearDaysMenuAsync(botClient, bot, chatId, message.MessageId, callback.Id, mdcId, ct);
			return true;
		}

		if (data.StartsWith("mdd:", StringComparison.Ordinal))
		{
			await HandleClearDaysAsync(botClient, bot, chatId, message.MessageId, callback, data, ct);
			return true;
		}

		if (TryParseGuidSuffix(data, "mgr:", out var mgrId))
		{
			await HandleRecalculateQueueAsync(botClient, bot, chatId, callback, mgrId, ct);
			return true;
		}

		if (TryParseGuidSuffix(data, "mgs:", out var mgsId))
		{
			await HandleShuffleQueueAsync(botClient, bot, chatId, callback, mgsId, ct);
			return true;
		}

		if (TryParseGuidSuffix(data, "mgt:", out var mgtId))
		{
			await ShowSignatureMenuAsync(botClient, bot, chatId, message.MessageId, callback.Id, mgtId, ct);
			return true;
		}

		if (TryParseGuidSuffix(data, "mge:", out var mgeId))
		{
			await HandleToggleSignatureAsync(botClient, bot, chatId, message.MessageId, callback, mgeId, ct);
			return true;
		}

		if (TryParseGuidSuffix(data, "mgf:", out var mgfId))
		{
			await HandleStartSignatureEditAsync(botClient, bot, chatId, callback, mgfId, ct);
			return true;
		}

		if (TryParseGuidSuffix(data, "mgx:", out var mgxId))
		{
			await HandleClearSignatureAsync(botClient, bot, chatId, message.MessageId, callback, mgxId, ct);
			return true;
		}

		if (TryParseGuidSuffix(data, "mgj:", out var mgjId))
		{
			await ShowJitterMenuAsync(botClient, bot, chatId, message.MessageId, callback.Id, mgjId, ct);
			return true;
		}

		if (data.StartsWith("mjs:", StringComparison.Ordinal))
		{
			await HandleSetJitterPresetAsync(botClient, bot, chatId, message.MessageId, callback, data, ct);
			return true;
		}

		if (TryParseGuidSuffix(data, "mjc:", out var mjcId))
		{
			await HandleStartJitterInputAsync(botClient, bot, chatId, callback, mjcId, ct);
			return true;
		}

		if (TryParseGuidSuffix(data, "mgz:", out var mgzId))
		{
			await ShowTimeZoneRegionsMenuAsync(botClient, bot, chatId, message.MessageId, callback.Id, mgzId, ct);
			return true;
		}

		if (data.StartsWith("mzr:", StringComparison.Ordinal))
		{
			await ShowTimeZoneCitiesMenuAsync(botClient, bot, chatId, message.MessageId, callback, data, ct);
			return true;
		}

		if (data.StartsWith("mzs:", StringComparison.Ordinal))
		{
			await HandleSetTimeZonePresetAsync(botClient, bot, chatId, message.MessageId, callback, data, ct);
			return true;
		}

		if (TryParseGuidSuffix(data, "mzc:", out var mzcId))
		{
			await HandleStartTimeZoneInputAsync(botClient, bot, chatId, callback, mzcId, ct);
			return true;
		}

		return false;
	}

	/// <summary>
	///     Обрабатывает текстовый ввод пользователя для настройки дней/времени, подписи канала, сдвига времени или пояса
	/// </summary>
	/// <param name="botClient"></param>
	/// <param name="bot"></param>
	/// <param name="message"></param>
	/// <param name="state"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	public async Task HandleInputAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		Message message,
		BotConversationState state,
		CancellationToken ct
	)
	{
		switch (state.Kind)
		{
			case BotInputKind.DayTimes:
				await HandleDayTimesInputAsync(botClient, bot, message, state, ct);
				break;
			case BotInputKind.SignatureText:
				await HandleSignatureInputAsync(botClient, bot, message, state, ct);
				break;
			case BotInputKind.TimeJitter:
				await HandleJitterInputAsync(botClient, bot, message, state, ct);
				break;
			case BotInputKind.TimeZone:
				await HandleTimeZoneInputAsync(botClient, bot, message, state, ct);
				break;
		}
	}

	private async Task ShowScheduleCardAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		long chatId,
		int messageId,
		string callbackId,
		Guid scheduleId,
		CancellationToken ct
	)
	{
		var details = await storage.GetScheduleDetailsAsync(bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await SafeAnswerCallbackAsync(botClient, callbackId, "Расписание не найдено", true, ct);
			return;
		}

		var now = timeProvider.GetUtcNow();
		var schedules = await storage.GetAllBotSchedulesAsync(bot.BotId, ct);
		var utcGrid = await storage.GetScheduleTimeAsync(scheduleId, ct);
		var localGrid = BotScheduleTimeHelper.ToLocalSchedule(utcGrid, details.TimeZoneId, now);

		await SafeEditMessageAsync(
			botClient,
			chatId,
			messageId,
			BuildScheduleCardText(details, localGrid, now),
			BuildScheduleCardKeyboard(scheduleId, schedules.Count > 1),
			ct);
		await SafeAnswerCallbackAsync(botClient, callbackId, ct: ct);
	}

	private async Task ShowDaysMenuAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		long chatId,
		int messageId,
		string callbackId,
		Guid scheduleId,
		CancellationToken ct
	)
	{
		var details = await storage.GetScheduleDetailsAsync(bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await SafeAnswerCallbackAsync(botClient, callbackId, "Расписание не найдено", true, ct);
			return;
		}

		var now = timeProvider.GetUtcNow();
		var utcGrid = await storage.GetScheduleTimeAsync(scheduleId, ct);
		var localGrid = BotScheduleTimeHelper.ToLocalSchedule(utcGrid, details.TimeZoneId, now);
		var tz = BotScheduleTimeHelper.FormatTimeZoneLabel(details.TimeZoneId, now);

		var text = $"🕒 Сетка публикаций «{details.Name}» ({tz})\n\n"
		           + $"{BotScheduleTimeHelper.FormatScheduleGrid(localGrid)}\n\n"
		           + "Выберите, какие дни настроить:";

		await SafeEditMessageAsync(botClient, chatId, messageId, text, BuildDaysMenuKeyboard(scheduleId), ct);
		await SafeAnswerCallbackAsync(botClient, callbackId, ct: ct);
	}

	private async Task HandleDaySelectPromptAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		long chatId,
		CallbackQuery callback,
		string data,
		CancellationToken ct
	)
	{
		var parts = data.Split(':', StringSplitOptions.RemoveEmptyEntries);
		if (parts.Length != 3 || !Guid.TryParseExact(parts[1], "N", out var scheduleId))
		{
			await SafeAnswerCallbackAsync(botClient, callback.Id, "Некорректная кнопка", true, ct);
			return;
		}

		if (!TryResolveTargetDays(parts[2], out var targetDays, out var label))
		{
			await SafeAnswerCallbackAsync(botClient, callback.Id, "Неизвестный день", true, ct);
			return;
		}

		var details = await storage.GetScheduleDetailsAsync(bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await SafeAnswerCallbackAsync(botClient, callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		var tz = BotScheduleTimeHelper.FormatTimeZoneLabel(details.TimeZoneId, timeProvider.GetUtcNow());

		stateStore.Set(bot.BotId, chatId, BotInputKind.DayTimes, scheduleId, targetDays, label);

		await botClient.SendMessage(
			chatId,
			$"🕒 Настройка времени для «{details.Name}» — {label} ({tz})\n\n"
			+ "Отправьте время одним из способов:\n"
			+ "• списком: `10:00 14:00 18:30`\n"
			+ "• интервалом: `09:00-21:00 2ч` или `10:00-18:00 90м`",
			replyMarkup: BuildCancelKeyboard(),
			cancellationToken: ct);
		await SafeAnswerCallbackAsync(botClient, callback.Id, ct: ct);
	}

	private async Task ShowClearDaysMenuAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		long chatId,
		int messageId,
		string callbackId,
		Guid scheduleId,
		CancellationToken ct
	)
	{
		var details = await storage.GetScheduleDetailsAsync(bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await SafeAnswerCallbackAsync(botClient, callbackId, "Расписание не найдено", true, ct);
			return;
		}

		var utcGrid = await storage.GetScheduleTimeAsync(scheduleId, ct);
		var localGrid = BotScheduleTimeHelper.ToLocalSchedule(utcGrid, details.TimeZoneId, timeProvider.GetUtcNow());

		var text = $"🗑 Очистка слотов «{details.Name}»\n\n"
		           + $"{BotScheduleTimeHelper.FormatScheduleGrid(localGrid)}\n\n"
		           + "Выберите день для очистки:";

		await SafeEditMessageAsync(botClient, chatId, messageId, text, BuildClearDaysKeyboard(scheduleId), ct);
		await SafeAnswerCallbackAsync(botClient, callbackId, ct: ct);
	}

	private async Task HandleClearDaysAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		long chatId,
		int messageId,
		CallbackQuery callback,
		string data,
		CancellationToken ct
	)
	{
		var parts = data.Split(':', StringSplitOptions.RemoveEmptyEntries);
		if (parts.Length != 3 || !Guid.TryParseExact(parts[1], "N", out var scheduleId))
		{
			await SafeAnswerCallbackAsync(botClient, callback.Id, "Некорректная кнопка", true, ct);
			return;
		}

		if (!TryResolveTargetDays(parts[2], out var targetDays, out var label))
		{
			await SafeAnswerCallbackAsync(botClient, callback.Id, "Неизвестный день", true, ct);
			return;
		}

		var now = timeProvider.GetUtcNow();
		var details = await storage.ExecuteInScheduleLockAsync(scheduleId, async innerCt =>
		{
			var d = await storage.GetScheduleDetailsAsync(bot.BotId, scheduleId, innerCt);
			if (d is null)
			{
				return null;
			}

			var utcGrid = await storage.GetScheduleTimeAsync(scheduleId, innerCt);
			var localGrid = BotScheduleTimeHelper.ToLocalSchedule(utcGrid, d.TimeZoneId, now);
			foreach (var day in targetDays)
			{
				localGrid.Remove(day);
			}

			var updatedUtc = BotScheduleTimeHelper.ToUtcSchedule(localGrid, d.TimeZoneId, now);
			await storage.ReplaceScheduleDaysAsync(scheduleId, updatedUtc, innerCt);
			return d;
		}, ct);

		if (details is null)
		{
			await SafeAnswerCallbackAsync(botClient, callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		await ShowDaysMenuAsync(botClient, bot, chatId, messageId, callback.Id, scheduleId, ct);
	}

	private async Task HandleRecalculateQueueAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		long chatId,
		CallbackQuery callback,
		Guid scheduleId,
		CancellationToken ct
	)
	{
		var outcome = await storage.ExecuteInScheduleLockAsync(scheduleId, async innerCt =>
		{
			var details = await storage.GetScheduleDetailsAsync(bot.BotId, scheduleId, innerCt);
			if (details is null)
			{
				return RecalculateOutcome.NotFound();
			}

			var utcGrid = await storage.GetScheduleTimeAsync(scheduleId, innerCt);
			if (utcGrid.Count == 0 || utcGrid.Values.All(times => times.Count == 0))
			{
				return RecalculateOutcome.NoScheduleTime(details.Name);
			}

			var now = timeProvider.GetUtcNow();
			var messageIds = await storage.GetPlannedMessageIdsAsync(scheduleId, now, innerCt);
			if (messageIds.Count == 0)
			{
				return RecalculateOutcome.EmptyQueue(details.Name);
			}

			var times = timePostingService.GetTimeForPosting(
				messageIds.Count, utcGrid, now.Add(OverdueMargin), details.TimeJitterMinutes);
			var updates = messageIds
				.Zip(times, (id, time) => (id, time))
				.ToList();
			await storage.UpdateMessageTimesAsync(updates, innerCt);

			return RecalculateOutcome.Success(details.Name, details.TimeZoneId, updates.Count, times[0], times[^1]);
		}, ct);

		switch (outcome.Status)
		{
			case RecalculateStatus.NotFound:
				await SafeAnswerCallbackAsync(botClient, callback.Id, "Расписание не найдено", true, ct);
				return;
			case RecalculateStatus.NoScheduleTime:
				await SafeAnswerCallbackAsync(botClient, callback.Id,
					$"В расписании «{outcome.ScheduleName}» не настроено время публикаций", true, ct);
				return;
			case RecalculateStatus.EmptyQueue:
				await SafeAnswerCallbackAsync(botClient, callback.Id,
					$"В расписании «{outcome.ScheduleName}» нет запланированных постов", true, ct);
				return;
			case RecalculateStatus.Success:
			{
				var firstStr = BotScheduleTimeHelper.FormatLocalDateTime(
					outcome.FirstTime!.Value, outcome.TimeZoneId);
				var lastStr = BotScheduleTimeHelper.FormatLocalDateTime(
					outcome.LastTime!.Value, outcome.TimeZoneId);

				await botClient.SendMessage(
					chatId,
					$"🔄 Время очереди «{outcome.ScheduleName}» пересчитано\n"
					+ $"Постов: {outcome.Count}\n"
					+ $"Первый слот: {firstStr}\n"
					+ $"Последний слот: {lastStr}",
					cancellationToken: ct);
				await SafeAnswerCallbackAsync(botClient, callback.Id, "Очередь пересчитана", ct: ct);
				return;
			}
		}
	}

	private async Task HandleShuffleQueueAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		long chatId,
		CallbackQuery callback,
		Guid scheduleId,
		CancellationToken ct
	)
	{
		var outcome = await storage.ExecuteInScheduleLockAsync(scheduleId, async innerCt =>
		{
			var details = await storage.GetScheduleDetailsAsync(bot.BotId, scheduleId, innerCt);
			if (details is null)
			{
				return (Found: false, Name: string.Empty, Count: 0);
			}

			var now = timeProvider.GetUtcNow();
			var slots = await storage.GetPlannedShuffleSlotsAsync(scheduleId, now, innerCt);
			if (slots.Count < 2)
			{
				return (Found: true, details.Name, slots.Count);
			}

			var arranged = ContentAlternation.Arrange(
				slots,
				GetContentKind,
				x => x.ChannelParsingSettingId,
				MaxSameContentInRow,
				Random.Shared);

			var times = slots.Select(x => x.TimePosting).Order().ToList();
			var updates = arranged
				.Select((item, index) => (item.Id, times[index]))
				.ToList();
			await storage.UpdateMessageTimesAsync(updates, innerCt);

			return (Found: true, details.Name, slots.Count);
		}, ct);

		if (!outcome.Found)
		{
			await SafeAnswerCallbackAsync(botClient, callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		if (outcome.Count < 2)
		{
			await SafeAnswerCallbackAsync(botClient, callback.Id,
				"Для перемешивания нужно минимум 2 запланированных поста", true, ct);
			return;
		}

		await botClient.SendMessage(
			chatId,
			$"🔀 Очередь «{outcome.Name}» перемешана ({outcome.Count} постов)",
			cancellationToken: ct);
		await SafeAnswerCallbackAsync(botClient, callback.Id, "Очередь перемешана", ct: ct);
	}

	private async Task ShowSignatureMenuAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		long chatId,
		int messageId,
		string callbackId,
		Guid scheduleId,
		CancellationToken ct
	)
	{
		var details = await storage.GetScheduleDetailsAsync(bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await SafeAnswerCallbackAsync(botClient, callbackId, "Расписание не найдено", true, ct);
			return;
		}

		await SafeEditMessageAsync(
			botClient,
			chatId,
			messageId,
			BuildSignatureMenuText(details),
			BuildSignatureMenuKeyboard(details),
			ct);
		await SafeAnswerCallbackAsync(botClient, callbackId, ct: ct);
	}

	private async Task HandleToggleSignatureAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		long chatId,
		int messageId,
		CallbackQuery callback,
		Guid scheduleId,
		CancellationToken ct
	)
	{
		var details = await storage.GetScheduleDetailsAsync(bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await SafeAnswerCallbackAsync(botClient, callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		var nextEnabled = !details.SignatureEnabled;
		if (nextEnabled && string.IsNullOrWhiteSpace(details.SignatureFooter))
		{
			await SafeAnswerCallbackAsync(botClient, callback.Id, "Сначала задайте текст подписи", true, ct);
			return;
		}

		await storage.UpdateScheduleSignatureAsync(bot.BotId, scheduleId, details.SignatureFooter, nextEnabled, ct);
		var updated = details with { SignatureEnabled = nextEnabled };

		await SafeEditMessageAsync(
			botClient,
			chatId,
			messageId,
			BuildSignatureMenuText(updated),
			BuildSignatureMenuKeyboard(updated),
			ct);
		await SafeAnswerCallbackAsync(botClient, callback.Id,
			nextEnabled ? "Подпись включена" : "Подпись выключена", ct: ct);
	}

	private async Task HandleStartSignatureEditAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		long chatId,
		CallbackQuery callback,
		Guid scheduleId,
		CancellationToken ct
	)
	{
		var details = await storage.GetScheduleDetailsAsync(bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await SafeAnswerCallbackAsync(botClient, callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		stateStore.Set(bot.BotId, chatId, BotInputKind.SignatureText, scheduleId);

		await botClient.SendMessage(
			chatId,
			$"✍️ Отправьте новый текст подписи для «{details.Name}» (до {MaxSignatureLength} символов, поддерживается форматирование Telegram):",
			replyMarkup: BuildCancelKeyboard(),
			cancellationToken: ct);
		await SafeAnswerCallbackAsync(botClient, callback.Id, ct: ct);
	}

	private async Task HandleClearSignatureAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		long chatId,
		int messageId,
		CallbackQuery callback,
		Guid scheduleId,
		CancellationToken ct
	)
	{
		var details = await storage.GetScheduleDetailsAsync(bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await SafeAnswerCallbackAsync(botClient, callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		await storage.UpdateScheduleSignatureAsync(bot.BotId, scheduleId, null, false, ct);
		var updated = details with { SignatureFooter = null, SignatureEnabled = false };

		await SafeEditMessageAsync(
			botClient,
			chatId,
			messageId,
			BuildSignatureMenuText(updated),
			BuildSignatureMenuKeyboard(updated),
			ct);
		await SafeAnswerCallbackAsync(botClient, callback.Id, "Подпись очищена", ct: ct);
	}

	private async Task ShowJitterMenuAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		long chatId,
		int messageId,
		string callbackId,
		Guid scheduleId,
		CancellationToken ct
	)
	{
		var details = await storage.GetScheduleDetailsAsync(bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await SafeAnswerCallbackAsync(botClient, callbackId, "Расписание не найдено", true, ct);
			return;
		}

		await SafeEditMessageAsync(
			botClient,
			chatId,
			messageId,
			BuildJitterMenuText(details),
			BuildJitterMenuKeyboard(details.Id),
			ct);
		await SafeAnswerCallbackAsync(botClient, callbackId, ct: ct);
	}

	private async Task HandleSetJitterPresetAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		long chatId,
		int messageId,
		CallbackQuery callback,
		string data,
		CancellationToken ct
	)
	{
		var parts = data.Split(':', StringSplitOptions.RemoveEmptyEntries);
		if (parts.Length != 3
		    || !Guid.TryParseExact(parts[1], "N", out var scheduleId)
		    || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var minutes)
		    || minutes > TimePostingService.MaxTimeJitterMinutes)
		{
			await SafeAnswerCallbackAsync(botClient, callback.Id, "Некорректная кнопка", true, ct);
			return;
		}

		var details = await storage.GetScheduleDetailsAsync(bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await SafeAnswerCallbackAsync(botClient, callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		await storage.UpdateScheduleTimeJitterAsync(bot.BotId, scheduleId, minutes, ct);
		var updated = details with { TimeJitterMinutes = minutes };

		await SafeEditMessageAsync(
			botClient,
			chatId,
			messageId,
			BuildJitterMenuText(updated),
			BuildJitterMenuKeyboard(scheduleId),
			ct);

		var notice = minutes == 0 ? "Сдвиг времени выключен" : $"Сдвиг времени: ±{minutes} мин";
		await SafeAnswerCallbackAsync(botClient, callback.Id, notice, ct: ct);
	}

	private async Task HandleStartJitterInputAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		long chatId,
		CallbackQuery callback,
		Guid scheduleId,
		CancellationToken ct
	)
	{
		var details = await storage.GetScheduleDetailsAsync(bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await SafeAnswerCallbackAsync(botClient, callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		stateStore.Set(bot.BotId, chatId, BotInputKind.TimeJitter, scheduleId);

		await botClient.SendMessage(
			chatId,
			$"🎲 Введите случайный сдвиг времени для «{details.Name}» в минутах "
			+ $"(от 0 до {TimePostingService.MaxTimeJitterMinutes}, например `15` или `0` чтобы выключить):",
			replyMarkup: BuildCancelKeyboard(),
			cancellationToken: ct);
		await SafeAnswerCallbackAsync(botClient, callback.Id, ct: ct);
	}

	private async Task HandleJitterInputAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		Message message,
		BotConversationState state,
		CancellationToken ct
	)
	{
		if (state.ScheduleId is not { } scheduleId)
		{
			stateStore.Clear(bot.BotId, message.Chat.Id);
			return;
		}

		if (!BotScheduleTimeHelper.TryParseTimeJitter(message.Text, out var minutes, out var error))
		{
			await botClient.SendMessage(
				message.Chat.Id,
				$"⚠️ {error}",
				replyMarkup: BuildCancelKeyboard(),
				cancellationToken: ct);
			return;
		}

		stateStore.Clear(bot.BotId, message.Chat.Id);

		var details = await storage.GetScheduleDetailsAsync(bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await botClient.SendMessage(message.Chat.Id, "⚠️ Расписание не найдено", cancellationToken: ct);
			return;
		}

		await storage.UpdateScheduleTimeJitterAsync(bot.BotId, scheduleId, minutes, ct);

		var keyboard = new InlineKeyboardMarkup([
			[InlineKeyboardButton.WithCallbackData("🔄 Пересчитать время очереди", $"mgr:{scheduleId:N}")],
			[InlineKeyboardButton.WithCallbackData("🛠 К управлению", $"mng:{scheduleId:N}")]
		]);

		var label = BotScheduleTimeHelper.FormatTimeJitter(minutes);
		await botClient.SendMessage(
			message.Chat.Id,
			$"✅ Сдвиг времени для «{details.Name}»: {label}\n"
			+ "Новое значение будет применяться к новым постам и при пересчёте очереди.",
			replyMarkup: keyboard,
			cancellationToken: ct);
	}

	private async Task ShowTimeZoneRegionsMenuAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		long chatId,
		int messageId,
		string callbackId,
		Guid scheduleId,
		CancellationToken ct
	)
	{
		var details = await storage.GetScheduleDetailsAsync(bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await SafeAnswerCallbackAsync(botClient, callbackId, "Расписание не найдено", true, ct);
			return;
		}

		var now = timeProvider.GetUtcNow();
		var text = $"🌍 Часовой пояс «{details.Name}»\n"
		           + $"Текущий: {BotScheduleTimeHelper.FormatTimeZoneLabel(details.TimeZoneId, now)}\n\n"
		           + "Выберите регион или введите город/IANA вручную:";

		await SafeEditMessageAsync(
			botClient,
			chatId,
			messageId,
			text,
			BuildTimeZoneRegionsKeyboard(scheduleId),
			ct);
		await SafeAnswerCallbackAsync(botClient, callbackId, ct: ct);
	}

	private async Task ShowTimeZoneCitiesMenuAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		long chatId,
		int messageId,
		CallbackQuery callback,
		string data,
		CancellationToken ct
	)
	{
		var parts = data.Split(':', StringSplitOptions.RemoveEmptyEntries);
		if (parts.Length != 3 || !Guid.TryParseExact(parts[1], "N", out var scheduleId))
		{
			await SafeAnswerCallbackAsync(botClient, callback.Id, "Некорректная кнопка", true, ct);
			return;
		}

		var region = TimeZoneCatalog.Regions.FirstOrDefault(r => string.Equals(r.Code, parts[2], StringComparison.Ordinal));
		if (region is null)
		{
			await SafeAnswerCallbackAsync(botClient, callback.Id, "Неизвестный регион", true, ct);
			return;
		}

		var details = await storage.GetScheduleDetailsAsync(bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await SafeAnswerCallbackAsync(botClient, callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		var now = timeProvider.GetUtcNow();
		var text = $"🌍 Часовой пояс «{details.Name}» — {region.Title}\n"
		           + $"Текущий: {BotScheduleTimeHelper.FormatTimeZoneLabel(details.TimeZoneId, now)}\n\n"
		           + "Выберите город:";

		await SafeEditMessageAsync(
			botClient,
			chatId,
			messageId,
			text,
			BuildTimeZoneCitiesKeyboard(scheduleId, region.Code, details.TimeZoneId, now),
			ct);
		await SafeAnswerCallbackAsync(botClient, callback.Id, ct: ct);
	}

	private async Task HandleSetTimeZonePresetAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		long chatId,
		int messageId,
		CallbackQuery callback,
		string data,
		CancellationToken ct
	)
	{
		var parts = data.Split(':', StringSplitOptions.RemoveEmptyEntries);
		if (parts.Length != 3 || !Guid.TryParseExact(parts[1], "N", out var scheduleId))
		{
			await SafeAnswerCallbackAsync(botClient, callback.Id, "Некорректная кнопка", true, ct);
			return;
		}

		string timeZoneId;
		if (string.Equals(parts[2], "utc", StringComparison.Ordinal))
		{
			timeZoneId = TimeZoneCatalog.DefaultTimeZoneId;
		}
		else if (int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var index)
		         && index >= 0 && index < TimeZoneCatalog.Presets.Count)
		{
			timeZoneId = TimeZoneCatalog.Presets[index].IanaId;
		}
		else
		{
			await SafeAnswerCallbackAsync(botClient, callback.Id, "Неизвестный часовой пояс", true, ct);
			return;
		}

		var details = await storage.GetScheduleDetailsAsync(bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await SafeAnswerCallbackAsync(botClient, callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		await storage.UpdateScheduleTimeZoneAsync(bot.BotId, scheduleId, timeZoneId, ct);

		var now = timeProvider.GetUtcNow();
		var updated = details with { TimeZoneId = timeZoneId };
		var schedules = await storage.GetAllBotSchedulesAsync(bot.BotId, ct);
		var utcGrid = await storage.GetScheduleTimeAsync(scheduleId, ct);
		var localGrid = BotScheduleTimeHelper.ToLocalSchedule(utcGrid, timeZoneId, now);

		await SafeEditMessageAsync(
			botClient,
			chatId,
			messageId,
			BuildScheduleCardText(updated, localGrid, now),
			BuildScheduleCardKeyboard(scheduleId, schedules.Count > 1),
			ct);
		await SafeAnswerCallbackAsync(
			botClient,
			callback.Id,
			$"Часовой пояс: {BotScheduleTimeHelper.FormatTimeZoneLabel(timeZoneId, now)}",
			ct: ct);
	}

	private async Task HandleStartTimeZoneInputAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		long chatId,
		CallbackQuery callback,
		Guid scheduleId,
		CancellationToken ct
	)
	{
		var details = await storage.GetScheduleDetailsAsync(bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await SafeAnswerCallbackAsync(botClient, callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		stateStore.Set(bot.BotId, chatId, BotInputKind.TimeZone, scheduleId);

		await botClient.SendMessage(
			chatId,
			$"🌍 Введите часовой пояс для «{details.Name}».\n"
			+ "Примеры: `Москва`, `Екатеринбург`, `Europe/Berlin`, `America/New_York`, `мск+2`, `+3`",
			replyMarkup: BuildCancelKeyboard(),
			cancellationToken: ct);
		await SafeAnswerCallbackAsync(botClient, callback.Id, ct: ct);
	}

	private async Task HandleTimeZoneInputAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		Message message,
		BotConversationState state,
		CancellationToken ct
	)
	{
		if (state.ScheduleId is not { } scheduleId)
		{
			stateStore.Clear(bot.BotId, message.Chat.Id);
			return;
		}

		if (!BotScheduleTimeHelper.TryParseTimeZone(message.Text, out var timeZoneId))
		{
			await botClient.SendMessage(
				message.Chat.Id,
				"⚠️ Не удалось распознать часовой пояс. Примеры: `Москва`, `Екатеринбург`, `Europe/Berlin`, `America/New_York`, `мск+2`, `+3`, `UTC`",
				replyMarkup: BuildCancelKeyboard(),
				cancellationToken: ct);
			return;
		}

		stateStore.Clear(bot.BotId, message.Chat.Id);

		var details = await storage.GetScheduleDetailsAsync(bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await botClient.SendMessage(message.Chat.Id, "⚠️ Расписание не найдено", cancellationToken: ct);
			return;
		}

		await storage.UpdateScheduleTimeZoneAsync(bot.BotId, scheduleId, timeZoneId, ct);

		var keyboard = new InlineKeyboardMarkup([
			[
				InlineKeyboardButton.WithCallbackData("🛠 К управлению", $"mng:{scheduleId:N}"),
				InlineKeyboardButton.WithCallbackData("🌍 К поясам", $"mgz:{scheduleId:N}")
			]
		]);

		var label = BotScheduleTimeHelper.FormatTimeZoneLabel(timeZoneId, timeProvider.GetUtcNow());
		await botClient.SendMessage(
			message.Chat.Id,
			$"✅ Часовой пояс для «{details.Name}» обновлён: {label}",
			replyMarkup: keyboard,
			cancellationToken: ct);
	}

	private async Task HandleDayTimesInputAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		Message message,
		BotConversationState state,
		CancellationToken ct
	)
	{
		if (state.ScheduleId is not { } scheduleId || state.TargetDays is not { Count: > 0 } targetDays)
		{
			stateStore.Clear(bot.BotId, message.Chat.Id);
			return;
		}

		if (!BotScheduleTimeHelper.TryParseDayTimes(message.Text, out var parsedTimes, out var error))
		{
			await botClient.SendMessage(
				message.Chat.Id,
				$"⚠️ {error}",
				replyMarkup: BuildCancelKeyboard(),
				cancellationToken: ct);
			return;
		}

		stateStore.Clear(bot.BotId, message.Chat.Id);
		var now = timeProvider.GetUtcNow();

		var (details, localGrid) = await storage.ExecuteInScheduleLockAsync(scheduleId, async innerCt =>
		{
			var d = await storage.GetScheduleDetailsAsync(bot.BotId, scheduleId, innerCt);
			if (d is null)
			{
				return ((BotScheduleDetails?)null, new Dictionary<DayOfWeek, List<TimeOnly>>());
			}

			var utcGrid = await storage.GetScheduleTimeAsync(scheduleId, innerCt);
			var local = BotScheduleTimeHelper.ToLocalSchedule(utcGrid, d.TimeZoneId, now);
			foreach (var day in targetDays)
			{
				local[day] = [.. parsedTimes];
			}

			var updatedUtc = BotScheduleTimeHelper.ToUtcSchedule(local, d.TimeZoneId, now);
			await storage.ReplaceScheduleDaysAsync(scheduleId, updatedUtc, innerCt);
			return (d, local);
		}, ct);

		if (details is null)
		{
			await botClient.SendMessage(message.Chat.Id, "⚠️ Расписание не найдено", cancellationToken: ct);
			return;
		}

		var tz = BotScheduleTimeHelper.FormatTimeZoneLabel(details.TimeZoneId, now);
		var keyboard = new InlineKeyboardMarkup([
			[InlineKeyboardButton.WithCallbackData("🔄 Пересчитать время очереди", $"mgr:{scheduleId:N}")],
			[InlineKeyboardButton.WithCallbackData("🛠 К управлению", $"mng:{scheduleId:N}")]
		]);

		await botClient.SendMessage(
			message.Chat.Id,
			$"✅ Сетка «{details.Name}» обновлена ({state.TargetLabel}, {tz})\n\n"
			+ $"{BotScheduleTimeHelper.FormatScheduleGrid(localGrid)}",
			replyMarkup: keyboard,
			cancellationToken: ct);
	}

	private async Task HandleSignatureInputAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		Message message,
		BotConversationState state,
		CancellationToken ct
	)
	{
		if (state.ScheduleId is not { } scheduleId)
		{
			stateStore.Clear(bot.BotId, message.Chat.Id);
			return;
		}

		var formatted = TelegramMessageTextFormatter.Format(message.Text, message.Entities, BotInboxSettingsDto.Default);
		if (string.IsNullOrWhiteSpace(formatted))
		{
			await botClient.SendMessage(
				message.Chat.Id,
				"⚠️ Подпись не может быть пустой. Отправьте текст или нажмите «Отмена»",
				replyMarkup: BuildCancelKeyboard(),
				cancellationToken: ct);
			return;
		}

		if (formatted.Length > MaxSignatureLength)
		{
			await botClient.SendMessage(
				message.Chat.Id,
				$"⚠️ Слишком длинная подпись ({formatted.Length} символов с разметкой, максимум {MaxSignatureLength}). Сократите текст:",
				replyMarkup: BuildCancelKeyboard(),
				cancellationToken: ct);
			return;
		}

		stateStore.Clear(bot.BotId, message.Chat.Id);

		var details = await storage.GetScheduleDetailsAsync(bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await botClient.SendMessage(message.Chat.Id, "⚠️ Расписание не найдено", cancellationToken: ct);
			return;
		}

		await storage.UpdateScheduleSignatureAsync(bot.BotId, scheduleId, formatted, true, ct);

		var keyboard = new InlineKeyboardMarkup([
			[
				InlineKeyboardButton.WithCallbackData("✍️ К подписи", $"mgt:{scheduleId:N}"),
				InlineKeyboardButton.WithCallbackData("🛠 К управлению", $"mng:{scheduleId:N}")
			]
		]);

		await botClient.SendMessage(
			message.Chat.Id,
			$"✅ Подпись для «{details.Name}» сохранена и включена",
			replyMarkup: keyboard,
			cancellationToken: ct);
	}

	private static ContentKind GetContentKind(BotScheduleShuffleSlot slot) => slot switch
	{
		{ HasVideo: true } => ContentKind.Video,
		{ HasPhoto: true } => ContentKind.Photo,
		_ => ContentKind.Text
	};

	private static string BuildScheduleCardText(
		BotScheduleDetails details,
		IReadOnlyDictionary<DayOfWeek, List<TimeOnly>> localGrid,
		DateTimeOffset utcNow
	)
	{
		var status = details.IsActive ? "Активно" : "На паузе";
		var signature = details.SignatureEnabled && !string.IsNullOrWhiteSpace(details.SignatureFooter)
			? "включена"
			: string.IsNullOrWhiteSpace(details.SignatureFooter) ? "не задана" : "выключена";
		var jitter = BotScheduleTimeHelper.FormatTimeJitter(details.TimeJitterMinutes);
		var tz = BotScheduleTimeHelper.FormatTimeZoneLabel(details.TimeZoneId, utcNow);

		return $"🛠 «{details.Name}» ({details.ChannelName})\n"
		       + $"Статус: {status} | Подпись: {signature} | Сдвиг: {jitter} | Пояс: {tz}\n\n"
		       + $"{BotScheduleTimeHelper.FormatScheduleGrid(localGrid)}";
	}

	private static InlineKeyboardMarkup BuildScheduleCardKeyboard(Guid scheduleId, bool hasMultipleSchedules)
	{
		List<InlineKeyboardButton[]> rows =
		[
			[InlineKeyboardButton.WithCallbackData("🕒 Настроить дни и время", $"mgd:{scheduleId:N}")],
			[
				InlineKeyboardButton.WithCallbackData("🎲 Сдвиг (±мин)", $"mgj:{scheduleId:N}"),
				InlineKeyboardButton.WithCallbackData("🌍 Часовой пояс", $"mgz:{scheduleId:N}")
			],
			[InlineKeyboardButton.WithCallbackData("🔄 Пересчитать время очереди", $"mgr:{scheduleId:N}")],
			[InlineKeyboardButton.WithCallbackData("🔀 Перемешать очередь", $"mgs:{scheduleId:N}")],
			[InlineKeyboardButton.WithCallbackData("✍️ Подпись канала", $"mgt:{scheduleId:N}")]
		];

		if (hasMultipleSchedules)
		{
			rows.Add([InlineKeyboardButton.WithCallbackData("⬅️ К списку расписаний", "mng:list")]);
		}

		return new InlineKeyboardMarkup(rows);
	}

	private static InlineKeyboardMarkup BuildManageListKeyboard(IReadOnlyList<BotScheduleDetails> schedules) =>
		new(schedules.Select(s => new[]
		{
			InlineKeyboardButton.WithCallbackData(
				$"{(s.IsActive ? "" : "⏸ ")}{s.Name} ({s.ChannelName})",
				$"mng:{s.Id:N}")
		}));

	private static InlineKeyboardMarkup BuildDaysMenuKeyboard(Guid scheduleId) =>
		new([
			[InlineKeyboardButton.WithCallbackData("Все дни (Пн–Вс)", $"mds:{scheduleId:N}:all")],
			[
				InlineKeyboardButton.WithCallbackData("Будни (Пн–Пт)", $"mds:{scheduleId:N}:wd"),
				InlineKeyboardButton.WithCallbackData("Выходные (Сб–Вс)", $"mds:{scheduleId:N}:we")
			],
			[
				InlineKeyboardButton.WithCallbackData("Пн", $"mds:{scheduleId:N}:1"),
				InlineKeyboardButton.WithCallbackData("Вт", $"mds:{scheduleId:N}:2"),
				InlineKeyboardButton.WithCallbackData("Ср", $"mds:{scheduleId:N}:3"),
				InlineKeyboardButton.WithCallbackData("Чт", $"mds:{scheduleId:N}:4")
			],
			[
				InlineKeyboardButton.WithCallbackData("Пт", $"mds:{scheduleId:N}:5"),
				InlineKeyboardButton.WithCallbackData("Сб", $"mds:{scheduleId:N}:6"),
				InlineKeyboardButton.WithCallbackData("Вс", $"mds:{scheduleId:N}:0")
			],
			[InlineKeyboardButton.WithCallbackData("🗑 Очистить день…", $"mdc:{scheduleId:N}")],
			[InlineKeyboardButton.WithCallbackData("⬅️ Назад", $"mng:{scheduleId:N}")]
		]);

	private static InlineKeyboardMarkup BuildClearDaysKeyboard(Guid scheduleId) =>
		new([
			[
				InlineKeyboardButton.WithCallbackData("Пн", $"mdd:{scheduleId:N}:1"),
				InlineKeyboardButton.WithCallbackData("Вт", $"mdd:{scheduleId:N}:2"),
				InlineKeyboardButton.WithCallbackData("Ср", $"mdd:{scheduleId:N}:3"),
				InlineKeyboardButton.WithCallbackData("Чт", $"mdd:{scheduleId:N}:4")
			],
			[
				InlineKeyboardButton.WithCallbackData("Пт", $"mdd:{scheduleId:N}:5"),
				InlineKeyboardButton.WithCallbackData("Сб", $"mdd:{scheduleId:N}:6"),
				InlineKeyboardButton.WithCallbackData("Вс", $"mdd:{scheduleId:N}:0")
			],
			[InlineKeyboardButton.WithCallbackData("🗑 Очистить всю сетку", $"mdd:{scheduleId:N}:all")],
			[InlineKeyboardButton.WithCallbackData("⬅️ Назад", $"mgd:{scheduleId:N}")]
		]);

	private static string BuildSignatureMenuText(BotScheduleDetails details)
	{
		var stateLabel = details.SignatureEnabled ? "✅ включена" : "⬜️ выключена";
		var body = string.IsNullOrWhiteSpace(details.SignatureFooter)
			? "(не задана)"
			: details.SignatureFooter;

		return $"✍️ Подпись канала «{details.Name}»\n"
		       + $"Статус: {stateLabel}\n\n"
		       + $"Текст (HTML):\n{body}";
	}

	private static InlineKeyboardMarkup BuildSignatureMenuKeyboard(BotScheduleDetails details)
	{
		var toggleText = details.SignatureEnabled ? "⬜️ Выключить подпись" : "✅ Включить подпись";
		List<InlineKeyboardButton[]> rows =
		[
			[InlineKeyboardButton.WithCallbackData(toggleText, $"mge:{details.Id:N}")],
			[InlineKeyboardButton.WithCallbackData("✏️ Изменить текст", $"mgf:{details.Id:N}")]
		];

		if (!string.IsNullOrWhiteSpace(details.SignatureFooter))
		{
			rows.Add([InlineKeyboardButton.WithCallbackData("🗑 Очистить подпись", $"mgx:{details.Id:N}")]);
		}

		rows.Add([InlineKeyboardButton.WithCallbackData("⬅️ Назад", $"mng:{details.Id:N}")]);
		return new InlineKeyboardMarkup(rows);
	}

	private static string BuildJitterMenuText(BotScheduleDetails details)
	{
		var label = BotScheduleTimeHelper.FormatTimeJitter(details.TimeJitterMinutes);
		return $"🎲 Сдвиг времени «{details.Name}»\n"
		       + $"Текущее значение: {label}\n\n"
		       + $"Новые посты сдвигаются случайно в пределах ±N минут от слота (максимум {TimePostingService.MaxTimeJitterMinutes} мин, соседние слоты не перекрываются).";
	}

	private static InlineKeyboardMarkup BuildJitterMenuKeyboard(Guid scheduleId) =>
		new([
			[
				InlineKeyboardButton.WithCallbackData("Выкл (0)", $"mjs:{scheduleId:N}:0"),
				InlineKeyboardButton.WithCallbackData("±5 мин", $"mjs:{scheduleId:N}:5"),
				InlineKeyboardButton.WithCallbackData("±10 мин", $"mjs:{scheduleId:N}:10"),
				InlineKeyboardButton.WithCallbackData("±15 мин", $"mjs:{scheduleId:N}:15")
			],
			[
				InlineKeyboardButton.WithCallbackData("±20 мин", $"mjs:{scheduleId:N}:20"),
				InlineKeyboardButton.WithCallbackData("±30 мин", $"mjs:{scheduleId:N}:30"),
				InlineKeyboardButton.WithCallbackData("✏️ Своё", $"mjc:{scheduleId:N}")
			],
			[InlineKeyboardButton.WithCallbackData("🔄 Пересчитать время очереди", $"mgr:{scheduleId:N}")],
			[InlineKeyboardButton.WithCallbackData("⬅️ Назад", $"mng:{scheduleId:N}")]
		]);

	private static InlineKeyboardMarkup BuildTimeZoneRegionsKeyboard(Guid scheduleId) =>
		new([
			[
				InlineKeyboardButton.WithCallbackData("🇷🇺 Россия", $"mzr:{scheduleId:N}:ru"),
				InlineKeyboardButton.WithCallbackData("🇪🇺 Европа", $"mzr:{scheduleId:N}:eu")
			],
			[
				InlineKeyboardButton.WithCallbackData("🌎 Америка", $"mzr:{scheduleId:N}:am"),
				InlineKeyboardButton.WithCallbackData("🌏 Азия / СНГ", $"mzr:{scheduleId:N}:as")
			],
			[
				InlineKeyboardButton.WithCallbackData("🌐 UTC", $"mzs:{scheduleId:N}:utc"),
				InlineKeyboardButton.WithCallbackData("⌨️ Ввести вручную", $"mzc:{scheduleId:N}")
			],
			[InlineKeyboardButton.WithCallbackData("⬅️ Назад", $"mng:{scheduleId:N}")]
		]);

	private static InlineKeyboardMarkup BuildTimeZoneCitiesKeyboard(
		Guid scheduleId,
		string regionCode,
		string currentTimeZoneId,
		DateTimeOffset utcNow
	)
	{
		var presets = TimeZoneCatalog.GetPresetsByRegion(regionCode);
		List<InlineKeyboardButton[]> rows = [];
		for (var i = 0; i < presets.Count; i += 2)
		{
			List<InlineKeyboardButton> pair = [];
			for (var j = 0; j < 2 && i + j < presets.Count; j++)
			{
				var (index, preset) = presets[i + j];
				var prefix = string.Equals(currentTimeZoneId, preset.IanaId, StringComparison.OrdinalIgnoreCase)
					? "✅ "
					: string.Empty;
				var offset = TimeZoneCatalog.GetUtcOffsetMinutes(preset.IanaId, utcNow);
				var text = $"{prefix}{preset.City} ({TimeZoneCatalog.FormatOffset(offset)})";
				pair.Add(InlineKeyboardButton.WithCallbackData(text, $"mzs:{scheduleId:N}:{index}"));
			}

			rows.Add([.. pair]);
		}

		rows.Add([InlineKeyboardButton.WithCallbackData("⬅️ К регионам", $"mgz:{scheduleId:N}")]);
		return new InlineKeyboardMarkup(rows);
	}

	private static InlineKeyboardMarkup BuildCancelKeyboard() =>
		new(InlineKeyboardButton.WithCallbackData("❌ Отмена", "inp:cancel"));

	private static bool TryResolveTargetDays(
		string code,
		out IReadOnlyList<DayOfWeek> days,
		out string label
	)
	{
		switch (code)
		{
			case "all":
				days = BotScheduleTimeHelper.OrderedDaysOfWeek;
				label = "Все дни (Пн–Вс)";
				return true;
			case "wd":
				days =
				[
					DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday,
					DayOfWeek.Thursday, DayOfWeek.Friday
				];
				label = "Будни (Пн–Пт)";
				return true;
			case "we":
				days = [DayOfWeek.Saturday, DayOfWeek.Sunday];
				label = "Выходные (Сб–Вс)";
				return true;
			default:
				if (int.TryParse(code, NumberStyles.None, CultureInfo.InvariantCulture, out var num)
				    && Enum.IsDefined(typeof(DayOfWeek), num))
				{
					var day = (DayOfWeek)num;
					days = [day];
					label = BotScheduleTimeHelper.GetDayShortName(day);
					return true;
				}

				days = [];
				label = string.Empty;
				return false;
		}
	}

	private static bool TryParseGuidSuffix(string data, string prefix, out Guid id)
	{
		id = Guid.Empty;
		return data.StartsWith(prefix, StringComparison.Ordinal)
		       && Guid.TryParseExact(data.AsSpan(prefix.Length), "N", out id);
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
			await botClient.EditMessageText(chatId, messageId, text, replyMarkup: markup, cancellationToken: ct);
		}
		catch (ApiRequestException ex) when (ex.Message.Contains("message is not modified",
			StringComparison.OrdinalIgnoreCase))
		{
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
			await botClient.AnswerCallbackQuery(callbackQueryId, text: text, showAlert: showAlert,
				cancellationToken: ct);
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
		}
	}

	private enum RecalculateStatus
	{
		Success,
		NotFound,
		NoScheduleTime,
		EmptyQueue
	}

	private sealed record RecalculateOutcome(
		RecalculateStatus Status,
		string ScheduleName,
		string TimeZoneId,
		int Count,
		DateTimeOffset? FirstTime,
		DateTimeOffset? LastTime
	)
	{
		public static RecalculateOutcome NotFound() =>
			new(RecalculateStatus.NotFound, string.Empty, TimeZoneCatalog.DefaultTimeZoneId, 0, null, null);

		public static RecalculateOutcome NoScheduleTime(string name) =>
			new(RecalculateStatus.NoScheduleTime, name, TimeZoneCatalog.DefaultTimeZoneId, 0, null, null);

		public static RecalculateOutcome EmptyQueue(string name) =>
			new(RecalculateStatus.EmptyQueue, name, TimeZoneCatalog.DefaultTimeZoneId, 0, null, null);

		public static RecalculateOutcome Success(
			string name,
			string timeZoneId,
			int count,
			DateTimeOffset first,
			DateTimeOffset last
		) => new(RecalculateStatus.Success, name, timeZoneId, count, first, last);
	}
}
