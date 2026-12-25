using System.Text;
using MassTransit;
using Microsoft.Extensions.Logging;
using Shared.Services;
using Shared.Telegram;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.ReplyMarkups;
using TgPoster.Worker.Domain.UseCases.BotInbox.Ui;

namespace TgPoster.Worker.Domain.UseCases.BotInbox.Modules;

internal sealed class InboxBotModule(
	IBotInboxStorage storage,
	TimePostingService timePostingService,
	PendingBotPostStore pendingStore,
	BotUiClient ui,
	TimeProvider timeProvider,
	IPublishEndpoint publishEndpoint,
	RepostPoolBotModule repostPoolModule,
	ILogger<InboxBotModule> logger
) : IBotCallbackModule
{
	private const int PageSize = 8;
	private static readonly TimeSpan OverdueMargin = TimeSpan.FromMinutes(2);

	public string RoutePrefix => BotNavigation.InboxRoute;

	/// <summary>
	///     Отправляет экран раздела приёма постов и фильтров
	/// </summary>
	/// <param name="botClient"></param>
	/// <param name="bot"></param>
	/// <param name="chatId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	public async Task SendInboxAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		BotActor actor,
		long chatId,
		CancellationToken ct
	)
	{
		if (!actor.HasAnyAddPostPermission)
		{
			await ui.SendHtmlAsync(
				botClient,
				chatId,
				"⛔️ У вас нет прав на добавление постов.",
				new InlineKeyboardMarkup([BotNavigation.HomeRow()]),
				ct: ct);
			return;
		}

		var (text, markup) = await BuildInboxScreenAsync(bot.BotId, actor, ct);
		await ui.SendHtmlAsync(botClient, chatId, text, markup, ct: ct);
	}

	/// <summary>
	/// Отправляет экран выбора канала для автоматического приёма постов
	/// </summary>
	public async Task SendTargetSelectAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		BotActor actor,
		long chatId,
		CancellationToken ct
	)
	{
		if (!actor.HasAnyAddPostPermission)
		{
			await ui.SendHtmlAsync(
				botClient,
				chatId,
				"⛔️ У вас нет прав на добавление постов.",
				new InlineKeyboardMarkup([BotNavigation.HomeRow()]),
				ct: ct);
			return;
		}

		var (text, markup) = await BuildTargetSelectScreenAsync(bot.BotId, actor, page: 0, ct);
		await ui.SendHtmlAsync(botClient, chatId, text, markup, ct: ct);
	}

	/// <summary>
	/// Отправляет экран настройки фильтров обработки входящих постов
	/// </summary>
	public async Task SendFiltersAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		BotActor actor,
		long chatId,
		CancellationToken ct
	)
	{
		if (!actor.HasAnyAddPostPermission)
		{
			await ui.SendHtmlAsync(
				botClient,
				chatId,
				"⛔️ У вас нет прав на добавление постов.",
				new InlineKeyboardMarkup([BotNavigation.HomeRow()]),
				ct: ct);
			return;
		}

		var settings = await storage.GetSettingsAsync(bot.BotId, chatId, ct);
		await ui.SendHtmlAsync(botClient, chatId, BuildFiltersText(settings), BuildFiltersKeyboard(settings), ct: ct);
	}

	/// <summary>
	/// Обрабатывает входящий пост или медиа-альбом от владельца или участника бота
	/// </summary>
	public async Task HandlePostGroupAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		BotActor actor,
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

		if (!actor.HasAnyAddPostPermission)
		{
			await ui.SendHtmlAsync(
				botClient,
				firstMessage.Chat.Id,
				"⛔️ У вас нет прав на добавление постов.",
				replyToMessageId: firstMessage.MessageId,
				ct: ct);
			return;
		}

		var (rawText, entities) = ExtractTextAndEntities(ordered);
		var media = ExtractMedia(ordered);

		if (string.IsNullOrWhiteSpace(rawText) && media.Count == 0)
		{
			await ui.SendHtmlAsync(
				botClient,
				firstMessage.Chat.Id,
				"⚠️ Поддерживаются текст, фото, видео и альбомы.",
				replyToMessageId: firstMessage.MessageId,
				ct: ct);
			return;
		}

		var schedules = (await storage.GetActiveSchedulesAsync(bot.BotId, ct))
			.Where(s => actor.HasSchedulePermission(s.Id, p => p.CanAddPosts))
			.ToList();
		var campaigns = actor.CanContributeRepostPool
			? await storage.GetBotRepostCampaignsAsync(bot.BotId, ct)
			: [];
		if (schedules.Count == 0 && campaigns.Count == 0)
		{
			await ui.SendHtmlAsync(
				botClient,
				firstMessage.Chat.Id,
				actor.IsOwner
					? "⚠️ У этого бота нет активных расписаний и кампаний посева."
					: "⚠️ Нет доступных активных каналов для добавления постов.",
				replyToMessageId: firstMessage.MessageId,
				ct: ct);
			return;
		}

		var settings = await storage.GetSettingsAsync(bot.BotId, actor.ChatId, ct);

		if (settings.ActiveRepostSettingsId is { } activeRepostId)
		{
			var activeCampaign = campaigns.FirstOrDefault(c => c.Id == activeRepostId);
			if (activeCampaign is not null)
			{
				var outcome = await repostPoolModule.SaveToPoolAsync(
					botClient,
					bot.BotId,
					activeCampaign.Id,
					rawText,
					entities,
					media,
					settings,
					ct);

				var (replyText, replyMarkup) = RepostPoolBotModule.FormatSaveResult(outcome, activeCampaign.Id);
				await ui.SendHtmlAsync(
					botClient,
					firstMessage.Chat.Id,
					replyText,
					replyMarkup,
					firstMessage.MessageId,
					ct);
				return;
			}

			settings = await storage.SaveSettingsAsync(
				bot.BotId,
				actor.ChatId,
				settings with { ActiveRepostSettingsId = null },
				ct);
		}

		if (settings.ActiveScheduleId is { } activeScheduleId)
		{
			var activeSchedule = schedules.FirstOrDefault(s => s.Id == activeScheduleId);
			if (activeSchedule is not null)
			{
				var perms = actor.GetSchedulePermissions(activeSchedule.Id)!;
				var result = await SavePostToScheduleAsync(
					bot.BotId,
					activeSchedule.Id,
					rawText,
					entities,
					media,
					settings,
					ct,
					isVerified: !perms.RequireModeration);

				var (replyText, replyMarkup) = FormatSaveResultMessage(result, settings, perms);
				await ui.SendHtmlAsync(
					botClient,
					firstMessage.Chat.Id,
					replyText,
					replyMarkup,
					firstMessage.MessageId,
					ct);
				return;
			}

			// Выбранное ранее расписание удалено, на паузе или право отозвано — сбрасываем и спрашиваем заново
			settings = await storage.SaveSettingsAsync(
				bot.BotId,
				actor.ChatId,
				settings with { ActiveScheduleId = null },
				ct);
		}

		var pending = pendingStore.Add(
			bot.BotId,
			firstMessage.Chat.Id,
			firstMessage.MessageId,
			rawText,
			entities,
			media);

		var promptText = BuildChooseSchedulePrompt(settings);
		var keyboard = BuildPendingScheduleKeyboard(pending.Id, schedules, campaigns);

		await ui.SendHtmlAsync(
			botClient,
			firstMessage.Chat.Id,
			promptText,
			keyboard,
			firstMessage.MessageId,
			ct);
	}

	/// <summary>
	/// Сохраняет пост в ближайший свободный слот расписания с учётом фильтров обработки
	/// </summary>
	public async Task<SavePostResult> SavePostToScheduleAsync(
		Guid botId,
		Guid scheduleId,
		string? rawText,
		IReadOnlyList<MessageEntity>? entities,
		IReadOnlyList<BotInboxMediaItem> media,
		BotInboxSettingsDto settings,
		CancellationToken ct,
		bool isVerified = true
	)
	{
		var formattedText = TelegramMessageTextFormatter.Format(rawText, entities, settings);
		IReadOnlyList<BotInboxMediaItem> filteredMedia = settings.RemoveMedia ? [] : media;

		if (string.IsNullOrWhiteSpace(formattedText) && filteredMedia.Count == 0)
		{
			return SavePostResult.EmptyAfterFilters();
		}

		var saveResult = await storage.ExecuteInScheduleLockAsync(scheduleId, async innerCt =>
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

			var messageId = await storage.CreateMessageAsync(
				scheduleId,
				formattedText,
				slot.Value,
				filteredMedia,
				innerCt,
				isVerified);
			return SavePostResult.Success(messageId, slot.Value, schedule.Name, schedule.TimeZoneId, !isVerified);
		}, ct);

		// Публикуем событие после коммита транзакции, чтобы консьюмер гарантированно увидел сообщение в БД
		if (saveResult.Status == SavePostStatus.Success
		    && saveResult.MessageId is { } createdId
		    && string.IsNullOrWhiteSpace(formattedText)
		    && filteredMedia.Count > 0
		    && await storage.HasAiGenerationConfiguredAsync(scheduleId, ct))
		{
			await publishEndpoint.Publish(new GenerateMessageAiContentContract { MessageId = createdId }, ct);
			return saveResult with { AiCaptionQueued = true };
		}

		if (saveResult.Status == SavePostStatus.Success && saveResult.MessageId is { } id
		    && !string.IsNullOrWhiteSpace(formattedText))
			await QueueTranslationAsync(botId, id, ct);

		return saveResult;
	}

	internal async Task QueueTranslationAsync(Guid botId, Guid messageId, CancellationToken ct)
	{
		if (await storage.NeedsTranslationAsync(botId, messageId, ct))
			await publishEndpoint.Publish(new TranslateMessageContract(messageId), ct);
	}

	/// <summary>
	/// Форматирует HTML-сообщение и кнопки результата добавления поста в очередь с учётом прав
	/// </summary>
	public static (string Text, InlineKeyboardMarkup? Markup) FormatSaveResultMessage(
		SavePostResult result,
		BotInboxSettingsDto settings,
		Shared.Telegram.BotSchedulePermissions? permissions = null
	)
	{
		var perms = permissions ?? Shared.Telegram.BotSchedulePermissions.Manager;
		switch (result.Status)
		{
			case SavePostStatus.Success:
			{
				var timeStr = BotScheduleTimeHelper.FormatLocalDateTime(
					result.TimePosting!.Value, result.TimeZoneId);
				var sb = new StringBuilder();
				if (result.IsAwaitingModeration)
				{
					sb.Append("🕒 Пост отправлен на модерацию в <b>")
						.Append(BotUiClient.Html(result.ScheduleName))
						.AppendLine("</b>");
				}
				else
				{
					sb.Append("✅ Пост добавлен в <b>")
						.Append(BotUiClient.Html(result.ScheduleName))
						.AppendLine("</b>");
				}

				sb.Append("🕒 ").Append(BotUiClient.Html(timeStr));

				var filtersSummary = BuildActiveFiltersSummary(settings);
				if (filtersSummary is not null)
				{
					sb.AppendLine().Append(BotUiClient.Html(filtersSummary));
				}

				if (result.AiCaptionQueued)
				{
					sb.AppendLine().Append("✨ Подпись генерируется через AI…");
				}

				var encodedMsgId = BotCallbackCodec.EncodeGuid(result.MessageId!.Value);
				List<InlineKeyboardButton[]> rows = [];
				List<InlineKeyboardButton> topRow = [];
				if (!result.IsAwaitingModeration && perms.CanPublishNow)
				{
					topRow.Add(InlineKeyboardButton.WithCallbackData(
						"⚡ Опубликовать сейчас",
						BotCallbackCodec.Build(BotNavigation.PostRoute, "now", encodedMsgId)));
				}

				if (perms.CanDeletePosts)
				{
					topRow.Add(InlineKeyboardButton.WithCallbackData(
						"🗑 Удалить",
						BotCallbackCodec.Build(BotNavigation.PostRoute, "del", encodedMsgId)));
				}

				if (topRow.Count > 0)
				{
					rows.Add([.. topRow]);
				}

				var canOpenEdit = perms.CanEditPostContent || perms.CanEditPostTime || perms.CanApprovePosts || perms.CanDeletePosts;
				var catCode = result.IsAwaitingModeration ? "m" : "p";
				rows.Add([
					InlineKeyboardButton.WithCallbackData(
						canOpenEdit ? "✏️ Редактировать" : "👁 Открыть пост",
						BotNavigation.PostCard(result.MessageId!.Value, catCode))
				]);

				return (sb.ToString(), new InlineKeyboardMarkup(rows));
			}
			case SavePostStatus.EmptyAfterFilters:
				return ("⚠️ Пост не добавлен: после применения фильтров обработки не осталось ни текста, ни медиа.",
					null);
			case SavePostStatus.ScheduleUnavailable:
				return ("⚠️ Выбранное расписание больше не активно или удалено.", null);
			case SavePostStatus.NoConfiguredScheduleTime:
				return ($"⚠️ В расписании «{BotUiClient.Html(result.ScheduleName)}» не настроены дни и время публикаций.",
					null);
			case SavePostStatus.NoFreeSlots:
				return ($"⚠️ В расписании «{BotUiClient.Html(result.ScheduleName)}» не найдено свободных слотов времени.",
					null);
			default:
				return ("⚠️ Не удалось добавить пост.", null);
		}
	}

	public async Task HandleCallbackAsync(BotCallbackContext ctx, CancellationToken ct)
	{
		if (!ctx.Actor.HasAnyAddPostPermission)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ У вас нет прав на добавление постов", true, ct);
			return;
		}

		switch (ctx.Data.Action)
		{
			case "open":
			{
				var (text, markup) = await BuildInboxScreenAsync(ctx.Bot.BotId, ctx.Actor, ct);
				await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, markup, ct);
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
				return;
			}
			case "target":
			{
				var page = ctx.Data.TryGetIntArg(0, out var p) ? p : 0;
				var (text, markup) = await BuildTargetSelectScreenAsync(ctx.Bot.BotId, ctx.Actor, page, ct);
				await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, markup, ct);
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
				return;
			}
			case "set" when ctx.Data.TryGetGuidArg(0, out var scheduleId):
			{
				if (!ctx.Actor.HasSchedulePermission(scheduleId, p => p.CanAddPosts))
				{
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Нет прав на добавление в этот канал", true, ct);
					return;
				}

				await HandleSelectTargetAsync(ctx, scheduleId, ct);
				return;
			}
			case "setpool" when ctx.Data.TryGetGuidArg(0, out var repostSettingsId):
			{
				if (!ctx.Actor.CanContributeRepostPool)
				{
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Нет прав на добавление в посев", true, ct);
					return;
				}

				await HandleSelectPoolTargetAsync(ctx, repostSettingsId, ct);
				return;
			}
			case "pickpool" when ctx.Data.Arg(0) is { } pendingId
			                       && ctx.Data.TryGetGuidArg(1, out var repostSettingsId):
			{
				if (!ctx.Actor.CanContributeRepostPool)
				{
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Нет прав на добавление в посев", true, ct);
					return;
				}

				await HandlePickPoolForPendingAsync(ctx, pendingId, repostSettingsId, ct);
				return;
			}
			case "ask":
			{
				var settings = await storage.GetSettingsAsync(ctx.Bot.BotId, ctx.ChatId, ct);
				var updated = await storage.SaveSettingsAsync(
					ctx.Bot.BotId,
					ctx.ChatId,
					settings with { ActiveScheduleId = null, ActiveRepostSettingsId = null },
					ct);
				var schedules = (await storage.GetActiveSchedulesAsync(ctx.Bot.BotId, ct))
					.Where(s => ctx.Actor.HasSchedulePermission(s.Id, p => p.CanAddPosts))
					.ToList();
				var campaigns = ctx.Actor.CanContributeRepostPool
					? await storage.GetBotRepostCampaignsAsync(ctx.Bot.BotId, ct)
					: [];
				var (text, markup) = BuildTargetSelectScreen(schedules, campaigns, updated, page: 0);

				await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, markup, ct);
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Включён выбор для каждого поста", ct: ct);
				return;
			}
			case "filters":
			{
				var settings = await storage.GetSettingsAsync(ctx.Bot.BotId, ctx.ChatId, ct);
				await ui.EditHtmlAsync(
					ctx.BotClient,
					ctx.ChatId,
					ctx.MessageId,
					BuildFiltersText(settings),
					BuildFiltersKeyboard(settings),
					ct);
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
				return;
			}
			case "tgl":
			{
				await HandleToggleFilterAsync(ctx, ctx.Data.Arg(0), ct);
				return;
			}
			case "rst":
			{
				var settings = await storage.GetSettingsAsync(ctx.Bot.BotId, ctx.ChatId, ct);
				var reset = BotInboxSettingsDto.Default with
				{
					ActiveScheduleId = settings.ActiveScheduleId,
					ActiveRepostSettingsId = settings.ActiveRepostSettingsId
				};
				var saved = await storage.SaveSettingsAsync(ctx.Bot.BotId, ctx.ChatId, reset, ct);
				await ui.EditHtmlAsync(
					ctx.BotClient,
					ctx.ChatId,
					ctx.MessageId,
					BuildFiltersText(saved),
					BuildFiltersKeyboard(saved),
					ct);
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Настройки обработки сброшены", ct: ct);
				return;
			}
			default:
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
				return;
		}
	}

	/// <summary>
	///     Возвращает строку активных фильтров без префикса или null, если фильтры не включены
	/// </summary>
	/// <param name="s"></param>
	/// <returns></returns>
	public static string? BuildFiltersList(BotInboxSettingsDto s)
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

		return active.Count > 0 ? string.Join(", ", active) : null;
	}

	/// <summary>
	///     Возвращает человекочитаемую сводку активных фильтров с префиксом
	/// </summary>
	/// <param name="s"></param>
	/// <returns></returns>
	public static string? BuildActiveFiltersSummary(BotInboxSettingsDto s)
	{
		var list = BuildFiltersList(s);
		return list is not null ? $"Фильтры: {list}" : null;
	}

	/// <summary>
	///     Возвращает количество включённых фильтров обработки контента
	/// </summary>
	/// <param name="s"></param>
	/// <returns></returns>
	public static int CountActiveFilters(BotInboxSettingsDto s) =>
		(s.RemoveText ? 1 : 0)
		+ (s.RemoveLinks ? 1 : 0)
		+ (s.RemoveMentions ? 1 : 0)
		+ (s.RemoveHashtags ? 1 : 0)
		+ (s.RemoveMedia ? 1 : 0)
		+ (s.StripFormatting ? 1 : 0);

	private async Task HandleSelectTargetAsync(BotCallbackContext ctx, Guid selectedScheduleId, CancellationToken ct)
	{
		var schedule = await storage.GetActiveScheduleAsync(ctx.Bot.BotId, selectedScheduleId, ct);
		var schedules = (await storage.GetActiveSchedulesAsync(ctx.Bot.BotId, ct))
			.Where(s => ctx.Actor.HasSchedulePermission(s.Id, p => p.CanAddPosts))
			.ToList();
		var campaigns = ctx.Actor.CanContributeRepostPool
			? await storage.GetBotRepostCampaignsAsync(ctx.Bot.BotId, ct)
			: [];
		var settings = await storage.GetSettingsAsync(ctx.Bot.BotId, ctx.ChatId, ct);

		if (schedule is null)
		{
			if (settings.ActiveScheduleId == selectedScheduleId)
			{
				settings = await storage.SaveSettingsAsync(
					ctx.Bot.BotId,
					ctx.ChatId,
					settings with { ActiveScheduleId = null },
					ct);
			}

			var (errorText, errorMarkup) = BuildTargetSelectScreen(schedules, campaigns, settings, page: 0);
			await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, errorText, errorMarkup, ct);
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено или на паузе", true, ct);
			return;
		}

		var updated = await storage.SaveSettingsAsync(
			ctx.Bot.BotId,
			ctx.ChatId,
			settings with { ActiveScheduleId = schedule.Id, ActiveRepostSettingsId = null },
			ct);

		var pageIndex = Math.Max(0, schedules.FindIndex(s => s.Id == schedule.Id)) / PageSize;
		var (text, markup) = BuildTargetSelectScreen(schedules, campaigns, updated, pageIndex);
		await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, markup, ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, $"Активный канал: {schedule.Name}", ct: ct);
	}

	private async Task HandleSelectPoolTargetAsync(BotCallbackContext ctx, Guid repostSettingsId, CancellationToken ct)
	{
		var campaign = await storage.GetBotRepostCampaignAsync(ctx.Bot.BotId, repostSettingsId, ct);
		var schedules = (await storage.GetActiveSchedulesAsync(ctx.Bot.BotId, ct))
			.Where(s => ctx.Actor.HasSchedulePermission(s.Id, p => p.CanAddPosts))
			.ToList();
		var campaigns = await storage.GetBotRepostCampaignsAsync(ctx.Bot.BotId, ct);
		var settings = await storage.GetSettingsAsync(ctx.Bot.BotId, ctx.ChatId, ct);

		if (campaign is null)
		{
			if (settings.ActiveRepostSettingsId == repostSettingsId)
			{
				settings = await storage.SaveSettingsAsync(
					ctx.Bot.BotId,
					ctx.ChatId,
					settings with { ActiveRepostSettingsId = null },
					ct);
			}

			var (errorText, errorMarkup) = BuildTargetSelectScreen(schedules, campaigns, settings, page: 0);
			await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, errorText, errorMarkup, ct);
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Кампания посева не найдена", true, ct);
			return;
		}

		var updated = await storage.SaveSettingsAsync(
			ctx.Bot.BotId,
			ctx.ChatId,
			settings with { ActiveScheduleId = null, ActiveRepostSettingsId = campaign.Id },
			ct);

		var (text, markup) = BuildTargetSelectScreen(schedules, campaigns, updated, page: 0);
		await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, markup, ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, $"Активный пул: {campaign.Name}", ct: ct);
	}

	private async Task HandlePickPoolForPendingAsync(
		BotCallbackContext ctx,
		string pendingId,
		Guid repostSettingsId,
		CancellationToken ct
	)
	{
		if (!pendingStore.TryTake(ctx.Bot.BotId, ctx.ChatId, pendingId, out var pending) || pending is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Запрос устарел", true, ct);
			return;
		}

		var settings = await storage.GetSettingsAsync(ctx.Bot.BotId, ctx.ChatId, ct);
		var outcome = await repostPoolModule.SaveToPoolAsync(
			ctx.BotClient,
			ctx.Bot.BotId,
			repostSettingsId,
			pending.RawText,
			pending.Entities,
			pending.Media,
			settings,
			ct);

		var (text, markup) = RepostPoolBotModule.FormatSaveResult(outcome, repostSettingsId);
		await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, markup, ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
	}

	private async Task HandleToggleFilterAsync(BotCallbackContext ctx, string? key, CancellationToken ct)
	{
		var settings = await storage.GetSettingsAsync(ctx.Bot.BotId, ctx.ChatId, ct);
		var (updated, answerText) = key switch
		{
			"text" => (settings with { RemoveText = !settings.RemoveText },
				!settings.RemoveText ? "Текст будет удаляться" : "Текст будет сохраняться"),
			"links" => (settings with { RemoveLinks = !settings.RemoveLinks },
				!settings.RemoveLinks ? "Ссылки будут удаляться" : "Ссылки будут сохраняться"),
			"mentions" => (settings with { RemoveMentions = !settings.RemoveMentions },
				!settings.RemoveMentions ? "Упоминания будут удаляться" : "Упоминания будут сохраняться"),
			"hashtags" => (settings with { RemoveHashtags = !settings.RemoveHashtags },
				!settings.RemoveHashtags ? "Хэштеги будут удаляться" : "Хэштеги будут сохраняться"),
			"media" => (settings with { RemoveMedia = !settings.RemoveMedia },
				!settings.RemoveMedia ? "Медиа будут удаляться" : "Медиа будут сохраняться"),
			"format" => (settings with { StripFormatting = !settings.StripFormatting },
				!settings.StripFormatting ? "Форматирование будет убираться" : "Форматирование сохраняется"),
			_ => (settings, string.Empty)
		};

		if (string.IsNullOrEmpty(answerText))
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
			return;
		}

		var saved = await storage.SaveSettingsAsync(ctx.Bot.BotId, ctx.ChatId, updated, ct);
		await ui.EditHtmlAsync(
			ctx.BotClient,
			ctx.ChatId,
			ctx.MessageId,
			BuildFiltersText(saved),
			BuildFiltersKeyboard(saved),
			ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, answerText, ct: ct);
	}

	private async Task<(string Text, InlineKeyboardMarkup Markup)> BuildInboxScreenAsync(
		Guid botId,
		BotActor actor,
		CancellationToken ct
	)
	{
		var schedules = (await storage.GetActiveSchedulesAsync(botId, ct))
			.Where(s => actor.HasSchedulePermission(s.Id, p => p.CanAddPosts))
			.ToList();
		var campaigns = actor.CanContributeRepostPool
			? await storage.GetBotRepostCampaignsAsync(botId, ct)
			: [];
		var settings = await storage.GetSettingsAsync(botId, actor.ChatId, ct);

		var active = settings.ActiveScheduleId is { } id
			? schedules.FirstOrDefault(s => s.Id == id)
			: null;
		var activePool = settings.ActiveRepostSettingsId is { } poolId
			? campaigns.FirstOrDefault(c => c.Id == poolId)
			: null;

		var sb = new StringBuilder();
		sb.AppendLine("📥 <b>Приём входящих постов</b>");
		sb.AppendLine();

		if (activePool is not null)
		{
			sb.Append("🎯 Куда добавляются: 📣 пул <b>")
				.Append(BotUiClient.Html(activePool.Name))
				.AppendLine("</b>");
		}
		else if (active is not null)
		{
			sb.Append("🎯 Куда добавляются: <b>")
				.Append(BotUiClient.Html(active.Name))
				.Append("</b> (<code>")
				.Append(BotUiClient.Html(active.ChannelName))
				.AppendLine("</code>)");
		}
		else if (schedules.Count == 0 && campaigns.Count == 0)
		{
			sb.AppendLine("⚠️ Нет доступных активных расписаний и пулов посева для приёма.");
		}
		else
		{
			sb.AppendLine("🎯 Куда добавляются: <i>спрашивать для каждого поста</i>");
		}

		var filters = BuildFiltersList(settings);
		sb.Append("🧹 Фильтры контента: ")
			.AppendLine(filters is not null ? BotUiClient.Html(filters) : "выкл");
		sb.AppendLine();
		sb.Append("<i>Перешлите сюда текст, фото, видео или альбом.</i>");

		var filterCount = CountActiveFilters(settings);
		var filtersLabel = filterCount > 0 ? $"🧹 Фильтры контента ({filterCount})" : "🧹 Фильтры контента";

		List<InlineKeyboardButton[]> rows =
		[
			[InlineKeyboardButton.WithCallbackData("🎯 Канал для приёма", BotNavigation.InboxTarget())],
			[InlineKeyboardButton.WithCallbackData(filtersLabel, BotNavigation.InboxFilters)],
			BotNavigation.HomeRow()
		];

		return (sb.ToString(), new InlineKeyboardMarkup(rows));
	}

	private async Task<(string Text, InlineKeyboardMarkup Markup)> BuildTargetSelectScreenAsync(
		Guid botId,
		BotActor actor,
		int page,
		CancellationToken ct
	)
	{
		var schedules = (await storage.GetActiveSchedulesAsync(botId, ct))
			.Where(s => actor.HasSchedulePermission(s.Id, p => p.CanAddPosts))
			.ToList();
		var campaigns = actor.CanContributeRepostPool
			? await storage.GetBotRepostCampaignsAsync(botId, ct)
			: [];
		var settings = await storage.GetSettingsAsync(botId, actor.ChatId, ct);
		return BuildTargetSelectScreen(schedules, campaigns, settings, page);
	}

	private static (string Text, InlineKeyboardMarkup Markup) BuildTargetSelectScreen(
		IReadOnlyList<BotInboxScheduleItem> schedules,
		IReadOnlyList<BotRepostCampaignItem> campaigns,
		BotInboxSettingsDto settings,
		int page
	)
	{
		if (schedules.Count == 0 && campaigns.Count == 0)
		{
			return (
				"⚠️ У этого бота пока нет активных расписаний и кампаний посева.",
				new InlineKeyboardMarkup([BotNavigation.NavRow("⬅️ Приём", BotNavigation.InboxOpen)]));
		}

		var active = settings.ActiveScheduleId is { } id
			? schedules.FirstOrDefault(s => s.Id == id)
			: null;
		var activePool = settings.ActiveRepostSettingsId is { } poolId
			? campaigns.FirstOrDefault(c => c.Id == poolId)
			: null;

		var text = activePool is not null
			? $"🎯 <b>Цель для автоприёма</b>\nСейчас выбран пул: 📣 <b>{BotUiClient.Html(activePool.Name)}</b>\n\nНовые посты сразу сохраняются в его медиатеку:"
			: active is not null
				? $"🎯 <b>Цель для автоприёма</b>\nСейчас выбран канал: <b>{BotUiClient.Html(active.Name)}</b> (<code>{BotUiClient.Html(active.ChannelName)}</code>)\n\nНовые посты сразу уходят в его очередь:"
				: "🎯 <b>Цель для автоприёма</b>\nСейчас включён режим выбора для каждого поста.\n\nВыберите канал или пул посева:";

		var rows = BotNavigation.BuildPagedRows(
			schedules,
			page,
			PageSize,
			sch =>
			{
				var prefix = settings.ActiveScheduleId == sch.Id ? "✅ " : string.Empty;
				var callbackData = BotCallbackCodec.Build(
					BotNavigation.InboxRoute,
					"set",
					BotCallbackCodec.EncodeGuid(sch.Id));
				return [InlineKeyboardButton.WithCallbackData($"{prefix}📢 {sch.Name} ({sch.ChannelName})", callbackData)];
			},
			BotNavigation.InboxTarget);

		foreach (var campaign in campaigns)
		{
			var prefix = settings.ActiveRepostSettingsId == campaign.Id ? "✅ " : string.Empty;
			var callbackData = BotCallbackCodec.Build(
				BotNavigation.InboxRoute,
				"setpool",
				BotCallbackCodec.EncodeGuid(campaign.Id));
			rows.Add([InlineKeyboardButton.WithCallbackData($"{prefix}📣 Пул: {campaign.Name}", callbackData)]);
		}

		var askPrefix = settings.ActiveScheduleId is null && settings.ActiveRepostSettingsId is null
			? "✅ "
			: string.Empty;
		rows.Add([
			InlineKeyboardButton.WithCallbackData(
				$"{askPrefix}❓ Спрашивать каждый пост",
				BotCallbackCodec.Build(BotNavigation.InboxRoute, "ask"))
		]);
		rows.Add(BotNavigation.NavRow("⬅️ Приём", BotNavigation.InboxOpen));

		return (text, new InlineKeyboardMarkup(rows));
	}

	private static string BuildFiltersText(BotInboxSettingsDto settings)
	{
		var active = BuildFiltersList(settings);
		var summary = active is not null
			? $"Активны: <b>{BotUiClient.Html(active)}</b>"
			: "Все фильтры выключены — посты сохраняются как есть.";

		return $"🧹 <b>Фильтры обработки входящих постов</b>\n{summary}\n\nПереключатели применяются ко всем новым постам:";
	}

	private static InlineKeyboardMarkup BuildFiltersKeyboard(BotInboxSettingsDto s)
	{
		List<InlineKeyboardButton[]> rows =
		[
			[InlineKeyboardButton.WithCallbackData($"{Flag(s.RemoveText)} Удалять весь текст", ToggleData("text"))],
			[InlineKeyboardButton.WithCallbackData($"{Flag(s.RemoveLinks)} Удалять ссылки", ToggleData("links"))],
			[InlineKeyboardButton.WithCallbackData($"{Flag(s.RemoveMentions)} Удалять упоминания (@)", ToggleData("mentions"))],
			[InlineKeyboardButton.WithCallbackData($"{Flag(s.RemoveHashtags)} Удалять хэштеги (#)", ToggleData("hashtags"))],
			[InlineKeyboardButton.WithCallbackData($"{Flag(s.RemoveMedia)} Удалять медиа", ToggleData("media"))],
			[InlineKeyboardButton.WithCallbackData($"{Flag(s.StripFormatting)} Убирать форматирование", ToggleData("format"))]
		];

		if (s.HasAnyFilter)
		{
			rows.Add([
				InlineKeyboardButton.WithCallbackData(
					"🔄 Сбросить всё",
					BotCallbackCodec.Build(BotNavigation.InboxRoute, "rst"))
			]);
		}

		rows.Add(BotNavigation.NavRow("⬅️ Приём", BotNavigation.InboxOpen));
		return new InlineKeyboardMarkup(rows);
	}

	private static string ToggleData(string key) =>
		BotCallbackCodec.Build(BotNavigation.InboxRoute, "tgl", key);

	private static string Flag(bool enabled) => enabled ? "✅" : "⬜️";

	private static string BuildChooseSchedulePrompt(BotInboxSettingsDto settings)
	{
		var sb = new StringBuilder("Куда добавить этот пост?");
		var filtersSummary = BuildActiveFiltersSummary(settings);
		if (filtersSummary is not null)
		{
			sb.AppendLine().Append(BotUiClient.Html(filtersSummary));
		}

		sb.AppendLine()
			.AppendLine()
			.Append($"<i>Чтобы добавлять пачкой без выбора — выберите канал в «{BotNavigation.InboxButtonText}».</i>");

		return sb.ToString();
	}

	private static InlineKeyboardMarkup BuildPendingScheduleKeyboard(
		string pendingId,
		IReadOnlyList<BotInboxScheduleItem> schedules,
		IReadOnlyList<BotRepostCampaignItem> campaigns
	)
	{
		List<InlineKeyboardButton[]> rows = [];
		foreach (var sch in schedules)
		{
			var callbackData = BotCallbackCodec.Build(
				BotNavigation.PostRoute,
				"sel",
				pendingId,
				BotCallbackCodec.EncodeGuid(sch.Id));
			rows.Add([InlineKeyboardButton.WithCallbackData($"📢 {sch.Name} ({sch.ChannelName})", callbackData)]);
		}

		foreach (var campaign in campaigns)
		{
			var callbackData = BotCallbackCodec.Build(
				BotNavigation.InboxRoute,
				"pickpool",
				pendingId,
				BotCallbackCodec.EncodeGuid(campaign.Id));
			rows.Add([InlineKeyboardButton.WithCallbackData($"📣 В пул: {campaign.Name}", callbackData)]);
		}

		rows.Add([
			InlineKeyboardButton.WithCallbackData(
				"❌ Отмена",
				BotCallbackCodec.Build(BotNavigation.PostRoute, "can", pendingId))
		]);
		return new InlineKeyboardMarkup(rows);
	}

	internal DateTimeOffset? FindNearestFreeSlot(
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

	internal static List<BotInboxMediaItem> ExtractMedia(IReadOnlyList<Message> messages)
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
}

