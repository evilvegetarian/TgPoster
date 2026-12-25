using System.Text;
using Shared.Services;
using Shared.Utilities;
using Telegram.Bot.Types.ReplyMarkups;
using TgPoster.Worker.Domain.UseCases.BotInbox.Ui;

namespace TgPoster.Worker.Domain.UseCases.BotInbox.Modules;

internal sealed class ScheduleQueueBotModule(
	IBotInboxStorage storage,
	TimePostingService timePostingService,
	BotUiClient ui,
	TimeProvider timeProvider
) : IBotCallbackModule
{
	private const int MaxSameContentInRow = 2;
	private static readonly TimeSpan OverdueMargin = TimeSpan.FromMinutes(2);

	public string RoutePrefix => BotNavigation.QueueRoute;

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

		switch (ctx.Data.Action)
		{
			case "open":
				await ShowQueueMenuAsync(ctx, scheduleId, noticeHtml: null, toast: null, ct);
				return;
			case "recalc":
				if (!ctx.Actor.HasSchedulePermission(scheduleId, p => p.CanEditPostTime))
				{
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для изменения времени очереди", true, ct);
					return;
				}

				await HandleRecalculateQueueAsync(ctx, scheduleId, ct);
				return;
			case "shuf":
				if (!ctx.Actor.HasSchedulePermission(scheduleId, p => p.CanEditPostTime))
				{
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для перемешивания очереди", true, ct);
					return;
				}

				await HandleShuffleQueueAsync(ctx, scheduleId, ct);
				return;
			default:
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
				return;
		}
	}

	private async Task ShowQueueMenuAsync(
		BotCallbackContext ctx,
		Guid scheduleId,
		string? noticeHtml,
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
		var stats = await storage.GetScheduleQueueStatsAsync(ctx.Bot.BotId, scheduleId, now, ct);
		var grid = await storage.GetScheduleTimeAsync(scheduleId, ct);
		var weeklySlots = grid.Values.Sum(x => x.Count);

		var sb = new StringBuilder();
		sb.Append("📋 <b>Очередь — ").Append(BotUiClient.Html(details.Name)).AppendLine("</b>");
		sb.Append("Статус канала: ").AppendLine(details.IsActive ? "🟢 Активно" : "⏸ На паузе");
		sb.AppendLine();
		sb.Append("Запланировано постов: <b>").Append(stats.PlannedCount).AppendLine("</b>");

		if (stats.NextPlannedAtUtc is { } nextAt)
		{
			sb.Append("• Ближайший: ")
				.AppendLine(BotUiClient.Html(BotScheduleTimeHelper.FormatLocalDateTime(nextAt, details.TimeZoneId)));
		}

		if (stats.LastPlannedAtUtc is { } lastAt)
		{
			sb.Append("• Последний: ")
				.AppendLine(BotUiClient.Html(BotScheduleTimeHelper.FormatLocalDateTime(lastAt, details.TimeZoneId)));
		}

		if (stats.AwaitingApprovalCount > 0)
		{
			sb.Append("• На модерации: <b>").Append(stats.AwaitingApprovalCount).AppendLine("</b>");
		}

		if (stats.ErrorCount > 0)
		{
			sb.Append("• ⚠️ С ошибкой: <b>").Append(stats.ErrorCount).AppendLine("</b>");
		}

		sb.Append("• Слотов в сетке: ").Append(weeklySlots).Append(" в неделю");

		if (!string.IsNullOrWhiteSpace(noticeHtml))
		{
			sb.AppendLine().AppendLine().Append(noticeHtml);
		}

		var defaultCategory = stats.PlannedCount > 0
			? "p"
			: stats.AwaitingApprovalCount > 0
				? "m"
				: stats.ErrorCount > 0
					? "e"
					: "p";

		List<string> postButtonSuffixes = [];
		if (stats.AwaitingApprovalCount > 0)
		{
			postButtonSuffixes.Add($"🕒{stats.AwaitingApprovalCount}");
		}

		if (stats.ErrorCount > 0)
		{
			postButtonSuffixes.Add($"⚠️{stats.ErrorCount}");
		}

		var postsButtonText = postButtonSuffixes.Count > 0
			? $"👀 Посты ({stats.PlannedCount} · {string.Join(" · ", postButtonSuffixes)})"
			: $"👀 Посты в очереди ({stats.PlannedCount})";

		var encodedId = BotCallbackCodec.EncodeGuid(scheduleId);
		List<InlineKeyboardButton[]> rows =
		[
			[InlineKeyboardButton.WithCallbackData(postsButtonText, BotNavigation.PostsList(scheduleId, defaultCategory, 0))],
			[InlineKeyboardButton.WithCallbackData("🖼 Лента с медиа", BotNavigation.PostsFeed(scheduleId, defaultCategory, 0))]
		];

		if (ctx.Actor.HasSchedulePermission(scheduleId, p => p.CanEditPostTime))
		{
			rows.Add([InlineKeyboardButton.WithCallbackData("🔄 Пересчитать время", BotCallbackCodec.Build(BotNavigation.QueueRoute, "recalc", encodedId))]);
			rows.Add([InlineKeyboardButton.WithCallbackData("🔀 Перемешать очередь", BotCallbackCodec.Build(BotNavigation.QueueRoute, "shuf", encodedId))]);
		}

		rows.Add([InlineKeyboardButton.WithCallbackData("🔄 Обновить", BotNavigation.QueueOpen(scheduleId))]);
		rows.Add(BotNavigation.NavRow("⬅️ Канал", BotNavigation.ChannelOpen(scheduleId)));
		var keyboard = new InlineKeyboardMarkup(rows);

		await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, sb.ToString(), keyboard, ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, toast, ct: ct);
	}

	private async Task HandleRecalculateQueueAsync(BotCallbackContext ctx, Guid scheduleId, CancellationToken ct)
	{
		var outcome = await storage.ExecuteInScheduleLockAsync(scheduleId, async innerCt =>
		{
			var details = await storage.GetScheduleDetailsAsync(ctx.Bot.BotId, scheduleId, innerCt);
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
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено", true, ct);
				return;
			case RecalculateStatus.NoScheduleTime:
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id,
					$"В расписании «{outcome.ScheduleName}» не настроено время публикаций", true, ct);
				return;
			case RecalculateStatus.EmptyQueue:
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id,
					$"В расписании «{outcome.ScheduleName}» нет запланированных постов", true, ct);
				return;
			case RecalculateStatus.Success:
			{
				var firstStr = BotScheduleTimeHelper.FormatLocalDateTime(
					outcome.FirstTime!.Value, outcome.TimeZoneId);
				var lastStr = BotScheduleTimeHelper.FormatLocalDateTime(
					outcome.LastTime!.Value, outcome.TimeZoneId);

				var notice = $"✅ Время очереди пересчитано (постов: {outcome.Count})\n"
				             + $"Первый слот: {BotUiClient.Html(firstStr)} · Последний: {BotUiClient.Html(lastStr)}";

				await ShowQueueMenuAsync(ctx, scheduleId, notice, "Очередь пересчитана", ct);
				return;
			}
		}
	}

	private async Task HandleShuffleQueueAsync(BotCallbackContext ctx, Guid scheduleId, CancellationToken ct)
	{
		var outcome = await storage.ExecuteInScheduleLockAsync(scheduleId, async innerCt =>
		{
			var details = await storage.GetScheduleDetailsAsync(ctx.Bot.BotId, scheduleId, innerCt);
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
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		if (outcome.Count < 2)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id,
				"Для перемешивания нужно минимум 2 запланированных поста", true, ct);
			return;
		}

		var notice = $"✅ Очередь перемешана ({outcome.Count} постов)";
		await ShowQueueMenuAsync(ctx, scheduleId, notice, "Очередь перемешана", ct);
	}

	private static ContentKind GetContentKind(BotScheduleShuffleSlot slot) => slot switch
	{
		{ HasVideo: true } => ContentKind.Video,
		{ HasPhoto: true } => ContentKind.Photo,
		_ => ContentKind.Text
	};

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
