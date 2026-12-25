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
		BotActor actor,
		long chatId,
		CancellationToken ct
	)
	{
		var allSchedules = await storage.GetAllBotSchedulesAsync(bot.BotId, ct);
		var schedules = allSchedules.Where(s => actor.CanViewSchedule(s.Id)).ToList();
		if (schedules.Count == 0)
		{
			await ui.SendHtmlAsync(
				botClient,
				chatId,
				actor.IsOwner
					? "⚠️ У этого бота пока нет расписаний."
					: "⚠️ Вам не выдан доступ ни к одному каналу.",
				new InlineKeyboardMarkup([BotNavigation.HomeRow()]),
				ct: ct);
			return;
		}

		if (schedules.Count == 1)
		{
			var (cardText, cardMarkup) = await BuildChannelCardAsync(bot.BotId, actor, schedules[0].Id, ct);
			if (cardText is not null)
			{
				await ui.SendHtmlAsync(botClient, chatId, cardText, cardMarkup, ct: ct);
				return;
			}
		}

		var (listText, listMarkup) = await BuildChannelsListAsync(bot.BotId, actor, schedules, page: 0, ct);
		await ui.SendHtmlAsync(botClient, chatId, listText, listMarkup, ct: ct);
	}

	public async Task HandleCallbackAsync(BotCallbackContext ctx, CancellationToken ct)
	{
		switch (ctx.Data.Action)
		{
			case "list":
			{
				var page = ctx.Data.TryGetIntArg(0, out var p) ? p : 0;
				var allSchedules = await storage.GetAllBotSchedulesAsync(ctx.Bot.BotId, ct);
				var schedules = allSchedules.Where(s => ctx.Actor.CanViewSchedule(s.Id)).ToList();
				if (schedules.Count == 0)
				{
					await ui.EditHtmlAsync(
						ctx.BotClient,
						ctx.ChatId,
						ctx.MessageId,
						ctx.Actor.IsOwner
							? "⚠️ У этого бота пока нет расписаний."
							: "⚠️ Вам не выдан доступ ни к одному каналу.",
						new InlineKeyboardMarkup([BotNavigation.HomeRow()]),
						ct);
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
					return;
				}

				if (schedules.Count == 1)
				{
					var (cardText, cardMarkup) = await BuildChannelCardAsync(ctx.Bot.BotId, ctx.Actor, schedules[0].Id, ct);
					if (cardText is not null)
					{
						await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, cardText, cardMarkup, ct);
						await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
						return;
					}
				}

				var (text, markup) = await BuildChannelsListAsync(ctx.Bot.BotId, ctx.Actor, schedules, page, ct);
				await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, markup, ct);
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
				return;
			}
			case "open" when ctx.Data.TryGetGuidArg(0, out var scheduleId):
			{
				if (!ctx.Actor.CanViewSchedule(scheduleId))
				{
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Нет доступа к этому каналу", true, ct);
					return;
				}

				await RenderChannelCardAsync(ctx, scheduleId, toast: null, ct);
				return;
			}
			case "inbox" when ctx.Data.TryGetGuidArg(0, out var scheduleId):
			{
				if (!ctx.Actor.HasSchedulePermission(scheduleId, p => p.CanAddPosts))
				{
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для добавления постов", true, ct);
					return;
				}

				await HandleToggleInboxTargetAsync(ctx, scheduleId, ct);
				return;
			}
			case "pause" when ctx.Data.TryGetGuidArg(0, out var scheduleId):
			{
				if (!ctx.Actor.HasSchedulePermission(scheduleId, p => p.CanManageChannelSettings))
				{
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для управления каналом", true, ct);
					return;
				}

				await HandleSetActiveAsync(ctx, scheduleId, isActive: false, ct);
				return;
			}
			case "resume" when ctx.Data.TryGetGuidArg(0, out var scheduleId):
			{
				if (!ctx.Actor.HasSchedulePermission(scheduleId, p => p.CanManageChannelSettings))
				{
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для управления каналом", true, ct);
					return;
				}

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

		var settings = await storage.GetSettingsAsync(ctx.Bot.BotId, ctx.ChatId, ct);
		if (settings.ActiveScheduleId == scheduleId)
		{
			await storage.SaveSettingsAsync(ctx.Bot.BotId, ctx.ChatId, settings with { ActiveScheduleId = null }, ct);
			await RenderChannelCardAsync(ctx, scheduleId, "Автоприём в этот канал выключен", ct);
			return;
		}

		if (!details.IsActive)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Сначала включите канал", true, ct);
			return;
		}

		await storage.SaveSettingsAsync(
			ctx.Bot.BotId,
			ctx.ChatId,
			settings with { ActiveScheduleId = scheduleId, ActiveRepostSettingsId = null },
			ct);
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
			var settings = await storage.GetSettingsAsync(ctx.Bot.BotId, ctx.ChatId, ct);
			if (settings.ActiveScheduleId == scheduleId)
			{
				await storage.SaveSettingsAsync(ctx.Bot.BotId, ctx.ChatId, settings with { ActiveScheduleId = null }, ct);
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
		var (text, markup) = await BuildChannelCardAsync(ctx.Bot.BotId, ctx.Actor, scheduleId, ct);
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
		BotActor actor,
		IReadOnlyList<BotScheduleDetails> schedules,
		int page,
		CancellationToken ct
	)
	{
		var now = timeProvider.GetUtcNow();
		var settings = actor.HasAnyAddPostPermission
			? await storage.GetSettingsAsync(botId, actor.ChatId, ct)
			: BotInboxSettingsDto.Default;
		var stats = await storage.GetBotQueueStatsAsync(botId, now, ct);

		var rows = BotNavigation.BuildPagedRows(
			schedules,
			page,
			PageSize,
			sch =>
			{
				var st = stats.GetValueOrDefault(sch.Id, BotScheduleQueueStats.Empty(sch.Id));
				var statusIcon = sch.IsActive ? "🟢" : "⏸";
				var inboxIcon = settings.ActiveScheduleId == sch.Id
				                && sch.IsActive
				                && actor.HasSchedulePermission(sch.Id, p => p.CanAddPosts)
					? " 📥"
					: string.Empty;
				var label = $"{statusIcon}{inboxIcon} {sch.Name} ({st.PlannedCount})";
				return [InlineKeyboardButton.WithCallbackData(label, BotNavigation.ChannelOpen(sch.Id))];
			},
			BotNavigation.ChannelsList);

		rows.Add(BotNavigation.HomeRow());

		var text = "📢 <b>Каналы и расписания</b>\nВыберите канал для просмотра или настройки:";
		return (text, new InlineKeyboardMarkup(rows));
	}

	private async Task<(string? Text, InlineKeyboardMarkup? Markup)> BuildChannelCardAsync(
		Guid botId,
		BotActor actor,
		Guid scheduleId,
		CancellationToken ct
	)
	{
		var perms = actor.GetSchedulePermissions(scheduleId);
		if (perms is null)
		{
			return (null, null);
		}

		var details = await storage.GetScheduleDetailsAsync(botId, scheduleId, ct);
		if (details is null)
		{
			return (null, null);
		}

		var now = timeProvider.GetUtcNow();
		var visibleSchedulesCount = (await storage.GetAllBotSchedulesAsync(botId, ct))
			.Count(s => actor.CanViewSchedule(s.Id));
		var settings = perms.CanAddPosts
			? await storage.GetSettingsAsync(botId, actor.ChatId, ct)
			: BotInboxSettingsDto.Default;
		var stats = await storage.GetScheduleQueueStatsAsync(botId, scheduleId, now, ct);

		var isInboxTarget = perms.CanAddPosts && details.IsActive && settings.ActiveScheduleId == scheduleId;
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
		sb.Append("Статус: ").Append(statusLabel);
		if (perms.CanAddPosts)
		{
			sb.Append(" · Приём: ").Append(inboxLabel);
			if (perms.RequireModeration)
			{
				sb.Append(" (на модерацию)");
			}
		}
		sb.AppendLine();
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
			List<InlineKeyboardButton> statusRow = [];
			if (perms.CanAddPosts)
			{
				var inboxButtonText = isInboxTarget ? "✅ Приём сюда" : "📥 Принимать сюда";
				statusRow.Add(InlineKeyboardButton.WithCallbackData(
					inboxButtonText,
					BotCallbackCodec.Build(BotNavigation.ChannelRoute, "inbox", encodedId)));
			}

			if (perms.CanManageChannelSettings)
			{
				statusRow.Add(InlineKeyboardButton.WithCallbackData(
					"⏸ Пауза",
					BotCallbackCodec.Build(BotNavigation.ChannelRoute, "pause", encodedId)));
			}

			if (statusRow.Count > 0)
			{
				rows.Add([.. statusRow]);
			}
		}
		else if (perms.CanManageChannelSettings)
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

		rows.Add(visibleSchedulesCount > 1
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
