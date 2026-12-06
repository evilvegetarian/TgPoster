using System.Text;
using Shared.Enums;
using Shared.Utilities;
using Telegram.Bot;
using Telegram.Bot.Types.ReplyMarkups;
using TgPoster.Worker.Domain.UseCases.BotInbox.Ui;

namespace TgPoster.Worker.Domain.UseCases.BotInbox.Modules;

internal sealed class ChannelBotModule(
	IBotInboxStorage storage,
	BotUiClient ui,
	TimeProvider timeProvider
) : IBotCallbackModule
{
	private const int PageSize = 8;

	public string RoutePrefix => BotNavigation.ChannelRoute;

	/// <summary>
	///     Открывает экран каналов: карточку единственного канала или список всех каналов бота
	/// </summary>
	/// <param name="botClient"></param>
	/// <param name="bot"></param>
	/// <param name="chatId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	public async Task SendChannelsEntryAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		long chatId,
		CancellationToken ct
	)
	{
		var schedules = await storage.GetAllBotSchedulesAsync(bot.BotId, ct);
		if (schedules.Count == 0)
		{
			await ui.SendHtmlAsync(
				botClient,
				chatId,
				"⚠️ У этого бота пока нет расписаний.",
				new InlineKeyboardMarkup([BotNavigation.HomeRow()]),
				ct: ct);
			return;
		}

		if (schedules.Count == 1)
		{
			var (cardText, cardMarkup) = await BuildChannelCardAsync(bot.BotId, schedules[0].Id, ct);
			if (cardText is not null)
			{
				await ui.SendHtmlAsync(botClient, chatId, cardText, cardMarkup, ct: ct);
				return;
			}
		}

		var (listText, listMarkup) = await BuildChannelsListAsync(bot.BotId, schedules, page: 0, ct);
		await ui.SendHtmlAsync(botClient, chatId, listText, listMarkup, ct: ct);
	}

	public async Task HandleCallbackAsync(BotCallbackContext ctx, CancellationToken ct)
	{
		switch (ctx.Data.Action)
		{
			case "list":
			{
				var page = ctx.Data.TryGetIntArg(0, out var p) ? p : 0;
				var schedules = await storage.GetAllBotSchedulesAsync(ctx.Bot.BotId, ct);
				if (schedules.Count == 0)
				{
					await ui.EditHtmlAsync(
						ctx.BotClient,
						ctx.ChatId,
						ctx.MessageId,
						"⚠️ У этого бота пока нет расписаний.",
						new InlineKeyboardMarkup([BotNavigation.HomeRow()]),
						ct);
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
					return;
				}

				if (schedules.Count == 1)
				{
					var (cardText, cardMarkup) = await BuildChannelCardAsync(ctx.Bot.BotId, schedules[0].Id, ct);
					if (cardText is not null)
					{
						await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, cardText, cardMarkup, ct);
						await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
						return;
					}
				}

				var (text, markup) = await BuildChannelsListAsync(ctx.Bot.BotId, schedules, page, ct);
				await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, markup, ct);
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
				return;
			}
			case "open" when ctx.Data.TryGetGuidArg(0, out var scheduleId):
			{
				await RenderChannelCardAsync(ctx, scheduleId, toast: null, ct);
				return;
			}
			case "inbox" when ctx.Data.TryGetGuidArg(0, out var scheduleId):
			{
				await HandleToggleInboxTargetAsync(ctx, scheduleId, ct);
				return;
			}
			case "pause" when ctx.Data.TryGetGuidArg(0, out var scheduleId):
			{
				await HandleSetActiveAsync(ctx, scheduleId, isActive: false, ct);
				return;
			}
			case "resume" when ctx.Data.TryGetGuidArg(0, out var scheduleId):
			{
				await HandleSetActiveAsync(ctx, scheduleId, isActive: true, ct);
				return;
			}
			default:
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
				return;
		}
	}

	private async Task HandleToggleInboxTargetAsync(BotCallbackContext ctx, Guid scheduleId, CancellationToken ct)
	{
		var details = await storage.GetScheduleDetailsAsync(ctx.Bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		var settings = await storage.GetSettingsAsync(ctx.Bot.BotId, ct);
		if (settings.ActiveScheduleId == scheduleId)
		{
			await storage.SaveSettingsAsync(ctx.Bot.BotId, settings with { ActiveScheduleId = null }, ct);
			await RenderChannelCardAsync(ctx, scheduleId, "Автоприём в этот канал выключен", ct);
			return;
		}

		if (!details.IsActive)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Сначала включите канал", true, ct);
			return;
		}

		await storage.SaveSettingsAsync(ctx.Bot.BotId, settings with { ActiveScheduleId = scheduleId }, ct);
		await RenderChannelCardAsync(ctx, scheduleId, $"Посты принимаются в «{details.Name}»", ct);
	}

	private async Task HandleSetActiveAsync(
		BotCallbackContext ctx,
		Guid scheduleId,
		bool isActive,
		CancellationToken ct
	)
	{
		var updated = await storage.SetScheduleActiveAsync(ctx.Bot.BotId, scheduleId, isActive, ct);
		if (updated is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		var toast = isActive ? "Канал включён" : "Канал поставлен на паузу";
		if (!isActive)
		{
			var settings = await storage.GetSettingsAsync(ctx.Bot.BotId, ct);
			if (settings.ActiveScheduleId == scheduleId)
			{
				await storage.SaveSettingsAsync(ctx.Bot.BotId, settings with { ActiveScheduleId = null }, ct);
				toast = "Канал на паузе (автоприём сброшен)";
			}
		}

		await RenderChannelCardAsync(ctx, scheduleId, toast, ct);
	}

	private async Task RenderChannelCardAsync(
		BotCallbackContext ctx,
		Guid scheduleId,
		string? toast,
		CancellationToken ct
	)
	{
		var (text, markup) = await BuildChannelCardAsync(ctx.Bot.BotId, scheduleId, ct);
		if (text is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, markup, ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, toast, ct: ct);
	}

	private async Task<(string Text, InlineKeyboardMarkup Markup)> BuildChannelsListAsync(
		Guid botId,
		IReadOnlyList<BotScheduleDetails> schedules,
		int page,
		CancellationToken ct
	)
	{
		var now = timeProvider.GetUtcNow();
		var settings = await storage.GetSettingsAsync(botId, ct);
		var stats = await storage.GetBotQueueStatsAsync(botId, now, ct);

		var rows = BotNavigation.BuildPagedRows(
			schedules,
			page,
			PageSize,
			sch =>
			{
				var st = stats.GetValueOrDefault(sch.Id, BotScheduleQueueStats.Empty(sch.Id));
				var statusIcon = sch.IsActive ? "🟢" : "⏸";
				var inboxIcon = settings.ActiveScheduleId == sch.Id && sch.IsActive ? " 📥" : string.Empty;
				var label = $"{statusIcon}{inboxIcon} {sch.Name} ({st.PlannedCount})";
				return [InlineKeyboardButton.WithCallbackData(label, BotNavigation.ChannelOpen(sch.Id))];
			},
			BotNavigation.ChannelsList);

		rows.Add(BotNavigation.HomeRow());

		var text = "📢 <b>Каналы и расписания</b>\nВыберите канал для настройки сетки, очереди или подписи:";
		return (text, new InlineKeyboardMarkup(rows));
	}

	private async Task<(string? Text, InlineKeyboardMarkup? Markup)> BuildChannelCardAsync(
		Guid botId,
		Guid scheduleId,
		CancellationToken ct
	)
	{
		var details = await storage.GetScheduleDetailsAsync(botId, scheduleId, ct);
		if (details is null)
		{
			return (null, null);
		}

		var now = timeProvider.GetUtcNow();
		var allSchedules = await storage.GetAllBotSchedulesAsync(botId, ct);
		var settings = await storage.GetSettingsAsync(botId, ct);
		var stats = await storage.GetScheduleQueueStatsAsync(botId, scheduleId, now, ct);

		var isInboxTarget = details.IsActive && settings.ActiveScheduleId == scheduleId;
		var statusLabel = details.IsActive ? "🟢 Активно" : "⏸ На паузе";
		var inboxLabel = isInboxTarget ? "📥 автоприём сюда" : "не выбран";
		var tzLabel = BotScheduleTimeHelper.FormatTimeZoneLabel(details.TimeZoneId, now);
		var jitterLabel = BotScheduleTimeHelper.FormatTimeJitter(details.TimeJitterMinutes);
		var signatureLabel = details.SignatureEnabled && !string.IsNullOrWhiteSpace(details.SignatureFooter)
			? "вкл"
			: string.IsNullOrWhiteSpace(details.SignatureFooter) ? "не задана" : "выкл";
		var reactionLabel = FormatReactionSummary(details.ReactionMode, details.ReactionEmojis);

		var sb = new StringBuilder();
		sb.Append("📢 <b>")
			.Append(BotUiClient.Html(details.Name))
			.Append("</b> (<code>")
			.Append(BotUiClient.Html(details.ChannelName))
			.AppendLine("</code>)");
		sb.Append("Статус: ").Append(statusLabel).Append(" · Приём: ").AppendLine(inboxLabel);
		sb.AppendLine();

		sb.Append("<b>Очередь:</b> ").Append(stats.PlannedCount).AppendLine(" постов");
		if (stats.NextPlannedAtUtc is { } nextAt)
		{
			sb.Append("• Ближайший: ")
				.AppendLine(BotUiClient.Html(BotScheduleTimeHelper.FormatLocalDateTime(nextAt, details.TimeZoneId)));
		}

		if (stats.LastPlannedAtUtc is { } lastAt)
		{
			sb.Append("• Хватит до: ")
				.AppendLine(BotUiClient.Html(BotScheduleTimeHelper.FormatLocalDateTime(lastAt, details.TimeZoneId)));
		}

		if (stats.ErrorCount > 0 || stats.AwaitingApprovalCount > 0)
		{
			List<string> warnings = [];
			if (stats.ErrorCount > 0)
			{
				warnings.Add($"⚠️ {stats.ErrorCount} с ошибкой");
			}

			if (stats.AwaitingApprovalCount > 0)
			{
				warnings.Add($"🕒 {stats.AwaitingApprovalCount} на модерации");
			}

			sb.Append("• ").AppendLine(string.Join(" · ", warnings));
		}

		sb.AppendLine();
		sb.Append("<b>Параметры:</b> ")
			.Append(BotUiClient.Html(tzLabel))
			.Append(" · Сдвиг: ")
			.Append(BotUiClient.Html(jitterLabel))
			.Append(" · Подпись: ")
			.Append(signatureLabel)
			.Append(" · Реакция: ")
			.Append(BotUiClient.Html(reactionLabel));

		var encodedId = BotCallbackCodec.EncodeGuid(scheduleId);
		List<InlineKeyboardButton[]> rows = [];

		if (details.IsActive)
		{
			var inboxButtonText = isInboxTarget ? "✅ Приём сюда" : "📥 Принимать сюда";
			rows.Add([
				InlineKeyboardButton.WithCallbackData(
					inboxButtonText,
					BotCallbackCodec.Build(BotNavigation.ChannelRoute, "inbox", encodedId)),
				InlineKeyboardButton.WithCallbackData(
					"⏸ Пауза",
					BotCallbackCodec.Build(BotNavigation.ChannelRoute, "pause", encodedId))
			]);
		}
		else
		{
			rows.Add([
				InlineKeyboardButton.WithCallbackData(
					"▶️ Включить канал",
					BotCallbackCodec.Build(BotNavigation.ChannelRoute, "resume", encodedId))
			]);
		}

		rows.Add([
			InlineKeyboardButton.WithCallbackData("🕒 Сетка и время", BotNavigation.GridOpen(scheduleId)),
			InlineKeyboardButton.WithCallbackData($"📋 Очередь ({stats.PlannedCount})", BotNavigation.QueueOpen(scheduleId))
		]);

		rows.Add([
			InlineKeyboardButton.WithCallbackData("✍️ Подпись", BotNavigation.SignatureOpen(scheduleId)),
			InlineKeyboardButton.WithCallbackData("👍 Реакция", BotNavigation.ReactionsOpen(scheduleId))
		]);

		rows.Add([
			InlineKeyboardButton.WithCallbackData("🔄 Обновить", BotNavigation.ChannelOpen(scheduleId))
		]);

		rows.Add(allSchedules.Count > 1
			? BotNavigation.NavRow("⬅️ Каналы", BotNavigation.ChannelsList())
			: BotNavigation.HomeRow());

		return (sb.ToString(), new InlineKeyboardMarkup(rows));
	}

	private static string FormatReactionSummary(ScheduleReactionMode mode, IReadOnlyList<string>? emojis)
	{
		return mode switch
		{
			ScheduleReactionMode.Off => "выкл",
			ScheduleReactionMode.Random => "случайная",
			ScheduleReactionMode.Selected => emojis is not { Count: > 0 }
				? "не выбраны"
				: emojis.Count <= 5
					? string.Join(' ', emojis.Select(TelegramReactionCatalog.FormatForDisplay))
					: $"{string.Join(' ', emojis.Take(5).Select(TelegramReactionCatalog.FormatForDisplay))} +{emojis.Count - 5}",
			_ => "выкл"
		};
	}
}
