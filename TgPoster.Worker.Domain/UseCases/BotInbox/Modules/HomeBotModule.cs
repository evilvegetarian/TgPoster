using System.Globalization;
using System.Text;
using Shared.Utilities;
using Telegram.Bot;
using Telegram.Bot.Types.ReplyMarkups;
using TgPoster.Worker.Domain.UseCases.BotInbox.Ui;

namespace TgPoster.Worker.Domain.UseCases.BotInbox.Modules;

internal sealed class HomeBotModule(
	IBotInboxStorage storage,
	BotUiClient ui,
	TimeProvider timeProvider
) : IBotCallbackModule
{
	private const int MaxChannelsInSummary = 5;

	public string RoutePrefix => BotNavigation.HomeRoute;

	/// <summary>
	///     Отправляет новое сообщение с главным пультом управления ботом
	/// </summary>
	/// <param name="botClient"></param>
	/// <param name="bot"></param>
	/// <param name="chatId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	public async Task SendHomeAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		long chatId,
		CancellationToken ct
	)
	{
		var (text, markup) = await BuildScreenAsync(bot, ct);
		await ui.SendHtmlAsync(botClient, chatId, text, markup, ct: ct);
	}

	public async Task HandleCallbackAsync(BotCallbackContext ctx, CancellationToken ct)
	{
		switch (ctx.Data.Action)
		{
			case "open":
			{
				var (text, markup) = await BuildScreenAsync(ctx.Bot, ct);
				await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, markup, ct);
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
				return;
			}
			case "refresh":
			{
				var (text, markup) = await BuildScreenAsync(ctx.Bot, ct);
				await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, markup, ct);
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Обновлено", ct: ct);
				return;
			}
			default:
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
				return;
		}
	}

	private async Task<(string Text, InlineKeyboardMarkup Markup)> BuildScreenAsync(
		BotPollingTarget bot,
		CancellationToken ct
	)
	{
		var now = timeProvider.GetUtcNow();
		var schedules = await storage.GetAllBotSchedulesAsync(bot.BotId, ct);
		var campaigns = await storage.GetBotRepostCampaignsAsync(bot.BotId, ct);
		var settings = await storage.GetSettingsAsync(bot.BotId, ct);
		var stats = await storage.GetBotQueueStatsAsync(bot.BotId, now, ct);

		var activeTarget = settings.ActiveScheduleId is { } activeId
			? schedules.FirstOrDefault(s => s.Id == activeId && s.IsActive)
			: null;
		var activePool = settings.ActiveRepostSettingsId is { } poolId
			? campaigns.FirstOrDefault(c => c.Id == poolId)
			: null;

		var sb = new StringBuilder();
		sb.Append("🏠 <b>").Append(BotUiClient.Html(bot.Name)).AppendLine("</b>");
		sb.AppendLine();

		if (activePool is not null)
		{
			sb.Append("📥 Приём постов: 📣 пул <b>")
				.Append(BotUiClient.Html(activePool.Name))
				.AppendLine("</b>");
		}
		else if (activeTarget is not null)
		{
			sb.Append("📥 Приём постов: <b>")
				.Append(BotUiClient.Html(activeTarget.Name))
				.Append("</b> (<code>")
				.Append(BotUiClient.Html(activeTarget.ChannelName))
				.AppendLine("</code>)");
		}
		else
		{
			sb.AppendLine("📥 Приём постов: <i>спрашивать для каждого поста</i>");
		}

		var filtersSummary = InboxBotModule.BuildFiltersList(settings);
		sb.Append("🧹 Фильтры: ")
			.AppendLine(filtersSummary is not null ? BotUiClient.Html(filtersSummary) : "выкл");
		sb.AppendLine();

		if (schedules.Count == 0)
		{
			sb.AppendLine("⚠️ У бота пока нет расписаний.");
		}
		else if (schedules.Count <= MaxChannelsInSummary)
		{
			sb.AppendLine("<b>Каналы и очередь:</b>");
			foreach (var sch in schedules)
			{
				var schStats = stats.GetValueOrDefault(sch.Id, BotScheduleQueueStats.Empty(sch.Id));
				var statusIcon = sch.IsActive ? "🟢" : "⏸";
				sb.Append(statusIcon)
					.Append(" <b>")
					.Append(BotUiClient.Html(sch.Name))
					.Append("</b> — ")
					.Append(schStats.PlannedCount)
					.Append(" в очереди");

				if (schStats.LastPlannedAtUtc is { } lastAt)
				{
					var localLast = TimeZoneInfo.ConvertTime(lastAt, TimeZoneCatalog.ResolveOrUtc(sch.TimeZoneId));
					sb.Append(" (до ").Append(localLast.ToString("dd.MM", CultureInfo.InvariantCulture)).Append(')');
				}

				if (schStats.ErrorCount > 0)
				{
					sb.Append(" · ⚠️ ").Append(schStats.ErrorCount).Append(" ош.");
				}

				if (schStats.AwaitingApprovalCount > 0)
				{
					sb.Append(" · 🕒 ").Append(schStats.AwaitingApprovalCount).Append(" мод.");
				}

				sb.AppendLine();
			}
		}
		else
		{
			var activeCount = schedules.Count(s => s.IsActive);
			var pausedCount = schedules.Count - activeCount;
			var totalPlanned = stats.Values.Sum(x => x.PlannedCount);
			var totalErrors = stats.Values.Sum(x => x.ErrorCount);
			var totalApproval = stats.Values.Sum(x => x.AwaitingApprovalCount);

			sb.Append("<b>Каналов:</b> ")
				.Append(schedules.Count)
				.Append(" (активных: ")
				.Append(activeCount)
				.Append(", на паузе: ")
				.Append(pausedCount)
				.Append(") · В очереди: ")
				.Append(totalPlanned);

			if (totalErrors > 0)
			{
				sb.Append(" · ⚠️ Ошибок: ").Append(totalErrors);
			}

			if (totalApproval > 0)
			{
				sb.Append(" · 🕒 На модерации: ").Append(totalApproval);
			}

			sb.AppendLine();
		}

		sb.AppendLine();
		sb.Append("<i>Перешлите сюда пост или альбом — бот добавит его в очередь.</i>");

		List<InlineKeyboardButton[]> rows =
		[
			[
				InlineKeyboardButton.WithCallbackData($"📢 Каналы ({schedules.Count})", BotNavigation.ChannelsList()),
				InlineKeyboardButton.WithCallbackData($"📣 Посев ({campaigns.Count})", BotNavigation.RepostPoolList())
			],
			[
				InlineKeyboardButton.WithCallbackData("📥 Приём", BotNavigation.InboxOpen)
			]
		];

		if (activeTarget is not null)
		{
			rows.Add([
				InlineKeyboardButton.WithCallbackData(
					$"⚡ {activeTarget.Name}",
					BotNavigation.ChannelOpen(activeTarget.Id))
			]);
		}

		rows.Add([InlineKeyboardButton.WithCallbackData("🔄 Обновить", BotNavigation.HomeRefresh)]);

		return (sb.ToString(), new InlineKeyboardMarkup(rows));
	}
}
