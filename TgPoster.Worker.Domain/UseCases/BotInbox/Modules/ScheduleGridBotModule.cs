using System.Globalization;
using System.Text;
using Shared.Services;
using Shared.Utilities;
using Telegram.Bot.Types.ReplyMarkups;
using TgPoster.Worker.Domain.UseCases.BotInbox.Ui;

namespace TgPoster.Worker.Domain.UseCases.BotInbox.Modules;

internal sealed record DayTimesInputPayload(IReadOnlyList<DayOfWeek> TargetDays, string TargetLabel);

internal sealed class ScheduleGridBotModule(
	IBotInboxStorage storage,
	BotConversationStateStore stateStore,
	BotUiClient ui,
	TimeProvider timeProvider
) : IBotCallbackModule
{
	public const string DayTimesInputKey = "gr:day";
	public const string JitterInputKey = "gr:jit";
	public const string TimeZoneInputKey = "gr:tz";

	public string RoutePrefix => BotNavigation.GridRoute;

	public async Task HandleCallbackAsync(BotCallbackContext ctx, CancellationToken ct)
	{
		if (!ctx.Data.TryGetGuidArg(0, out var scheduleId))
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Некорректная кнопка", true, ct);
			return;
		}

		if (!ctx.Actor.CanViewSchedule(scheduleId))
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Нет доступа к этому каналу", true, ct);
			return;
		}

		if (ctx.Data.Action != "open"
		    && !ctx.Actor.HasSchedulePermission(scheduleId, p => p.CanManageScheduleGrid))
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для изменения расписания", true, ct);
			return;
		}

		switch (ctx.Data.Action)
		{
			case "open":
				await ShowGridOverviewAsync(ctx, scheduleId, toast: null, ct);
				return;
			case "days":
				await ShowDaysSelectAsync(ctx, scheduleId, ct);
				return;
			case "day":
				await StartDayTimesInputAsync(ctx, scheduleId, ctx.Data.Arg(1), ct);
				return;
			case "clr":
				await ShowClearDaysMenuAsync(ctx, scheduleId, ct);
				return;
			case "cd":
				await HandleClearSingleDayAsync(ctx, scheduleId, ctx.Data.Arg(1), ct);
				return;
			case "clra_ask":
				await ShowClearAllConfirmAsync(ctx, scheduleId, ct);
				return;
			case "clra_ok":
				await HandleClearAllDaysAsync(ctx, scheduleId, ct);
				return;
			case "jit":
				await ShowJitterMenuAsync(ctx, scheduleId, toast: null, ct);
				return;
			case "js":
				await HandleSetJitterPresetAsync(ctx, scheduleId, ctx.Data.Arg(1), ct);
				return;
			case "jc":
				await StartJitterInputAsync(ctx, scheduleId, ct);
				return;
			case "tz":
				await ShowTimeZoneRegionsAsync(ctx, scheduleId, ct);
				return;
			case "tzr":
				await ShowTimeZoneCitiesAsync(ctx, scheduleId, ctx.Data.Arg(1), ct);
				return;
			case "tzs":
				await HandleSetTimeZonePresetAsync(ctx, scheduleId, ctx.Data.Arg(1), ct);
				return;
			case "tzc":
				await StartTimeZoneInputAsync(ctx, scheduleId, ct);
				return;
			default:
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
				return;
		}
	}

	/// <summary>
	///     Обрабатывает текстовый ввод времени публикаций для выбранных дней
	/// </summary>
	/// <param name="ctx"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	public async Task HandleDayTimesInputAsync(BotInputContext ctx, CancellationToken ct)
	{
		if (ctx.State.ScheduleId is not { } scheduleId
		    || ctx.State.Payload is not DayTimesInputPayload { TargetDays.Count: > 0 } payload)
		{
			stateStore.Clear(ctx.Bot.BotId, ctx.Message.Chat.Id);
			return;
		}

		if (!ctx.Actor.HasSchedulePermission(scheduleId, p => p.CanManageScheduleGrid))
		{
			stateStore.Clear(ctx.Bot.BotId, ctx.Message.Chat.Id);
			await ClearPromptMarkupAsync(ctx, ct);
			await ui.SendHtmlAsync(ctx.BotClient, ctx.Message.Chat.Id, "⛔️ Недостаточно прав для изменения расписания.", ct: ct);
			return;
		}

		if (!BotScheduleTimeHelper.TryParseDayTimes(ctx.Message.Text, out var parsedTimes, out var error))
		{
			await RePromptValidationErrorAsync(ctx, $"⚠️ {BotUiClient.Html(error)}", ct);
			return;
		}

		stateStore.Clear(ctx.Bot.BotId, ctx.Message.Chat.Id);
		await ClearPromptMarkupAsync(ctx, ct);

		var now = timeProvider.GetUtcNow();
		var (details, localGrid) = await storage.ExecuteInScheduleLockAsync(scheduleId, async innerCt =>
		{
			var d = await storage.GetScheduleDetailsAsync(ctx.Bot.BotId, scheduleId, innerCt);
			if (d is null)
			{
				return ((BotScheduleDetails?)null, new Dictionary<DayOfWeek, List<TimeOnly>>());
			}

			var utcGrid = await storage.GetScheduleTimeAsync(scheduleId, innerCt);
			var local = BotScheduleTimeHelper.ToLocalSchedule(utcGrid, d.TimeZoneId, now);
			foreach (var day in payload.TargetDays)
			{
				local[day] = [.. parsedTimes];
			}

			var updatedUtc = BotScheduleTimeHelper.ToUtcSchedule(local, d.TimeZoneId, now);
			await storage.ReplaceScheduleDaysAsync(scheduleId, updatedUtc, innerCt);
			return (d, local);
		}, ct);

		if (details is null)
		{
			await ui.SendHtmlAsync(ctx.BotClient, ctx.Message.Chat.Id, "⚠️ Расписание не найдено.", ct: ct);
			return;
		}

		var tz = BotScheduleTimeHelper.FormatTimeZoneLabel(details.TimeZoneId, now);
		var gridHtml = BotUiClient.Html(BotScheduleTimeHelper.FormatScheduleGrid(localGrid));

		List<InlineKeyboardButton[]> keyboardRows = [];
		if (ctx.Actor.HasSchedulePermission(scheduleId, p => p.CanEditPostTime))
		{
			keyboardRows.Add([InlineKeyboardButton.WithCallbackData("🔄 Пересчитать время очереди", BotNavigation.QueueRecalc(scheduleId))]);
		}

		keyboardRows.Add([
			InlineKeyboardButton.WithCallbackData("🕒 К сетке", BotNavigation.GridOpen(scheduleId)),
			InlineKeyboardButton.WithCallbackData("📢 К каналу", BotNavigation.ChannelOpen(scheduleId))
		]);
		var keyboard = new InlineKeyboardMarkup(keyboardRows);

		await ui.SendHtmlAsync(
			ctx.BotClient,
			ctx.Message.Chat.Id,
			$"✅ Сетка <b>{BotUiClient.Html(details.Name)}</b> обновлена ({BotUiClient.Html(payload.TargetLabel)}, {BotUiClient.Html(tz)})\n\n"
			+ $"<blockquote>{gridHtml}</blockquote>",
			keyboard,
			ct: ct);
	}

	/// <summary>
	///     Обрабатывает текстовый ввод случайного сдвига времени публикаций
	/// </summary>
	/// <param name="ctx"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	public async Task HandleJitterInputAsync(BotInputContext ctx, CancellationToken ct)
	{
		if (ctx.State.ScheduleId is not { } scheduleId)
		{
			stateStore.Clear(ctx.Bot.BotId, ctx.Message.Chat.Id);
			return;
		}

		if (!ctx.Actor.HasSchedulePermission(scheduleId, p => p.CanManageScheduleGrid))
		{
			stateStore.Clear(ctx.Bot.BotId, ctx.Message.Chat.Id);
			await ClearPromptMarkupAsync(ctx, ct);
			await ui.SendHtmlAsync(ctx.BotClient, ctx.Message.Chat.Id, "⛔️ Недостаточно прав для изменения расписания.", ct: ct);
			return;
		}

		if (!BotScheduleTimeHelper.TryParseTimeJitter(ctx.Message.Text, out var minutes, out var error))
		{
			await RePromptValidationErrorAsync(ctx, $"⚠️ {BotUiClient.Html(error)}", ct);
			return;
		}

		stateStore.Clear(ctx.Bot.BotId, ctx.Message.Chat.Id);
		await ClearPromptMarkupAsync(ctx, ct);

		var details = await storage.GetScheduleDetailsAsync(ctx.Bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await ui.SendHtmlAsync(ctx.BotClient, ctx.Message.Chat.Id, "⚠️ Расписание не найдено.", ct: ct);
			return;
		}

		await storage.UpdateScheduleTimeJitterAsync(ctx.Bot.BotId, scheduleId, minutes, ct);

		var label = BotScheduleTimeHelper.FormatTimeJitter(minutes);
		List<InlineKeyboardButton[]> keyboardRows = [];
		if (ctx.Actor.HasSchedulePermission(scheduleId, p => p.CanEditPostTime))
		{
			keyboardRows.Add([InlineKeyboardButton.WithCallbackData("🔄 Пересчитать время очереди", BotNavigation.QueueRecalc(scheduleId))]);
		}

		keyboardRows.Add([
			InlineKeyboardButton.WithCallbackData("🕒 К сетке", BotNavigation.GridOpen(scheduleId)),
			InlineKeyboardButton.WithCallbackData("📢 К каналу", BotNavigation.ChannelOpen(scheduleId))
		]);
		var keyboard = new InlineKeyboardMarkup(keyboardRows);

		await ui.SendHtmlAsync(
			ctx.BotClient,
			ctx.Message.Chat.Id,
			$"✅ Сдвиг времени для <b>{BotUiClient.Html(details.Name)}</b>: <b>{BotUiClient.Html(label)}</b>\n"
			+ "Новое значение будет применяться к новым постам и при пересчёте очереди.",
			keyboard,
			ct: ct);
	}

	/// <summary>
	///     Обрабатывает текстовый ввод часового пояса расписания
	/// </summary>
	/// <param name="ctx"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	public async Task HandleTimeZoneInputAsync(BotInputContext ctx, CancellationToken ct)
	{
		if (ctx.State.ScheduleId is not { } scheduleId)
		{
			stateStore.Clear(ctx.Bot.BotId, ctx.Message.Chat.Id);
			return;
		}

		if (!ctx.Actor.HasSchedulePermission(scheduleId, p => p.CanManageScheduleGrid))
		{
			stateStore.Clear(ctx.Bot.BotId, ctx.Message.Chat.Id);
			await ClearPromptMarkupAsync(ctx, ct);
			await ui.SendHtmlAsync(ctx.BotClient, ctx.Message.Chat.Id, "⛔️ Недостаточно прав для изменения расписания.", ct: ct);
			return;
		}

		if (!BotScheduleTimeHelper.TryParseTimeZone(ctx.Message.Text, out var timeZoneId))
		{
			await RePromptValidationErrorAsync(
				ctx,
				"⚠️ Не удалось распознать часовой пояс.\n"
				+ "Примеры: <code>Москва</code>, <code>Екатеринбург</code>, <code>Europe/Berlin</code>, <code>America/New_York</code>, <code>мск+2</code>, <code>+3</code>, <code>UTC</code>",
				ct);
			return;
		}

		stateStore.Clear(ctx.Bot.BotId, ctx.Message.Chat.Id);
		await ClearPromptMarkupAsync(ctx, ct);

		var details = await storage.GetScheduleDetailsAsync(ctx.Bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await ui.SendHtmlAsync(ctx.BotClient, ctx.Message.Chat.Id, "⚠️ Расписание не найдено.", ct: ct);
			return;
		}

		await storage.UpdateScheduleTimeZoneAsync(ctx.Bot.BotId, scheduleId, timeZoneId, ct);

		var encodedId = BotCallbackCodec.EncodeGuid(scheduleId);
		var label = BotScheduleTimeHelper.FormatTimeZoneLabel(timeZoneId, timeProvider.GetUtcNow());
		var keyboard = new InlineKeyboardMarkup([
			[
				InlineKeyboardButton.WithCallbackData("🕒 К сетке", BotNavigation.GridOpen(scheduleId)),
				InlineKeyboardButton.WithCallbackData("🌍 К поясам", BotCallbackCodec.Build(BotNavigation.GridRoute, "tz", encodedId))
			],
			[InlineKeyboardButton.WithCallbackData("📢 К каналу", BotNavigation.ChannelOpen(scheduleId))]
		]);

		await ui.SendHtmlAsync(
			ctx.BotClient,
			ctx.Message.Chat.Id,
			$"✅ Часовой пояс для <b>{BotUiClient.Html(details.Name)}</b> обновлён: <b>{BotUiClient.Html(label)}</b>",
			keyboard,
			ct: ct);
	}

	private async Task ShowGridOverviewAsync(
		BotCallbackContext ctx,
		Guid scheduleId,
		string? toast,
		CancellationToken ct
	)
	{
		var details = await storage.GetScheduleDetailsAsync(ctx.Bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		var now = timeProvider.GetUtcNow();
		var utcGrid = await storage.GetScheduleTimeAsync(scheduleId, ct);
		var localGrid = BotScheduleTimeHelper.ToLocalSchedule(utcGrid, details.TimeZoneId, now);
		var tz = BotScheduleTimeHelper.FormatTimeZoneLabel(details.TimeZoneId, now);
		var jitter = BotScheduleTimeHelper.FormatTimeJitter(details.TimeJitterMinutes);
		var slotsPerWeek = localGrid.Values.Sum(x => x.Count);

		var sb = new StringBuilder();
		sb.Append("🕒 <b>Сетка и время — ").Append(BotUiClient.Html(details.Name)).AppendLine("</b>");
		sb.Append("Пояс: ").Append(BotUiClient.Html(tz))
			.Append(" · Сдвиг: ").Append(BotUiClient.Html(jitter))
			.Append(" · Слотов в неделю: ").AppendLine(slotsPerWeek.ToString(CultureInfo.InvariantCulture));
		sb.AppendLine();
		sb.Append("<blockquote>")
			.Append(BotUiClient.Html(BotScheduleTimeHelper.FormatScheduleGrid(localGrid)))
			.Append("</blockquote>");

		var encodedId = BotCallbackCodec.EncodeGuid(scheduleId);
		List<InlineKeyboardButton[]> rows = [];
		if (ctx.Actor.HasSchedulePermission(scheduleId, p => p.CanManageScheduleGrid))
		{
			rows.Add([InlineKeyboardButton.WithCallbackData("📅 Настроить дни", BotCallbackCodec.Build(BotNavigation.GridRoute, "days", encodedId))]);
			rows.Add([
				InlineKeyboardButton.WithCallbackData($"🎲 Сдвиг: {jitter}", BotCallbackCodec.Build(BotNavigation.GridRoute, "jit", encodedId)),
				InlineKeyboardButton.WithCallbackData("🌍 Часовой пояс", BotCallbackCodec.Build(BotNavigation.GridRoute, "tz", encodedId))
			]);
			rows.Add([InlineKeyboardButton.WithCallbackData("🗑 Очистить день…", BotCallbackCodec.Build(BotNavigation.GridRoute, "clr", encodedId))]);
		}

		rows.Add(BotNavigation.NavRow("⬅️ Канал", BotNavigation.ChannelOpen(scheduleId)));
		var keyboard = new InlineKeyboardMarkup(rows);

		await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, sb.ToString(), keyboard, ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, toast, ct: ct);
	}

	private async Task ShowDaysSelectAsync(BotCallbackContext ctx, Guid scheduleId, CancellationToken ct)
	{
		var details = await storage.GetScheduleDetailsAsync(ctx.Bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		var now = timeProvider.GetUtcNow();
		var utcGrid = await storage.GetScheduleTimeAsync(scheduleId, ct);
		var localGrid = BotScheduleTimeHelper.ToLocalSchedule(utcGrid, details.TimeZoneId, now);
		var tz = BotScheduleTimeHelper.FormatTimeZoneLabel(details.TimeZoneId, now);

		var text = $"📅 <b>Настройка дней — {BotUiClient.Html(details.Name)}</b> ({BotUiClient.Html(tz)})\n\n"
		           + $"<blockquote>{BotUiClient.Html(BotScheduleTimeHelper.FormatScheduleGrid(localGrid))}</blockquote>\n\n"
		           + "Выберите, для каких дней задать время:";

		var encodedId = BotCallbackCodec.EncodeGuid(scheduleId);
		var keyboard = new InlineKeyboardMarkup([
			[InlineKeyboardButton.WithCallbackData("Все дни (Пн–Вс)", DayData(encodedId, "all"))],
			[
				InlineKeyboardButton.WithCallbackData("Будни (Пн–Пт)", DayData(encodedId, "wd")),
				InlineKeyboardButton.WithCallbackData("Выходные (Сб–Вс)", DayData(encodedId, "we"))
			],
			[
				InlineKeyboardButton.WithCallbackData("Пн", DayData(encodedId, "1")),
				InlineKeyboardButton.WithCallbackData("Вт", DayData(encodedId, "2")),
				InlineKeyboardButton.WithCallbackData("Ср", DayData(encodedId, "3")),
				InlineKeyboardButton.WithCallbackData("Чт", DayData(encodedId, "4"))
			],
			[
				InlineKeyboardButton.WithCallbackData("Пт", DayData(encodedId, "5")),
				InlineKeyboardButton.WithCallbackData("Сб", DayData(encodedId, "6")),
				InlineKeyboardButton.WithCallbackData("Вс", DayData(encodedId, "0"))
			],
			BotNavigation.NavRow("⬅️ Сетка", BotNavigation.GridOpen(scheduleId))
		]);

		await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, keyboard, ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
	}

	private async Task StartDayTimesInputAsync(
		BotCallbackContext ctx,
		Guid scheduleId,
		string? dayCode,
		CancellationToken ct
	)
	{
		if (dayCode is null || !TryResolveTargetDays(dayCode, out var targetDays, out var label))
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Неизвестный день", true, ct);
			return;
		}

		var details = await storage.GetScheduleDetailsAsync(ctx.Bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		var tz = BotScheduleTimeHelper.FormatTimeZoneLabel(details.TimeZoneId, timeProvider.GetUtcNow());
		var prompt = await ui.SendHtmlAsync(
			ctx.BotClient,
			ctx.ChatId,
			$"🕒 Настройка времени для <b>{BotUiClient.Html(details.Name)}</b> — {BotUiClient.Html(label)} ({BotUiClient.Html(tz)})\n\n"
			+ "Отправьте время одним из способов (нажмите на пример, чтобы скопировать):\n"
			+ "• списком: <code>10:00 14:00 18:30</code>\n"
			+ "• интервалом: <code>09:00-21:00 2ч</code> или <code>10:00-18:00 90м</code>",
			BotNavigation.BuildCancelInputKeyboard(),
			ct: ct);

		stateStore.Set(
			ctx.Bot.BotId,
			ctx.ChatId,
			DayTimesInputKey,
			scheduleId,
			prompt.MessageId,
			BotNavigation.GridOpen(scheduleId),
			new DayTimesInputPayload(targetDays, label));

		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
	}

	private async Task ShowClearDaysMenuAsync(BotCallbackContext ctx, Guid scheduleId, CancellationToken ct)
	{
		var details = await storage.GetScheduleDetailsAsync(ctx.Bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		var utcGrid = await storage.GetScheduleTimeAsync(scheduleId, ct);
		var localGrid = BotScheduleTimeHelper.ToLocalSchedule(utcGrid, details.TimeZoneId, timeProvider.GetUtcNow());

		var text = $"🗑 <b>Очистка слотов — {BotUiClient.Html(details.Name)}</b>\n\n"
		           + $"<blockquote>{BotUiClient.Html(BotScheduleTimeHelper.FormatScheduleGrid(localGrid))}</blockquote>\n\n"
		           + "Выберите день для очистки:";

		var encodedId = BotCallbackCodec.EncodeGuid(scheduleId);
		var keyboard = new InlineKeyboardMarkup([
			[
				InlineKeyboardButton.WithCallbackData("Пн", ClearDayData(encodedId, "1")),
				InlineKeyboardButton.WithCallbackData("Вт", ClearDayData(encodedId, "2")),
				InlineKeyboardButton.WithCallbackData("Ср", ClearDayData(encodedId, "3")),
				InlineKeyboardButton.WithCallbackData("Чт", ClearDayData(encodedId, "4"))
			],
			[
				InlineKeyboardButton.WithCallbackData("Пт", ClearDayData(encodedId, "5")),
				InlineKeyboardButton.WithCallbackData("Сб", ClearDayData(encodedId, "6")),
				InlineKeyboardButton.WithCallbackData("Вс", ClearDayData(encodedId, "0"))
			],
			[
				InlineKeyboardButton.WithCallbackData(
					"🗑 Очистить всю сетку",
					BotCallbackCodec.Build(BotNavigation.GridRoute, "clra_ask", encodedId))
			],
			BotNavigation.NavRow("⬅️ Сетка", BotNavigation.GridOpen(scheduleId))
		]);

		await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, keyboard, ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
	}

	private async Task HandleClearSingleDayAsync(
		BotCallbackContext ctx,
		Guid scheduleId,
		string? dayCode,
		CancellationToken ct
	)
	{
		if (dayCode is null || !TryResolveTargetDays(dayCode, out var targetDays, out var label))
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Неизвестный день", true, ct);
			return;
		}

		var cleared = await ClearTargetDaysAsync(ctx.Bot.BotId, scheduleId, targetDays, ct);
		if (!cleared)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		await ShowGridOverviewAsync(ctx, scheduleId, $"День {label} очищен", ct);
	}

	private async Task ShowClearAllConfirmAsync(BotCallbackContext ctx, Guid scheduleId, CancellationToken ct)
	{
		var details = await storage.GetScheduleDetailsAsync(ctx.Bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		var encodedId = BotCallbackCodec.EncodeGuid(scheduleId);
		var keyboard = BotNavigation.BuildConfirmKeyboard(
			BotCallbackCodec.Build(BotNavigation.GridRoute, "clra_ok", encodedId),
			BotCallbackCodec.Build(BotNavigation.GridRoute, "clr", encodedId),
			"🗑 Да, очистить всю сетку",
			"⬅️ Отмена");

		await ui.EditHtmlAsync(
			ctx.BotClient,
			ctx.ChatId,
			ctx.MessageId,
			$"⚠️ <b>Подтверждение</b>\n\nТочно очистить всю недельную сетку публикаций для <b>{BotUiClient.Html(details.Name)}</b>?",
			keyboard,
			ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
	}

	private async Task HandleClearAllDaysAsync(BotCallbackContext ctx, Guid scheduleId, CancellationToken ct)
	{
		var cleared = await ClearTargetDaysAsync(
			ctx.Bot.BotId,
			scheduleId,
			BotScheduleTimeHelper.OrderedDaysOfWeek,
			ct);

		if (!cleared)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		await ShowGridOverviewAsync(ctx, scheduleId, "Вся сетка очищена", ct);
	}

	private async Task<bool> ClearTargetDaysAsync(
		Guid botId,
		Guid scheduleId,
		IReadOnlyList<DayOfWeek> targetDays,
		CancellationToken ct
	)
	{
		var now = timeProvider.GetUtcNow();
		var details = await storage.ExecuteInScheduleLockAsync(scheduleId, async innerCt =>
		{
			var d = await storage.GetScheduleDetailsAsync(botId, scheduleId, innerCt);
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

		return details is not null;
	}

	private async Task ShowJitterMenuAsync(
		BotCallbackContext ctx,
		Guid scheduleId,
		string? toast,
		CancellationToken ct
	)
	{
		var details = await storage.GetScheduleDetailsAsync(ctx.Bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		var label = BotScheduleTimeHelper.FormatTimeJitter(details.TimeJitterMinutes);
		var text = $"🎲 <b>Сдвиг времени — {BotUiClient.Html(details.Name)}</b>\n"
		           + $"Текущее значение: <b>{BotUiClient.Html(label)}</b>\n\n"
		           + $"Новые посты сдвигаются случайно в пределах ±N минут от слота (максимум {TimePostingService.MaxTimeJitterMinutes} мин, соседние слоты не перекрываются).";

		var encodedId = BotCallbackCodec.EncodeGuid(scheduleId);
		var current = details.TimeJitterMinutes;
		List<InlineKeyboardButton[]> jitterRows =
		[
			[
				JitterButton(encodedId, 0, "Выкл (0)", current),
				JitterButton(encodedId, 5, "±5 мин", current),
				JitterButton(encodedId, 10, "±10 мин", current),
				JitterButton(encodedId, 15, "±15 мин", current)
			],
			[
				JitterButton(encodedId, 20, "±20 мин", current),
				JitterButton(encodedId, 30, "±30 мин", current),
				InlineKeyboardButton.WithCallbackData("✏️ Своё", BotCallbackCodec.Build(BotNavigation.GridRoute, "jc", encodedId))
			]
		];
		if (ctx.Actor.HasSchedulePermission(scheduleId, p => p.CanEditPostTime))
		{
			jitterRows.Add([InlineKeyboardButton.WithCallbackData("🔄 Пересчитать время очереди", BotNavigation.QueueRecalc(scheduleId))]);
		}

		jitterRows.Add(BotNavigation.NavRow("⬅️ Сетка", BotNavigation.GridOpen(scheduleId)));
		var keyboard = new InlineKeyboardMarkup(jitterRows);

		await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, keyboard, ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, toast, ct: ct);
	}

	private async Task HandleSetJitterPresetAsync(
		BotCallbackContext ctx,
		Guid scheduleId,
		string? rawMinutes,
		CancellationToken ct
	)
	{
		if (!int.TryParse(rawMinutes, NumberStyles.None, CultureInfo.InvariantCulture, out var minutes)
		    || minutes > TimePostingService.MaxTimeJitterMinutes)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Некорректная кнопка", true, ct);
			return;
		}

		var details = await storage.GetScheduleDetailsAsync(ctx.Bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		await storage.UpdateScheduleTimeJitterAsync(ctx.Bot.BotId, scheduleId, minutes, ct);
		var notice = minutes == 0 ? "Сдвиг времени выключен" : $"Сдвиг времени: ±{minutes} мин";
		await ShowJitterMenuAsync(ctx, scheduleId, notice, ct);
	}

	private async Task StartJitterInputAsync(BotCallbackContext ctx, Guid scheduleId, CancellationToken ct)
	{
		var details = await storage.GetScheduleDetailsAsync(ctx.Bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		var prompt = await ui.SendHtmlAsync(
			ctx.BotClient,
			ctx.ChatId,
			$"🎲 Введите случайный сдвиг времени для <b>{BotUiClient.Html(details.Name)}</b> в минутах "
			+ $"(от 0 до {TimePostingService.MaxTimeJitterMinutes}, например <code>15</code> или <code>0</code> чтобы выключить):",
			BotNavigation.BuildCancelInputKeyboard(),
			ct: ct);

		var encodedId = BotCallbackCodec.EncodeGuid(scheduleId);
		stateStore.Set(
			ctx.Bot.BotId,
			ctx.ChatId,
			JitterInputKey,
			scheduleId,
			prompt.MessageId,
			BotCallbackCodec.Build(BotNavigation.GridRoute, "jit", encodedId));

		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
	}

	private async Task ShowTimeZoneRegionsAsync(BotCallbackContext ctx, Guid scheduleId, CancellationToken ct)
	{
		var details = await storage.GetScheduleDetailsAsync(ctx.Bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		var now = timeProvider.GetUtcNow();
		var text = $"🌍 <b>Часовой пояс — {BotUiClient.Html(details.Name)}</b>\n"
		           + $"Текущий: <b>{BotUiClient.Html(BotScheduleTimeHelper.FormatTimeZoneLabel(details.TimeZoneId, now))}</b>\n\n"
		           + "Выберите регион или введите город / IANA вручную:";

		var encodedId = BotCallbackCodec.EncodeGuid(scheduleId);
		var keyboard = new InlineKeyboardMarkup([
			[
				InlineKeyboardButton.WithCallbackData("🇷🇺 Россия", TzRegionData(encodedId, "ru")),
				InlineKeyboardButton.WithCallbackData("🇪🇺 Европа", TzRegionData(encodedId, "eu"))
			],
			[
				InlineKeyboardButton.WithCallbackData("🌎 Америка", TzRegionData(encodedId, "am")),
				InlineKeyboardButton.WithCallbackData("🌏 Азия / СНГ", TzRegionData(encodedId, "as"))
			],
			[
				InlineKeyboardButton.WithCallbackData("🌐 UTC", BotCallbackCodec.Build(BotNavigation.GridRoute, "tzs", encodedId, "utc")),
				InlineKeyboardButton.WithCallbackData("⌨️ Ввести вручную", BotCallbackCodec.Build(BotNavigation.GridRoute, "tzc", encodedId))
			],
			BotNavigation.NavRow("⬅️ Сетка", BotNavigation.GridOpen(scheduleId))
		]);

		await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, keyboard, ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
	}

	private async Task ShowTimeZoneCitiesAsync(
		BotCallbackContext ctx,
		Guid scheduleId,
		string? regionCode,
		CancellationToken ct
	)
	{
		var region = TimeZoneCatalog.Regions.FirstOrDefault(r => string.Equals(r.Code, regionCode, StringComparison.Ordinal));
		if (region is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Неизвестный регион", true, ct);
			return;
		}

		var details = await storage.GetScheduleDetailsAsync(ctx.Bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		var now = timeProvider.GetUtcNow();
		var text = $"🌍 <b>Часовой пояс — {BotUiClient.Html(details.Name)}</b> ({BotUiClient.Html(region.Title)})\n"
		           + $"Текущий: <b>{BotUiClient.Html(BotScheduleTimeHelper.FormatTimeZoneLabel(details.TimeZoneId, now))}</b>\n\n"
		           + "Выберите город:";

		var encodedId = BotCallbackCodec.EncodeGuid(scheduleId);
		var presets = TimeZoneCatalog.GetPresetsByRegion(region.Code);
		List<InlineKeyboardButton[]> rows = [];
		for (var i = 0; i < presets.Count; i += 2)
		{
			List<InlineKeyboardButton> pair = [];
			for (var j = 0; j < 2 && i + j < presets.Count; j++)
			{
				var (index, preset) = presets[i + j];
				var prefix = string.Equals(details.TimeZoneId, preset.IanaId, StringComparison.OrdinalIgnoreCase)
					? "✅ "
					: string.Empty;
				var offset = TimeZoneCatalog.GetUtcOffsetMinutes(preset.IanaId, now);
				var label = $"{prefix}{preset.City} ({TimeZoneCatalog.FormatOffset(offset)})";
				pair.Add(InlineKeyboardButton.WithCallbackData(
					label,
					BotCallbackCodec.Build(BotNavigation.GridRoute, "tzs", encodedId, index.ToString(CultureInfo.InvariantCulture))));
			}

			rows.Add([.. pair]);
		}

		rows.Add(BotNavigation.NavRow("⬅️ Регионы", BotCallbackCodec.Build(BotNavigation.GridRoute, "tz", encodedId)));
		await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, new InlineKeyboardMarkup(rows), ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
	}

	private async Task HandleSetTimeZonePresetAsync(
		BotCallbackContext ctx,
		Guid scheduleId,
		string? rawPreset,
		CancellationToken ct
	)
	{
		string timeZoneId;
		if (string.Equals(rawPreset, "utc", StringComparison.Ordinal))
		{
			timeZoneId = TimeZoneCatalog.DefaultTimeZoneId;
		}
		else if (int.TryParse(rawPreset, NumberStyles.None, CultureInfo.InvariantCulture, out var index)
		         && index >= 0 && index < TimeZoneCatalog.Presets.Count)
		{
			timeZoneId = TimeZoneCatalog.Presets[index].IanaId;
		}
		else
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Неизвестный часовой пояс", true, ct);
			return;
		}

		var details = await storage.GetScheduleDetailsAsync(ctx.Bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		await storage.UpdateScheduleTimeZoneAsync(ctx.Bot.BotId, scheduleId, timeZoneId, ct);
		var label = BotScheduleTimeHelper.FormatTimeZoneLabel(timeZoneId, timeProvider.GetUtcNow());
		await ShowGridOverviewAsync(ctx, scheduleId, $"Часовой пояс: {label}", ct);
	}

	private async Task StartTimeZoneInputAsync(BotCallbackContext ctx, Guid scheduleId, CancellationToken ct)
	{
		var details = await storage.GetScheduleDetailsAsync(ctx.Bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		var prompt = await ui.SendHtmlAsync(
			ctx.BotClient,
			ctx.ChatId,
			$"🌍 Введите часовой пояс для <b>{BotUiClient.Html(details.Name)}</b>.\n"
			+ "Примеры: <code>Москва</code>, <code>Екатеринбург</code>, <code>Europe/Berlin</code>, <code>America/New_York</code>, <code>мск+2</code>, <code>+3</code>",
			BotNavigation.BuildCancelInputKeyboard(),
			ct: ct);

		var encodedId = BotCallbackCodec.EncodeGuid(scheduleId);
		stateStore.Set(
			ctx.Bot.BotId,
			ctx.ChatId,
			TimeZoneInputKey,
			scheduleId,
			prompt.MessageId,
			BotCallbackCodec.Build(BotNavigation.GridRoute, "tz", encodedId));

		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
	}

	private async Task RePromptValidationErrorAsync(BotInputContext ctx, string htmlError, CancellationToken ct)
	{
		await ClearPromptMarkupAsync(ctx, ct);
		var newPrompt = await ui.SendHtmlAsync(
			ctx.BotClient,
			ctx.Message.Chat.Id,
			htmlError,
			BotNavigation.BuildCancelInputKeyboard(),
			ct: ct);

		stateStore.Set(
			ctx.Bot.BotId,
			ctx.Message.Chat.Id,
			ctx.State.InputKey,
			ctx.State.ScheduleId,
			newPrompt.MessageId,
			ctx.State.ReturnCallbackData,
			ctx.State.Payload);
	}

	private async Task ClearPromptMarkupAsync(BotInputContext ctx, CancellationToken ct)
	{
		if (ctx.State.PromptMessageId is { } promptId)
		{
			await ui.ClearMarkupAsync(ctx.BotClient, ctx.Message.Chat.Id, promptId, ct);
		}
	}

	private static InlineKeyboardButton JitterButton(string encodedId, int minutes, string label, int current)
	{
		var prefix = current == minutes ? "✅ " : string.Empty;
		return InlineKeyboardButton.WithCallbackData(
			$"{prefix}{label}",
			BotCallbackCodec.Build(BotNavigation.GridRoute, "js", encodedId, minutes.ToString(CultureInfo.InvariantCulture)));
	}

	private static string DayData(string encodedId, string code) =>
		BotCallbackCodec.Build(BotNavigation.GridRoute, "day", encodedId, code);

	private static string ClearDayData(string encodedId, string code) =>
		BotCallbackCodec.Build(BotNavigation.GridRoute, "cd", encodedId, code);

	private static string TzRegionData(string encodedId, string region) =>
		BotCallbackCodec.Build(BotNavigation.GridRoute, "tzr", encodedId, region);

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
}

internal sealed class DayTimesInputHandler(ScheduleGridBotModule module) : IBotInputHandler
{
	public string InputKey => ScheduleGridBotModule.DayTimesInputKey;

	public Task HandleInputAsync(BotInputContext ctx, CancellationToken ct) =>
		module.HandleDayTimesInputAsync(ctx, ct);
}

internal sealed class JitterInputHandler(ScheduleGridBotModule module) : IBotInputHandler
{
	public string InputKey => ScheduleGridBotModule.JitterInputKey;

	public Task HandleInputAsync(BotInputContext ctx, CancellationToken ct) =>
		module.HandleJitterInputAsync(ctx, ct);
}

internal sealed class TimeZoneInputHandler(ScheduleGridBotModule module) : IBotInputHandler
{
	public string InputKey => ScheduleGridBotModule.TimeZoneInputKey;

	public Task HandleInputAsync(BotInputContext ctx, CancellationToken ct) =>
		module.HandleTimeZoneInputAsync(ctx, ct);
}
