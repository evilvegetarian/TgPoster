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
		BotActor actor,
		long chatId,
		CancellationToken ct
	)
	{
		var (text, markup) = await BuildScreenAsync(bot, actor, ct);
		await ui.SendHtmlAsync(botClient, chatId, text, markup, ct: ct);
	}

	public async Task HandleCallbackAsync(BotCallbackContext ctx, CancellationToken ct)
	{
		switch (ctx.Data.Action)
		{
			case "open":
			{
				var (text, markup) = await BuildScreenAsync(ctx.Bot, ctx.Actor, ct);
				await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, markup, ct);
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
				return;
			}
			case "refresh":
			{
				var (text, markup) = await BuildScreenAsync(ctx.Bot, ctx.Actor, ct);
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
		BotActor actor,
		CancellationToken ct
	)
	{
		var now = timeProvider.GetUtcNow();
		var allSchedules = await storage.GetAllBotSchedulesAsync(bot.BotId, ct);
		var schedules = allSchedules.Where(s => actor.CanViewSchedule(s.Id)).ToList();
		var campaigns = actor.CanViewRepostPool
			? await storage.GetBotRepostCampaignsAsync(bot.BotId, ct)
			: [];
		var settings = actor.HasAnyAddPostPermission
			? await storage.GetSettingsAsync(bot.BotId, actor.ChatId, ct)
			: BotInboxSettingsDto.Default;
		var stats = await storage.GetBotQueueStatsAsync(bot.BotId, now, ct);
		var membersCount = actor.IsOwner
			? await storage.GetBotMembersCountAsync(bot.BotId, ct)
			: 0;

		var activeTarget = settings.ActiveScheduleId is { } activeId
			? schedules.FirstOrDefault(s =>
				s.Id == activeId
				&& s.IsActive
				&& actor.HasSchedulePermission(s.Id, p => p.CanAddPosts))
			: null;
		var activePool = actor.CanContributeRepostPool && settings.ActiveRepostSettingsId is { } poolId
			? campaigns.FirstOrDefault(c => c.Id == poolId)
			: null;

		var sb = new StringBuilder();
		sb.Append("🏠 <b>").Append(BotUiClient.Html(bot.Name)).AppendLine("</b>");
		sb.AppendLine();

		if (actor.HasAnyAddPostPermission)
		{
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
		}

		if (schedules.Count == 0)
		{
			sb.AppendLine(actor.IsOwner
				? "⚠️ У бота пока нет расписаний."
				: "⚠️ Вам пока не выдан доступ ни к одному каналу.");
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
			var visibleIds = schedules.Select(s => s.Id).ToHashSet();
			var visibleStats = stats.Where(kv => visibleIds.Contains(kv.Key)).Select(kv => kv.Value).ToList();
			var totalPlanned = visibleStats.Sum(x => x.PlannedCount);
			var totalErrors = visibleStats.Sum(x => x.ErrorCount);
			var totalApproval = visibleStats.Sum(x => x.AwaitingApprovalCount);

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
		sb.Append(actor.HasAnyAddPostPermission
			? "<i>Перешлите сюда пост или альбом — бот добавит его в очередь.</i>"
			: "<i>Доступен просмотр назначенных вам каналов.</i>");

		List<InlineKeyboardButton[]> rows = [];
		List<InlineKeyboardButton> topRow = [];
		if (actor.HasAnyScheduleView)
		{
			topRow.Add(InlineKeyboardButton.WithCallbackData($"📢 Каналы ({schedules.Count})", BotNavigation.ChannelsList()));
		}

		if (actor.CanViewRepostPool)
		{
			topRow.Add(InlineKeyboardButton.WithCallbackData($"📣 Посев ({campaigns.Count})", BotNavigation.RepostPoolList()));
		}

		if (topRow.Count > 0)
		{
			rows.Add([.. topRow]);
		}

		List<InlineKeyboardButton> secondRow = [];
		if (actor.HasAnyAddPostPermission)
		{
			secondRow.Add(InlineKeyboardButton.WithCallbackData("📥 Приём", BotNavigation.InboxOpen));
		}

		if (actor.IsOwner)
		{
			secondRow.Add(InlineKeyboardButton.WithCallbackData($"👥 Участники ({membersCount})", BotNavigation.MembersList()));
		}

		if (secondRow.Count > 0)
		{
			rows.Add([.. secondRow]);
		}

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