internal enum SavePostStatus
{
	Success,
	EmptyAfterFilters,
	ScheduleUnavailable,
	NoConfiguredScheduleTime,
	NoFreeSlots
}

internal sealed record SavePostResult(
	SavePostStatus Status,
	Guid? MessageId,
	DateTimeOffset? TimePosting,
	string? ScheduleName,
	string? TimeZoneId,
	bool AiCaptionQueued = false,
	bool IsAwaitingModeration = false
)
{
	public static SavePostResult Success(
		Guid messageId,
		DateTimeOffset timePosting,
		string scheduleName,
		string timeZoneId,
		bool isAwaitingModeration = false
	) => new(SavePostStatus.Success, messageId, timePosting, scheduleName, timeZoneId, false, isAwaitingModeration);

	public static SavePostResult EmptyAfterFilters() =>
		new(SavePostStatus.EmptyAfterFilters, null, null, null, null);

	public static SavePostResult ScheduleUnavailable() =>
		new(SavePostStatus.ScheduleUnavailable, null, null, null, null);

	public static SavePostResult NoConfiguredScheduleTime(string scheduleName) =>
		new(SavePostStatus.NoConfiguredScheduleTime, null, null, scheduleName, null);

	public static SavePostResult NoFreeSlots(string scheduleName) =>
		new(SavePostStatus.NoFreeSlots, null, null, scheduleName, null);
}
