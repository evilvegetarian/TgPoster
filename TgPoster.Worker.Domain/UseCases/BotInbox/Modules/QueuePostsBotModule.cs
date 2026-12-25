using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Hangfire;
using Shared.CrossPosting;
using Shared.Enums;
using Shared.Telegram;
using Shared.Utilities;
using Telegram.Bot;
using Telegram.Bot.Types.ReplyMarkups;
using TgPoster.Worker.Domain.UseCases.BotInbox.Ui;
using SenderWorker = TgPoster.Worker.Domain.UseCases.SenderMessageWorker.SenderMessageWorker;

namespace TgPoster.Worker.Domain.UseCases.BotInbox.Modules;

internal sealed partial class QueuePostsBotModule(
	IBotInboxStorage storage,
	InboxBotModule inboxModule,
	BotConversationStateStore stateStore,
	BotFeedMessageStore feedStore,
	IBackgroundJobClient backgroundJobClient,
	BotUiClient ui,
	TimeProvider timeProvider
) : IBotCallbackModule
{
	public const string TextInputKey = "qp:text";
	public const string TimeInputKey = "qp:time";
	public const string MediaInputKey = "qp:media";

	private const int PageSize = 6;
	private const int MaxBodyPreviewInList = 60;
	private const int MaxButtonPreviewLength = 22;
	private const int MaxErrorPreviewInList = 70;
	private const int MaxBodyInCard = 3000;
	private const int MaxAlbumSize = 10;
	private static readonly TimeSpan OverdueMargin = TimeSpan.FromMinutes(2);

	public string RoutePrefix => BotNavigation.PostsRoute;

	public async Task HandleCallbackAsync(BotCallbackContext ctx, CancellationToken ct)
	{
		if (!ctx.Data.TryGetGuidArg(0, out var targetId))
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Некорректная кнопка", true, ct);
			return;
		}

		var (category, catCode) = ParseCategory(ctx.Data.Arg(1));
		var page = ctx.Data.TryGetIntArg(2, out var parsedPage) ? Math.Max(0, parsedPage) : 0;
		var isFeed = string.Equals(ctx.Data.Arg(3), "f", StringComparison.Ordinal);

		switch (ctx.Data.Action)
		{
			case "l":
				await ShowPostsListAsync(ctx, targetId, category, catCode, page, toast: null, ct);
				return;
			case "f":
				await ShowPostFeedAsync(ctx, targetId, category, catCode, page, toast: null, noticeHtml: null, ct);
				return;
			case "v":
				await OpenPostAsync(ctx, targetId, catCode, page, sendMediaPreview: true, toast: null, noticeHtml: null,
					ct);
				return;
			case "c":
				await OpenPostAsync(ctx, targetId, catCode, page, sendMediaPreview: false, toast: null, noticeHtml: null,
					ct);
				return;
			case "et":
				await StartEditTextAsync(ctx, targetId, catCode, page, isFeed, ct);
				return;
			case "cta":
				await ShowClearTextConfirmAsync(ctx, targetId, catCode, page, isFeed, ct);
				return;
			case "cto":
				await HandleClearTextAsync(ctx, targetId, category, catCode, page, isFeed, ct);
				return;
			case "ed":
				await StartEditTimeAsync(ctx, targetId, catCode, page, isFeed, ct);
				return;
			case "ep":
				await StartEditMediaAsync(ctx, targetId, catCode, page, isFeed, ct);
				return;
			case "cma":
				await ShowClearMediaConfirmAsync(ctx, targetId, catCode, page, isFeed, ct);
				return;
			case "cmo":
				await HandleClearMediaAsync(ctx, targetId, category, catCode, page, isFeed, ct);
				return;
			case "ap":
				await HandleApprovePostAsync(ctx, targetId, category, catCode, page, isFeed, ct);
				return;
			case "rs":
				await HandleRetryToSlotAsync(ctx, targetId, category, catCode, page, isFeed, ct);
				return;
			case "rn":
				await HandleRetryNowAsync(ctx, targetId, catCode, page, isFeed, ct);
				return;
			case "sn":
				await HandleSendNowAsync(ctx, targetId, catCode, page, isFeed, ct);
				return;
			case "da":
				await ShowDeleteConfirmAsync(ctx, targetId, catCode, page, isFeed, ct);
				return;
			case "do":
				await HandleDeletePostAsync(ctx, targetId, category, catCode, page, isFeed, ct);
				return;
			default:
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
				return;
		}
	}

	/// <summary>
	///     Обрабатывает ввод нового текста поста от владельца бота
	/// </summary>
	/// <param name="ctx"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	public async Task HandleTextInputAsync(BotInputContext ctx, CancellationToken ct)
	{
		if (ctx.State.Payload is not PostEditPayload payload)
		{
			stateStore.Clear(ctx.Bot.BotId, ctx.Message.Chat.Id);
			return;
		}

		if (ctx.State.ScheduleId is not { } scheduleId
		    || !ctx.Actor.HasSchedulePermission(scheduleId, p => p.CanEditPostContent))
		{
			stateStore.Clear(ctx.Bot.BotId, ctx.Message.Chat.Id);
			await ClearPromptMarkupAsync(ctx.BotClient, ctx.Message.Chat.Id, ctx.State.PromptMessageId, ct);
			await ui.SendHtmlAsync(ctx.BotClient, ctx.Message.Chat.Id, "⛔️ Недостаточно прав для редактирования текста.", ct: ct);
			return;
		}

		var formatted = TelegramMessageTextFormatter.Format(
			ctx.Message.Text,
			ctx.Message.Entities,
			BotInboxSettingsDto.Default);
		if (string.IsNullOrWhiteSpace(formatted))
		{
			await RePromptValidationErrorAsync(
				ctx.BotClient,
				ctx.Bot.BotId,
				ctx.Message.Chat.Id,
				ctx.State,
				"⚠️ Текст поста не может быть пустым. Отправьте текст или нажмите «Отмена».",
				ct);
			return;
		}

		stateStore.Clear(ctx.Bot.BotId, ctx.Message.Chat.Id);
		await ClearPromptMarkupAsync(ctx.BotClient, ctx.Message.Chat.Id, ctx.State.PromptMessageId, ct);

		var updated = await storage.UpdatePostTextAsync(ctx.Bot.BotId, payload.MessageId, formatted, ct);
		if (!updated)
		{
			await ui.SendHtmlAsync(
				ctx.BotClient,
				ctx.Message.Chat.Id,
				"⚠️ Не удалось обновить текст: пост уже отправлен или удалён.",
				BuildPostResultKeyboard(payload, ctx.State.ScheduleId, openWithPreview: false),
				ct: ct);
			return;
		}

		await inboxModule.QueueTranslationAsync(ctx.Bot.BotId, payload.MessageId, ct);
		await ui.SendHtmlAsync(
			ctx.BotClient,
			ctx.Message.Chat.Id,
			"✅ Текст поста обновлён.",
			BuildPostResultKeyboard(payload, ctx.State.ScheduleId, openWithPreview: false),
			ct: ct);
	}

	/// <summary>
	///     Обрабатывает ввод новой даты и времени публикации поста
	/// </summary>
	/// <param name="ctx"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	public async Task HandleTimeInputAsync(BotInputContext ctx, CancellationToken ct)
	{
		if (ctx.State.Payload is not PostEditPayload payload)
		{
			stateStore.Clear(ctx.Bot.BotId, ctx.Message.Chat.Id);
			return;
		}

		if (ctx.State.ScheduleId is not { } scheduleId
		    || !ctx.Actor.HasSchedulePermission(scheduleId, p => p.CanEditPostContent))
		{
			stateStore.Clear(ctx.Bot.BotId, ctx.Message.Chat.Id);
			await ClearPromptMarkupAsync(ctx.BotClient, ctx.Message.Chat.Id, ctx.State.PromptMessageId, ct);
			await ui.SendHtmlAsync(ctx.BotClient, ctx.Message.Chat.Id, "⛔️ Недостаточно прав для редактирования текста.", ct: ct);
			return;
		}

		var post = await storage.GetPostDetailsAsync(ctx.Bot.BotId, payload.MessageId, ct);
		if (post is null || !post.IsEditable)
		{
			stateStore.Clear(ctx.Bot.BotId, ctx.Message.Chat.Id);
			await ClearPromptMarkupAsync(ctx.BotClient, ctx.Message.Chat.Id, ctx.State.PromptMessageId, ct);
			await ui.SendHtmlAsync(
				ctx.BotClient,
				ctx.Message.Chat.Id,
				"⚠️ Пост уже отправлен, удалён или недоступен для редактирования.",
				BuildPostResultKeyboard(payload, ctx.State.ScheduleId, openWithPreview: false),
				ct: ct);
			return;
		}

		if (!ctx.Actor.HasSchedulePermission(post.ScheduleId, p => p.CanEditPostTime))
		{
			stateStore.Clear(ctx.Bot.BotId, ctx.Message.Chat.Id);
			await ClearPromptMarkupAsync(ctx.BotClient, ctx.Message.Chat.Id, ctx.State.PromptMessageId, ct);
			await ui.SendHtmlAsync(ctx.BotClient, ctx.Message.Chat.Id, "⛔️ Недостаточно прав для изменения времени поста.", ct: ct);
			return;
		}

		var now = timeProvider.GetUtcNow();
		if (!BotScheduleTimeHelper.TryParsePostDateTime(
			    ctx.Message.Text,
			    post.TimeZoneId,
			    now,
			    out var newUtcTime,
			    out var error))
		{
			await RePromptValidationErrorAsync(
				ctx.BotClient,
				ctx.Bot.BotId,
				ctx.Message.Chat.Id,
				ctx.State,
				$"⚠️ {BotUiClient.Html(error)}",
				ct);
			return;
		}

		stateStore.Clear(ctx.Bot.BotId, ctx.Message.Chat.Id);
		await ClearPromptMarkupAsync(ctx.BotClient, ctx.Message.Chat.Id, ctx.State.PromptMessageId, ct);

		var updated = await storage.UpdatePostTimeAsync(ctx.Bot.BotId, payload.MessageId, newUtcTime, ct);
		if (!updated)
		{
			await ui.SendHtmlAsync(
				ctx.BotClient,
				ctx.Message.Chat.Id,
				"⚠️ Не удалось изменить время: пост уже отправлен или удалён.",
				BuildPostResultKeyboard(payload, post.ScheduleId, openWithPreview: false),
				ct: ct);
			return;
		}

		var localTimeStr = BotScheduleTimeHelper.FormatLocalDateTime(newUtcTime, post.TimeZoneId);
		var resultPayload = post.State == BotPostState.Error
			? payload with { CategoryCode = "p", Page = 0 }
			: payload;
		var text = post.State == BotPostState.Error
			? $"✅ Время обновлено: <b>{BotUiClient.Html(localTimeStr)}</b>\nПост возвращён в очередь."
			: $"✅ Время публикации обновлено: <b>{BotUiClient.Html(localTimeStr)}</b>";

		await ui.SendHtmlAsync(
			ctx.BotClient,
			ctx.Message.Chat.Id,
			text,
			BuildPostResultKeyboard(resultPayload, post.ScheduleId, openWithPreview: false),
			ct: ct);
	}

	/// <summary>
	///     Обрабатывает отправку новых медиафайлов (или альбома) для замены вложений поста
	/// </summary>
	/// <param name="ctx"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	public async Task HandleMediaInputAsync(BotMediaInputContext ctx, CancellationToken ct)
	{
		if (ctx.State.Payload is not PostEditPayload payload)
		{
			stateStore.Clear(ctx.Bot.BotId, ctx.MessageChatId());
			return;
		}

		var chatId = ctx.MessageChatId();
		if (ctx.State.ScheduleId is not { } scheduleId
		    || !ctx.Actor.HasSchedulePermission(scheduleId, p => p.CanEditPostContent))
		{
			stateStore.Clear(ctx.Bot.BotId, chatId);
			await ClearPromptMarkupAsync(ctx.BotClient, chatId, ctx.State.PromptMessageId, ct);
			await ui.SendHtmlAsync(ctx.BotClient, chatId, "⛔️ Недостаточно прав для изменения медиа.", ct: ct);
			return;
		}

		var media = InboxBotModule.ExtractMedia(ctx.Messages);
		if (media.Count == 0)
		{
			await RePromptValidationErrorAsync(
				ctx.BotClient,
				ctx.Bot.BotId,
				chatId,
				ctx.State,
				"⚠️ Отправьте фото, видео или медиа-альбом (до 10 файлов), либо нажмите «Отмена».",
				ct);
			return;
		}

		if (media.Count > MaxAlbumSize)
		{
			await RePromptValidationErrorAsync(
				ctx.BotClient,
				ctx.Bot.BotId,
				chatId,
				ctx.State,
				$"⚠️ В одном посте допускается не более {MaxAlbumSize} медиафайлов (получено: {media.Count}). Отправьте меньше файлов или нажмите «Отмена»:",
				ct);
			return;
		}

		stateStore.Clear(ctx.Bot.BotId, chatId);
		await ClearPromptMarkupAsync(ctx.BotClient, chatId, ctx.State.PromptMessageId, ct);

		var updated = await storage.ReplacePostMediaAsync(ctx.Bot.BotId, payload.MessageId, media, ct);
		if (!updated)
		{
			await ui.SendHtmlAsync(
				ctx.BotClient,
				chatId,
				"⚠️ Не удалось обновить медиа: пост уже отправлен или удалён.",
				BuildPostResultKeyboard(payload, ctx.State.ScheduleId, openWithPreview: false),
				ct: ct);
			return;
		}

		await ui.SendHtmlAsync(
			ctx.BotClient,
			chatId,
			$"✅ Медиафайлы поста обновлены ({media.Count} шт.).",
			BuildPostResultKeyboard(payload, ctx.State.ScheduleId, openWithPreview: true),
			ct: ct);
	}

	private async Task ShowPostsListAsync(
		BotCallbackContext ctx,
		Guid scheduleId,
		BotPostListCategory category,
		string catCode,
		int page,
		string? toast,
		CancellationToken ct
	)
	{
		if (!ctx.Actor.CanViewSchedule(scheduleId))
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Нет доступа к этому каналу", true, ct);
			return;
		}

		var details = await storage.GetScheduleDetailsAsync(ctx.Bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		var now = timeProvider.GetUtcNow();
		var stats = await storage.GetScheduleQueueStatsAsync(ctx.Bot.BotId, scheduleId, now, ct);
		var pageData = await storage.GetSchedulePostsPageAsync(
			ctx.Bot.BotId, scheduleId, category, now, page, PageSize, ct);

		var tz = TimeZoneCatalog.ResolveOrUtc(details.TimeZoneId);
		var sb = new StringBuilder();
		var titlePrefix = category switch
		{
			BotPostListCategory.Planned => "📋 <b>Очередь постов",
			BotPostListCategory.Moderation => "🕒 <b>На модерации",
			BotPostListCategory.Error => "⚠️ <b>Посты с ошибкой",
			_ => "📋 <b>Очередь постов"
		};

		sb.Append(titlePrefix)
			.Append(" — ")
			.Append(BotUiClient.Html(details.Name))
			.AppendLine("</b>");

		if (pageData.TotalCount == 0)
		{
			sb.AppendLine();
			sb.Append(category switch
			{
				BotPostListCategory.Planned => "В очереди пока нет запланированных постов.",
				BotPostListCategory.Moderation => "Нет постов, ожидающих модерации.",
				BotPostListCategory.Error => "Нет постов с ошибкой отправки.",
				_ => "Постов не найдено."
			});
		}
		else
		{
			var startIndex = pageData.Page * pageData.PageSize + 1;
			var endIndex = startIndex + pageData.Items.Count - 1;
			sb.Append("Показано ")
				.Append(startIndex)
				.Append('–')
				.Append(endIndex)
				.Append(" из ")
				.Append(pageData.TotalCount)
				.AppendLine();
			sb.AppendLine();

			for (var i = 0; i < pageData.Items.Count; i++)
			{
				var item = pageData.Items[i];
				var number = startIndex + i;
				var localTime = TimeZoneInfo.ConvertTime(item.TimePosting, tz)
					.ToString("dd.MM HH:mm", CultureInfo.InvariantCulture);
				var mediaBadge = FormatMediaBadge(item.PhotoCount, item.VideoCount);
				var plainText = TelegramHtmlToText.Convert(item.TextMessage);
				var preview = string.IsNullOrWhiteSpace(plainText)
					? "(без текста)"
					: Truncate(plainText, MaxBodyPreviewInList);

				sb.Append("<b>").Append(number).Append(".</b> ")
					.Append(localTime)
					.Append(" · ")
					.Append(mediaBadge)
					.Append(' ')
					.Append(BotUiClient.Html(preview));

				if (item.IsInHandle)
				{
					sb.Append(" ⏳");
				}

				sb.AppendLine();

				if (category == BotPostListCategory.Error && !string.IsNullOrWhiteSpace(item.SendError))
				{
					sb.Append("   ⚠️ <i>")
						.Append(BotUiClient.Html(Truncate(item.SendError, MaxErrorPreviewInList)))
						.AppendLine("</i>");
				}
			}
		}

		List<InlineKeyboardButton[]> rows = [];

		if (stats.AwaitingApprovalCount > 0 || stats.ErrorCount > 0 || category != BotPostListCategory.Planned)
		{
			rows.Add(BuildCategoryTabsRow(
				stats,
				category,
				targetCat => BotNavigation.PostsList(scheduleId, targetCat, 0)));
		}

		for (var i = 0; i < pageData.Items.Count; i++)
		{
			var item = pageData.Items[i];
			var number = pageData.Page * pageData.PageSize + i + 1;
			var localTime = TimeZoneInfo.ConvertTime(item.TimePosting, tz)
				.ToString("dd.MM HH:mm", CultureInfo.InvariantCulture);
			var shortIcon = FormatCompactMediaIcon(item.PhotoCount, item.VideoCount);
			var plainText = TelegramHtmlToText.Convert(item.TextMessage);
			var shortText = string.IsNullOrWhiteSpace(plainText)
				? "без текста"
				: Truncate(plainText, MaxButtonPreviewLength);

			var label = $"{number}. {localTime} · {shortIcon} {shortText}";
			rows.Add([
				InlineKeyboardButton.WithCallbackData(label, BotNavigation.PostView(item.Id, catCode, pageData.Page))
			]);
		}

		var totalPages = pageData.TotalCount == 0
			? 1
			: (pageData.TotalCount + pageData.PageSize - 1) / pageData.PageSize;
		if (totalPages > 1)
		{
			List<InlineKeyboardButton> pager = [];
			if (pageData.Page > 0)
			{
				pager.Add(InlineKeyboardButton.WithCallbackData(
					"◀️",
					BotNavigation.PostsList(scheduleId, catCode, pageData.Page - 1)));
			}

			pager.Add(InlineKeyboardButton.WithCallbackData(
				$"{pageData.Page + 1}/{totalPages}",
				BotCallbackCodec.Noop));

			if (pageData.Page < totalPages - 1)
			{
				pager.Add(InlineKeyboardButton.WithCallbackData(
					"▶️",
					BotNavigation.PostsList(scheduleId, catCode, pageData.Page + 1)));
			}

			rows.Add([.. pager]);
		}

		rows.Add([
			InlineKeyboardButton.WithCallbackData(
				"🖼 С медиа",
				BotNavigation.PostsFeed(scheduleId, catCode, pageData.Page * PageSize)),
			InlineKeyboardButton.WithCallbackData(
				"🔄 Обновить",
				BotNavigation.PostsList(scheduleId, catCode, pageData.Page))
		]);
		rows.Add(BotNavigation.NavRow("⬅️ Очередь", BotNavigation.QueueOpen(scheduleId)));

		await CleanupCompanionFeedMessagesAsync(ctx, ct);
		await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, sb.ToString().TrimEnd(),
			new InlineKeyboardMarkup(rows), ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, toast, ct: ct);
	}

	private async Task ShowPostFeedAsync(
		BotCallbackContext ctx,
		Guid scheduleId,
		BotPostListCategory category,
		string catCode,
		int index,
		string? toast,
		string? noticeHtml,
		CancellationToken ct
	)
	{
		var perms = ctx.Actor.GetSchedulePermissions(scheduleId);
		if (perms is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Нет доступа к этому каналу", true, ct);
			return;
		}

		var details = await storage.GetScheduleDetailsAsync(ctx.Bot.BotId, scheduleId, ct);
		if (details is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Расписание не найдено", true, ct);
			return;
		}

		var now = timeProvider.GetUtcNow();
		var stats = await storage.GetScheduleQueueStatsAsync(ctx.Bot.BotId, scheduleId, now, ct);
		var pageData = await storage.GetSchedulePostsPageAsync(
			ctx.Bot.BotId, scheduleId, category, now, index, pageSize: 1, ct);

		BotPostDetails? post = null;
		if (pageData.TotalCount > 0 && pageData.Items.Count > 0)
		{
			post = await storage.GetPostDetailsAsync(ctx.Bot.BotId, pageData.Items[0].Id, ct);
			if (post is null)
			{
				pageData = await storage.GetSchedulePostsPageAsync(
					ctx.Bot.BotId, scheduleId, category, now, index, pageSize: 1, ct);
				if (pageData.TotalCount > 0 && pageData.Items.Count > 0)
				{
					post = await storage.GetPostDetailsAsync(ctx.Bot.BotId, pageData.Items[0].Id, ct);
				}
			}
		}

		if (pageData.TotalCount == 0 || pageData.Items.Count == 0)
		{
			var (emptyText, emptyKeyboard) = BuildEmptyFeedScreen(
				details, stats, category, catCode, noticeHtml);

			await CleanupCompanionFeedMessagesAsync(ctx, ct);
			await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, emptyText, emptyKeyboard, ct);
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, toast, ct: ct);
			return;
		}

		if (post is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Пост уже отправлен или удалён", true, ct);
			return;
		}

		var currentIndex = pageData.Page;
		var totalCount = pageData.TotalCount;
		var (htmlText, fallbackHtmlText, keyboard) = BuildFeedCard(
			post, stats, category, catCode, currentIndex, totalCount, previewFailed: false, noticeHtml, perms);

		int newCardId;
		IReadOnlyList<int> newCompanionIds = [];

		if (post.Media.Count == 0)
		{
			var sent = await ui.SendHtmlWithFallbackAsync(
				ctx.BotClient, ctx.ChatId, htmlText, fallbackHtmlText, keyboard, ct: ct);
			newCardId = sent.MessageId;
		}
		else if (post.Media.Count == 1 && EstimateTelegramPlainLength(htmlText) <= TelegramLimits.CaptionLength)
		{
			var singleRes = await ui.TrySendSingleMediaWithCaptionAsync(
				ctx.BotClient, ctx.ChatId, post.Media[0], htmlText, fallbackHtmlText, keyboard, ct);
			if (singleRes.Status == MediaCaptionSendStatus.Sent && singleRes.Message is not null)
			{
				newCardId = singleRes.Message.MessageId;
			}
			else if (singleRes.Status == MediaCaptionSendStatus.CaptionTooLong)
			{
				(newCardId, newCompanionIds) = await SendSeparateFeedMediaAndCardAsync(
					ctx, post, stats, category, catCode, currentIndex, totalCount,
					htmlText, fallbackHtmlText, keyboard, noticeHtml, perms, ct);
			}
			else
			{
				(htmlText, fallbackHtmlText, keyboard) = BuildFeedCard(
					post, stats, category, catCode, currentIndex, totalCount, previewFailed: true, noticeHtml, perms);
				var sent = await ui.SendHtmlWithFallbackAsync(
					ctx.BotClient, ctx.ChatId, htmlText, fallbackHtmlText, keyboard, ct: ct);
				newCardId = sent.MessageId;
			}
		}
		else
		{
			(newCardId, newCompanionIds) = await SendSeparateFeedMediaAndCardAsync(
				ctx, post, stats, category, catCode, currentIndex, totalCount,
				htmlText, fallbackHtmlText, keyboard, noticeHtml, perms, ct);
		}

		HashSet<int> newIds = [newCardId, .. newCompanionIds];
		List<int> toDelete = [];
		if (feedStore.TryTake(ctx.Bot.BotId, ctx.ChatId, out var oldFeed) && oldFeed is not null)
		{
			toDelete.AddRange(oldFeed.GetAllMessageIds());
		}

		toDelete.Add(ctx.MessageId);
		await ui.TryDeleteMessagesAsync(ctx.BotClient, ctx.ChatId, toDelete.Where(id => !newIds.Contains(id)), ct);
		feedStore.Set(ctx.Bot.BotId, ctx.ChatId, newCardId, newCompanionIds);

		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, toast, ct: ct);
	}

	private async Task<(int CardMessageId, IReadOnlyList<int> CompanionIds)> SendSeparateFeedMediaAndCardAsync(
		BotCallbackContext ctx,
		BotPostDetails post,
		BotScheduleQueueStats stats,
		BotPostListCategory category,
		string catCode,
		int currentIndex,
		int totalCount,
		string htmlText,
		string fallbackHtmlText,
		InlineKeyboardMarkup keyboard,
		string? noticeHtml,
		BotSchedulePermissions perms,
		CancellationToken ct
	)
	{
		var preview = await ui.TrySendMediaPreviewAsync(ctx.BotClient, ctx.ChatId, post.Media, ct);
		if (!preview.IsSuccess)
		{
			(htmlText, fallbackHtmlText, keyboard) = BuildFeedCard(
				post, stats, category, catCode, currentIndex, totalCount, previewFailed: true, noticeHtml, perms);
		}

		var sent = await ui.SendHtmlWithFallbackAsync(
			ctx.BotClient, ctx.ChatId, htmlText, fallbackHtmlText, keyboard, ct: ct);
		return (sent.MessageId, preview.MessageIds);
	}

	private async Task CleanupCompanionFeedMessagesAsync(BotCallbackContext ctx, CancellationToken ct)
	{
		if (feedStore.TryTake(ctx.Bot.BotId, ctx.ChatId, out var oldFeed) && oldFeed is not null)
		{
			await ui.TryDeleteMessagesAsync(
				ctx.BotClient,
				ctx.ChatId,
				oldFeed.GetAllMessageIds().Where(id => id != ctx.MessageId),
				ct);
		}
	}

	private async Task OpenPostAsync(
		BotCallbackContext ctx,
		Guid messageId,
		string catCode,
		int page,
		bool sendMediaPreview,
		string? toast,
		string? noticeHtml,
		CancellationToken ct
	)
	{
		var post = await storage.GetPostDetailsAsync(ctx.Bot.BotId, messageId, ct);
		if (post is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Пост не найден или уже удалён", true, ct);
			return;
		}

		var perms = ctx.Actor.GetSchedulePermissions(post.ScheduleId);
		if (perms is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Нет доступа к этому каналу", true, ct);
			return;
		}

		var previewFailed = false;
		if (sendMediaPreview && post.Media.Count > 0)
		{
			var preview = await ui.TrySendMediaPreviewAsync(ctx.BotClient, ctx.ChatId, post.Media, ct);
			previewFailed = !preview.IsSuccess;
		}

		await CleanupCompanionFeedMessagesAsync(ctx, ct);
		var (htmlText, fallbackHtmlText, keyboard) = BuildPostCard(post, catCode, page, previewFailed, perms, noticeHtml);

		if (sendMediaPreview && post.Media.Count > 0)
		{
			await ui.SendHtmlWithFallbackAsync(ctx.BotClient, ctx.ChatId, htmlText, fallbackHtmlText, keyboard, ct: ct);
		}
		else
		{
			await ui.EditHtmlWithFallbackAsync(
				ctx.BotClient, ctx.ChatId, ctx.MessageId, htmlText, fallbackHtmlText, keyboard, ct);
		}

		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, toast, ct: ct);
	}

	private async Task StartEditTextAsync(
		BotCallbackContext ctx,
		Guid messageId,
		string catCode,
		int page,
		bool isFeed,
		CancellationToken ct
	)
	{
		var post = await storage.GetPostDetailsAsync(ctx.Bot.BotId, messageId, ct);
		if (post is null || !post.IsEditable)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Пост нельзя редактировать", true, ct);
			return;
		}

		if (!ctx.Actor.HasSchedulePermission(post.ScheduleId, p => p.CanEditPostContent))
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для редактирования поста", true, ct);
			return;
		}

		var prompt = await ui.SendHtmlAsync(
			ctx.BotClient,
			ctx.ChatId,
			"✏️ Отправьте новый текст поста (поддерживается форматирование Telegram).\n"
			+ "Для отмены нажмите кнопку ниже:",
			BotNavigation.BuildCancelInputKeyboard(),
			ct: ct);

		var returnCallback = isFeed
			? BotNavigation.PostsFeed(post.ScheduleId, catCode, page)
			: BotNavigation.PostCard(messageId, catCode, page);

		stateStore.Set(
			ctx.Bot.BotId,
			ctx.ChatId,
			TextInputKey,
			post.ScheduleId,
			prompt.MessageId,
			returnCallback,
			new PostEditPayload(messageId, catCode, page, isFeed));

		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
	}

	private async Task ShowClearTextConfirmAsync(
		BotCallbackContext ctx,
		Guid messageId,
		string catCode,
		int page,
		bool isFeed,
		CancellationToken ct
	)
	{
		var post = await storage.GetPostDetailsAsync(ctx.Bot.BotId, messageId, ct);
		if (post is null || !post.IsEditable)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Пост нельзя редактировать", true, ct);
			return;
		}

		if (!ctx.Actor.HasSchedulePermission(post.ScheduleId, p => p.CanEditPostContent))
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для редактирования поста", true, ct);
			return;
		}

		if (post.Media.Count == 0)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id,
				"Нельзя очистить текст у поста без медиа", true, ct);
			return;
		}

		var cancelCallback = isFeed
			? BotNavigation.PostsFeed(post.ScheduleId, catCode, page)
			: BotNavigation.PostCard(messageId, catCode, page);

		var keyboard = BotNavigation.BuildConfirmKeyboard(
			PostCallback("cto", messageId, catCode, page, isFeed),
			cancelCallback,
			"🧹 Да, очистить текст",
			"⬅️ Отмена");

		await ui.EditHtmlAsync(
			ctx.BotClient,
			ctx.ChatId,
			ctx.MessageId,
			"⚠️ <b>Подтверждение</b>\n\nУдалить текст этого поста и оставить только медиа?",
			keyboard,
			ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
	}

	private async Task HandleClearTextAsync(
		BotCallbackContext ctx,
		Guid messageId,
		BotPostListCategory category,
		string catCode,
		int page,
		bool isFeed,
		CancellationToken ct
	)
	{
		var existing = await storage.GetPostDetailsAsync(ctx.Bot.BotId, messageId, ct);
		if (existing is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Пост не найден или уже удалён", true, ct);
			return;
		}

		if (!ctx.Actor.HasSchedulePermission(existing.ScheduleId, p => p.CanEditPostContent))
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для редактирования поста", true, ct);
			return;
		}

		var cleared = await storage.UpdatePostTextAsync(ctx.Bot.BotId, messageId, null, ct);
		if (!cleared)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id,
				"Не удалось очистить текст: пост без медиа или уже отправлен", true, ct);
			return;
		}

		if (isFeed)
		{
			var post = await storage.GetPostDetailsAsync(ctx.Bot.BotId, messageId, ct);
			if (post is not null)
			{
				await ShowPostFeedAsync(ctx, post.ScheduleId, category, catCode, page, toast: "Текст очищен",
					noticeHtml: null, ct);
				return;
			}
		}

		await OpenPostAsync(ctx, messageId, catCode, page, sendMediaPreview: false, toast: "Текст очищен",
			noticeHtml: null, ct);
	}

	private async Task StartEditTimeAsync(
		BotCallbackContext ctx,
		Guid messageId,
		string catCode,
		int page,
		bool isFeed,
		CancellationToken ct
	)
	{
		var post = await storage.GetPostDetailsAsync(ctx.Bot.BotId, messageId, ct);
		if (post is null || !post.IsEditable)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Пост нельзя редактировать", true, ct);
			return;
		}

		if (!ctx.Actor.HasSchedulePermission(post.ScheduleId, p => p.CanEditPostTime))
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для изменения времени поста", true, ct);
			return;
		}

		var tzLabel = BotScheduleTimeHelper.FormatTimeZoneLabel(post.TimeZoneId, timeProvider.GetUtcNow());
		var currentLocal = BotScheduleTimeHelper.FormatLocalDateTime(post.TimePosting, post.TimeZoneId);

		var prompt = await ui.SendHtmlAsync(
			ctx.BotClient,
			ctx.ChatId,
			$"🕒 Отправьте новую дату и время публикации (пояс канала: <b>{BotUiClient.Html(tzLabel)}</b>).\n"
			+ $"Сейчас: <code>{BotUiClient.Html(currentLocal)}</code>\n\n"
			+ "Примеры:\n"
			+ "• <code>25.12 18:30</code> или <code>25.12.2026 18:30</code>\n"
			+ "• <code>завтра 14:00</code> или <code>18:30</code>\n"
			+ "• <code>+30м</code> или <code>+2ч</code>",
			BotNavigation.BuildCancelInputKeyboard(),
			ct: ct);

		var returnCallback = isFeed
			? BotNavigation.PostsFeed(post.ScheduleId, catCode, page)
			: BotNavigation.PostCard(messageId, catCode, page);

		stateStore.Set(
			ctx.Bot.BotId,
			ctx.ChatId,
			TimeInputKey,
			post.ScheduleId,
			prompt.MessageId,
			returnCallback,
			new PostEditPayload(messageId, catCode, page, isFeed));

		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
	}

	private async Task StartEditMediaAsync(
		BotCallbackContext ctx,
		Guid messageId,
		string catCode,
		int page,
		bool isFeed,
		CancellationToken ct
	)
	{
		var post = await storage.GetPostDetailsAsync(ctx.Bot.BotId, messageId, ct);
		if (post is null || !post.IsEditable)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Пост нельзя редактировать", true, ct);
			return;
		}

		if (!ctx.Actor.HasSchedulePermission(post.ScheduleId, p => p.CanEditPostContent))
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для изменения медиа", true, ct);
			return;
		}

		var prompt = await ui.SendHtmlAsync(
			ctx.BotClient,
			ctx.ChatId,
			"🖼 Отправьте или перешлите новое фото, видео или альбом (до 10 файлов) — текущие медиа будут заменены.\n"
			+ "Для отмены нажмите кнопку ниже:",
			BotNavigation.BuildCancelInputKeyboard(),
			ct: ct);

		var returnCallback = isFeed
			? BotNavigation.PostsFeed(post.ScheduleId, catCode, page)
			: BotNavigation.PostCard(messageId, catCode, page);

		stateStore.Set(
			ctx.Bot.BotId,
			ctx.ChatId,
			MediaInputKey,
			post.ScheduleId,
			prompt.MessageId,
			returnCallback,
			new PostEditPayload(messageId, catCode, page, isFeed));

		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
	}

	private async Task ShowClearMediaConfirmAsync(
		BotCallbackContext ctx,
		Guid messageId,
		string catCode,
		int page,
		bool isFeed,
		CancellationToken ct
	)
	{
		var post = await storage.GetPostDetailsAsync(ctx.Bot.BotId, messageId, ct);
		if (post is null || !post.IsEditable)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Пост нельзя редактировать", true, ct);
			return;
		}

		if (!ctx.Actor.HasSchedulePermission(post.ScheduleId, p => p.CanEditPostContent))
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для изменения медиа", true, ct);
			return;
		}

		if (string.IsNullOrWhiteSpace(post.TextMessage))
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id,
				"Нельзя убрать медиа у поста без текста", true, ct);
			return;
		}

		var cancelCallback = isFeed
			? BotNavigation.PostsFeed(post.ScheduleId, catCode, page)
			: BotNavigation.PostCard(messageId, catCode, page);

		var keyboard = BotNavigation.BuildConfirmKeyboard(
			PostCallback("cmo", messageId, catCode, page, isFeed),
			cancelCallback,
			"🗑 Да, убрать медиа",
			"⬅️ Отмена");

		await ui.EditHtmlAsync(
			ctx.BotClient,
			ctx.ChatId,
			ctx.MessageId,
			"⚠️ <b>Подтверждение</b>\n\nУдалить все медиафайлы этого поста и оставить только текст?",
			keyboard,
			ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
	}

	private async Task HandleClearMediaAsync(
		BotCallbackContext ctx,
		Guid messageId,
		BotPostListCategory category,
		string catCode,
		int page,
		bool isFeed,
		CancellationToken ct
	)
	{
		var existing = await storage.GetPostDetailsAsync(ctx.Bot.BotId, messageId, ct);
		if (existing is null)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Пост не найден или уже удалён", true, ct);
			return;
		}

		if (!ctx.Actor.HasSchedulePermission(existing.ScheduleId, p => p.CanEditPostContent))
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для изменения медиа", true, ct);
			return;
		}

		var cleared = await storage.ReplacePostMediaAsync(ctx.Bot.BotId, messageId, [], ct);
		if (!cleared)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id,
				"Не удалось убрать медиа: пост без текста или уже отправлен", true, ct);
			return;
		}

		if (isFeed)
		{
			var post = await storage.GetPostDetailsAsync(ctx.Bot.BotId, messageId, ct);
			if (post is not null)
			{
				await ShowPostFeedAsync(ctx, post.ScheduleId, category, catCode, page, toast: "Медиа удалены",
					noticeHtml: null, ct);
				return;
			}
		}

		await OpenPostAsync(ctx, messageId, catCode, page, sendMediaPreview: false, toast: "Медиа удалены",
			noticeHtml: null, ct);
	}

	private async Task HandleApprovePostAsync(
		BotCallbackContext ctx,
		Guid messageId,
		BotPostListCategory category,
		string catCode,
		int page,
		bool isFeed,
		CancellationToken ct
	)
	{
		var initial = await storage.GetPostDetailsAsync(ctx.Bot.BotId, messageId, ct);
		if (initial is null || initial.State != BotPostState.AwaitingApproval)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id,
				"Пост уже одобрен, отправлен или удалён", true, ct);
			return;
		}

		if (!ctx.Actor.HasSchedulePermission(initial.ScheduleId, p => p.CanApprovePosts))
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для одобрения модерации", true, ct);
			return;
		}

		var outcome = await storage.ExecuteInScheduleLockAsync(initial.ScheduleId, async innerCt =>
		{
			var post = await storage.GetPostDetailsAsync(ctx.Bot.BotId, messageId, innerCt);
			if (post is null || post.State != BotPostState.AwaitingApproval)
			{
				return SlotActionOutcome.Unavailable();
			}

			var now = timeProvider.GetUtcNow();
			DateTimeOffset? newTime = null;
			if (post.TimePosting <= now.Add(OverdueMargin))
			{
				var scheduleTime = await storage.GetScheduleTimeAsync(post.ScheduleId, innerCt);
				if (scheduleTime.Count == 0 || scheduleTime.Values.All(times => times.Count == 0))
				{
					return SlotActionOutcome.NoScheduleTime(post.ScheduleName);
				}

				var occupied = await storage.GetOccupiedTimesAsync(
					post.ScheduleId, now.AddMinutes(-post.TimeJitterMinutes), innerCt);
				newTime = inboxModule.FindNearestFreeSlot(
					scheduleTime, occupied, now.Add(OverdueMargin), post.TimeJitterMinutes);
				if (newTime is null)
				{
					return SlotActionOutcome.NoFreeSlots(post.ScheduleName);
				}
			}

			var approved = await storage.ApprovePostAsync(ctx.Bot.BotId, messageId, newTime, innerCt);
			return approved
				? SlotActionOutcome.Success(newTime, post.TimeZoneId)
				: SlotActionOutcome.Unavailable();
		}, ct);

		switch (outcome.Status)
		{
			case SlotActionStatus.Unavailable:
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id,
					"Пост уже одобрен, отправлен или удалён", true, ct);
				return;
			case SlotActionStatus.NoScheduleTime:
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id,
					$"Пост просрочен, а в расписании «{outcome.ScheduleName}» не настроено время публикаций",
					true, ct);
				return;
			case SlotActionStatus.NoFreeSlots:
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id,
					$"Пост просрочен, и в расписании «{outcome.ScheduleName}» не найдено свободных слотов",
					true, ct);
				return;
			case SlotActionStatus.Success:
			{
				string? notice = null;
				if (outcome.NewTime is { } rescheduled)
				{
					var formatted = BotScheduleTimeHelper.FormatLocalDateTime(rescheduled, outcome.TimeZoneId);
					notice = $"✅ Пост одобрен и перенесён на {BotUiClient.Html(formatted)}.";
				}
				else
				{
					notice = "✅ Пост одобрен и готов к отправке.";
				}

				if (isFeed)
				{
					await ShowPostFeedAsync(ctx, initial.ScheduleId, category, catCode, page,
						toast: "Пост одобрен", noticeHtml: notice, ct);
					return;
				}

				await OpenPostAsync(ctx, messageId, catCode, page, sendMediaPreview: false, toast: "Пост одобрен",
					noticeHtml: notice, ct);
				return;
			}
		}
	}

	private async Task HandleRetryToSlotAsync(
		BotCallbackContext ctx,
		Guid messageId,
		BotPostListCategory category,
		string catCode,
		int page,
		bool isFeed,
		CancellationToken ct
	)
	{
		var initial = await storage.GetPostDetailsAsync(ctx.Bot.BotId, messageId, ct);
		if (initial is null || initial.State != BotPostState.Error)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id,
				"Пост не найден или уже не в статусе ошибки", true, ct);
			return;
		}

		if (!ctx.Actor.HasSchedulePermission(initial.ScheduleId, p => p.CanEditPostTime))
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для изменения времени поста", true, ct);
			return;
		}

		var outcome = await storage.ExecuteInScheduleLockAsync(initial.ScheduleId, async innerCt =>
		{
			var post = await storage.GetPostDetailsAsync(ctx.Bot.BotId, messageId, innerCt);
			if (post is null || post.State != BotPostState.Error)
			{
				return SlotActionOutcome.Unavailable();
			}

			var scheduleTime = await storage.GetScheduleTimeAsync(post.ScheduleId, innerCt);
			if (scheduleTime.Count == 0 || scheduleTime.Values.All(times => times.Count == 0))
			{
				return SlotActionOutcome.NoScheduleTime(post.ScheduleName);
			}

			var now = timeProvider.GetUtcNow();
			var occupied = await storage.GetOccupiedTimesAsync(
				post.ScheduleId, now.AddMinutes(-post.TimeJitterMinutes), innerCt);
			var slot = inboxModule.FindNearestFreeSlot(
				scheduleTime, occupied, now.Add(OverdueMargin), post.TimeJitterMinutes);
			if (slot is null)
			{
				return SlotActionOutcome.NoFreeSlots(post.ScheduleName);
			}

			var retried = await storage.RetryPostAsync(
				ctx.Bot.BotId, messageId, slot.Value, immediate: false, innerCt);
			return retried
				? SlotActionOutcome.Success(slot.Value, post.TimeZoneId)
				: SlotActionOutcome.Unavailable();
		}, ct);

		switch (outcome.Status)
		{
			case SlotActionStatus.Unavailable:
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id,
					"Пост не найден или уже не в статусе ошибки", true, ct);
				return;
			case SlotActionStatus.NoScheduleTime:
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id,
					$"В расписании «{outcome.ScheduleName}» не настроено время публикаций", true, ct);
				return;
			case SlotActionStatus.NoFreeSlots:
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id,
					$"В расписании «{outcome.ScheduleName}» не найдено свободных слотов", true, ct);
				return;
			case SlotActionStatus.Success:
			{
				var formatted = BotScheduleTimeHelper.FormatLocalDateTime(
					outcome.NewTime!.Value, outcome.TimeZoneId);
				var notice = $"✅ Пост возвращён в очередь на {BotUiClient.Html(formatted)}.";
				if (isFeed)
				{
					await ShowPostFeedAsync(ctx, initial.ScheduleId, category, catCode, page,
						toast: "Пост возвращён в очередь", noticeHtml: notice, ct);
					return;
				}

				await OpenPostAsync(ctx, messageId, catCode == "e" ? "p" : catCode, 0,
					sendMediaPreview: false, toast: "Пост возвращён в очередь", noticeHtml: notice, ct);
				return;
			}
		}
	}

	private async Task HandleRetryNowAsync(
		BotCallbackContext ctx,
		Guid messageId,
		string catCode,
		int page,
		bool isFeed,
		CancellationToken ct
	)
	{
		var post = await storage.GetPostDetailsAsync(ctx.Bot.BotId, messageId, ct);
		if (post is null || post.State != BotPostState.Error)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id,
				"Пост не найден или уже не в статусе ошибки", true, ct);
			return;
		}

		if (!ctx.Actor.HasSchedulePermission(post.ScheduleId, p => p.CanPublishNow))
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для немедленной отправки", true, ct);
			return;
		}

		if (!post.ScheduleIsActive)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id,
				"Сначала включите канал", true, ct);
			return;
		}

		var retried = await storage.RetryPostAsync(
			ctx.Bot.BotId, messageId, timeProvider.GetUtcNow().AddSeconds(-1), immediate: true, ct);
		if (!retried)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id,
				"Не удалось повторно отправить пост", true, ct);
			return;
		}

		backgroundJobClient.Enqueue<SenderWorker>(w => w.SendMessageAsync(messageId));
		if (isFeed)
		{
			await CleanupCompanionFeedMessagesAsync(ctx, ct);
		}

		await ui.EditHtmlAsync(
			ctx.BotClient,
			ctx.ChatId,
			ctx.MessageId,
			"⚡ Пост отправляется повторно…",
			BuildAfterSendKeyboard(post, catCode, page, isFeed),
			ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Пост отправляется", ct: ct);
	}

	private async Task HandleSendNowAsync(
		BotCallbackContext ctx,
		Guid messageId,
		string catCode,
		int page,
		bool isFeed,
		CancellationToken ct
	)
	{
		var post = await storage.GetPostDetailsAsync(ctx.Bot.BotId, messageId, ct);
		if (post is not null && !ctx.Actor.HasSchedulePermission(post.ScheduleId, p => p.CanPublishNow))
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для немедленной отправки", true, ct);
			return;
		}

		var prepared = await storage.PrepareMessageForImmediateSendAsync(
			ctx.Bot.BotId,
			messageId,
			timeProvider.GetUtcNow().AddSeconds(-1),
			ct);

		if (!prepared)
		{
			await ui.AnswerCallbackAsync(
				ctx.BotClient,
				ctx.Callback.Id,
				"Пост уже отправлен, удалён или расписание на паузе",
				true,
				ct);
			return;
		}

		backgroundJobClient.Enqueue<SenderWorker>(w => w.SendMessageAsync(messageId));
		if (isFeed)
		{
			await CleanupCompanionFeedMessagesAsync(ctx, ct);
		}

		var markup = post is not null
			? BuildAfterSendKeyboard(post, catCode, page, isFeed)
			: null;

		await ui.EditHtmlAsync(
			ctx.BotClient,
			ctx.ChatId,
			ctx.MessageId,
			"⚡ Пост отправляется в канал…",
			markup,
			ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Пост отправляется", ct: ct);
	}

	private async Task ShowDeleteConfirmAsync(
		BotCallbackContext ctx,
		Guid messageId,
		string catCode,
		int page,
		bool isFeed,
		CancellationToken ct
	)
	{
		var post = await storage.GetPostDetailsAsync(ctx.Bot.BotId, messageId, ct);
		if (post is null || !post.IsEditable)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Пост уже отправлен или удалён", true, ct);
			return;
		}

		if (!ctx.Actor.HasSchedulePermission(post.ScheduleId, p => p.CanDeletePosts))
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для удаления постов", true, ct);
			return;
		}

		var localTime = BotScheduleTimeHelper.FormatLocalDateTime(post.TimePosting, post.TimeZoneId);
		var cancelCallback = isFeed
			? BotNavigation.PostsFeed(post.ScheduleId, catCode, page)
			: BotNavigation.PostCard(messageId, catCode, page);

		var keyboard = BotNavigation.BuildConfirmKeyboard(
			PostCallback("do", messageId, catCode, page, isFeed),
			cancelCallback,
			"🗑 Да, удалить",
			"⬅️ Отмена");

		await ui.EditHtmlAsync(
			ctx.BotClient,
			ctx.ChatId,
			ctx.MessageId,
			$"⚠️ <b>Подтверждение удаления</b>\n\nУдалить пост на <b>{BotUiClient.Html(localTime)}</b> из очереди?",
			keyboard,
			ct);
		await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
	}

	private async Task HandleDeletePostAsync(
		BotCallbackContext ctx,
		Guid messageId,
		BotPostListCategory category,
		string catCode,
		int page,
		bool isFeed,
		CancellationToken ct
	)
	{
		var post = await storage.GetPostDetailsAsync(ctx.Bot.BotId, messageId, ct);
		if (post is null || !post.IsEditable)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Пост уже отправлен или удалён", true, ct);
			return;
		}

		if (!ctx.Actor.HasSchedulePermission(post.ScheduleId, p => p.CanDeletePosts))
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для удаления постов", true, ct);
			return;
		}

		var deleted = await storage.DeleteEditableMessageAsync(ctx.Bot.BotId, messageId, ct);
		if (!deleted)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Пост уже отправлен или удалён", true, ct);
			return;
		}

		if (isFeed)
		{
			await ShowPostFeedAsync(ctx, post.ScheduleId, category, catCode, page, toast: "Пост удалён",
				noticeHtml: null, ct);
			return;
		}

		await ShowPostsListAsync(ctx, post.ScheduleId, category, catCode, page, toast: "Пост удалён", ct);
	}

	private static (string HtmlText, string FallbackHtmlText, InlineKeyboardMarkup Keyboard) BuildPostCard(
		BotPostDetails post,
		string catCode,
		int page,
		bool previewFailed,
		BotSchedulePermissions perms,
		string? noticeHtml = null
	)
	{
		var title = $"📄 <b>Пост — {BotUiClient.Html(post.ScheduleName)}</b>";
		var (htmlText, fallbackHtmlText) = BuildPostCardText(post, title, previewFailed, noticeHtml);

		List<InlineKeyboardButton[]> rows = [];
		if (post.IsEditable)
		{
			BuildEditableActionRows(rows, post, catCode, page, isFeed: false, previewFailed, perms);
		}

		rows.Add(BotNavigation.NavRow("⬅️ К списку", BotNavigation.PostsList(post.ScheduleId, catCode, page)));
		return (htmlText, fallbackHtmlText, new InlineKeyboardMarkup(rows));
	}

	private static (string HtmlText, string FallbackHtmlText, InlineKeyboardMarkup Keyboard) BuildFeedCard(
		BotPostDetails post,
		BotScheduleQueueStats stats,
		BotPostListCategory category,
		string catCode,
		int index,
		int totalCount,
		bool previewFailed,
		string? noticeHtml,
		BotSchedulePermissions perms
	)
	{
		var title = $"📄 <b>Пост {index + 1}/{totalCount} — {BotUiClient.Html(post.ScheduleName)}</b>";
		var (htmlText, fallbackHtmlText) = BuildPostCardText(post, title, previewFailed, noticeHtml);

		List<InlineKeyboardButton[]> rows = [];
		if (totalCount > 1)
		{
			List<InlineKeyboardButton> pager = [];
			if (index > 0)
			{
				pager.Add(InlineKeyboardButton.WithCallbackData(
					"◀️",
					BotNavigation.PostsFeed(post.ScheduleId, catCode, index - 1)));
			}

			pager.Add(InlineKeyboardButton.WithCallbackData(
				$"{index + 1}/{totalCount}",
				BotCallbackCodec.Noop));

			if (index < totalCount - 1)
			{
				pager.Add(InlineKeyboardButton.WithCallbackData(
					"▶️",
					BotNavigation.PostsFeed(post.ScheduleId, catCode, index + 1)));
			}

			rows.Add([.. pager]);
		}

		if (stats.AwaitingApprovalCount > 0 || stats.ErrorCount > 0 || category != BotPostListCategory.Planned)
		{
			rows.Add(BuildCategoryTabsRow(
				stats,
				category,
				targetCat => BotNavigation.PostsFeed(post.ScheduleId, targetCat, 0)));
		}

		if (post.IsEditable)
		{
			BuildEditableActionRows(rows, post, catCode, index, isFeed: true, previewFailed, perms);
		}

		rows.Add([
			InlineKeyboardButton.WithCallbackData(
				"📋 Списком",
				BotNavigation.PostsList(post.ScheduleId, catCode, index / PageSize)),
			InlineKeyboardButton.WithCallbackData(
				"🔄 Обновить",
				BotNavigation.PostsFeed(post.ScheduleId, catCode, index))
		]);
		rows.Add(BotNavigation.NavRow("⬅️ Очередь", BotNavigation.QueueOpen(post.ScheduleId)));

		return (htmlText, fallbackHtmlText, new InlineKeyboardMarkup(rows));
	}

	private static (string HtmlText, InlineKeyboardMarkup Keyboard) BuildEmptyFeedScreen(
		BotScheduleDetails details,
		BotScheduleQueueStats stats,
		BotPostListCategory category,
		string catCode,
		string? noticeHtml
	)
	{
		var sb = new StringBuilder();
		var titlePrefix = category switch
		{
			BotPostListCategory.Planned => "🖼 <b>Лента постов",
			BotPostListCategory.Moderation => "🕒 <b>На модерации",
			BotPostListCategory.Error => "⚠️ <b>Посты с ошибкой",
			_ => "🖼 <b>Лента постов"
		};

		sb.Append(titlePrefix)
			.Append(" — ")
			.Append(BotUiClient.Html(details.Name))
			.AppendLine("</b>");
		sb.AppendLine();
		sb.Append(category switch
		{
			BotPostListCategory.Planned => "В очереди пока нет запланированных постов.",
			BotPostListCategory.Moderation => "Нет постов, ожидающих модерации.",
			BotPostListCategory.Error => "Нет постов с ошибкой отправки.",
			_ => "Постов не найдено."
		});

		if (!string.IsNullOrWhiteSpace(noticeHtml))
		{
			sb.AppendLine().AppendLine().Append(noticeHtml);
		}

		List<InlineKeyboardButton[]> rows = [];
		if (stats.AwaitingApprovalCount > 0 || stats.ErrorCount > 0 || category != BotPostListCategory.Planned)
		{
			rows.Add(BuildCategoryTabsRow(
				stats,
				category,
				targetCat => BotNavigation.PostsFeed(details.Id, targetCat, 0)));
		}

		rows.Add([
			InlineKeyboardButton.WithCallbackData(
				"📋 Списком",
				BotNavigation.PostsList(details.Id, catCode, 0)),
			InlineKeyboardButton.WithCallbackData(
				"🔄 Обновить",
				BotNavigation.PostsFeed(details.Id, catCode, 0))
		]);
		rows.Add(BotNavigation.NavRow("⬅️ Очередь", BotNavigation.QueueOpen(details.Id)));

		return (sb.ToString().TrimEnd(), new InlineKeyboardMarkup(rows));
	}

	private static (string HtmlText, string FallbackHtmlText) BuildPostCardText(
		BotPostDetails post,
		string titleHtml,
		bool previewFailed,
		string? noticeHtml
	)
	{
		var stateLabel = post.State switch
		{
			BotPostState.Planned => "🕒 Запланирован",
			BotPostState.InHandle => "⏳ В обработке к отправке",
			BotPostState.AwaitingApproval => "🕒 На модерации",
			BotPostState.Error => "⚠️ Ошибка отправки",
			BotPostState.Sent => "✅ Отправлен",
			_ => "ℹ️ Статус изменён"
		};

		var timeStr = BotScheduleTimeHelper.FormatLocalDateTime(post.TimePosting, post.TimeZoneId);
		var mediaSummary = FormatMediaSummary(post.Media);

		var header = new StringBuilder();
		header.Append(titleHtml)
			.Append(" (<code>")
			.Append(BotUiClient.Html(post.ChannelName))
			.AppendLine("</code>)");
		header.Append("Статус: ").AppendLine(stateLabel);
		header.Append("🕒 ").AppendLine(BotUiClient.Html(timeStr));
		header.Append("📎 Медиа: ").AppendLine(mediaSummary);

		if (post.State == BotPostState.Error && !string.IsNullOrWhiteSpace(post.SendError))
		{
			header.Append("⚠️ Причина: <i>").Append(BotUiClient.Html(post.SendError)).AppendLine("</i>");
		}

		if (post.SignatureEnabled && !string.IsNullOrWhiteSpace(post.SignatureFooter))
		{
			header.AppendLine("✍️ Подпись канала будет добавлена при публикации.");
		}

		var body = post.TextMessage;
		var length = body?.Length ?? 0;
		if (post.TranslationStatus == MessageTranslationStatus.Ready)
		{
			var combined = PostSignatureComposer.ComposeTranslated(body, post.TranslatedText,
				post.TranslationSeparator, post.SignatureEnabled ? post.SignatureFooter : null);
			var translatedLength = PostSignatureComposer.TextLength(combined);
			if (translatedLength <= TelegramLimits.MessageLength || post.State == BotPostState.Sent)
			{
				body = PostSignatureComposer.ComposeTranslated(body, post.TranslatedText, post.TranslationSeparator, null);
				length = translatedLength;
			}
			else
				header.AppendLine("⚠️ Текст с переводом длиннее 4096 символов. Выйдет оригинал.");
		}
		else if (post.TranslationStatus == MessageTranslationStatus.Pending)
			header.AppendLine("Перевод готовится…");
		else if (post.TranslationStatus == MessageTranslationStatus.Failed)
			header.AppendLine("⚠️ Не удалось получить перевод.");

		if (post.Media.Count > 0 && length > TelegramLimits.CaptionLength)
		{
			header.AppendLine("ℹ️ Текст длиннее 1024 симв. — уйдёт отдельным сообщением после медиа.");
		}

		if (previewFailed)
		{
			header.AppendLine("⚠️ Не удалось загрузить превью медиа.");
		}

		header.AppendLine();

		var footer = new StringBuilder();
		if (!string.IsNullOrWhiteSpace(noticeHtml))
		{
			footer.AppendLine().AppendLine().Append(noticeHtml);
		}

		string primaryBody;
		string fallbackBody;
		if (string.IsNullOrWhiteSpace(body))
		{
			primaryBody = "<i>(текст отсутствует)</i>";
			fallbackBody = primaryBody;
		}
		else if (body.Length <= MaxBodyInCard)
		{
			primaryBody = $"<blockquote>{body}</blockquote>";
			var plain = Truncate(TelegramHtmlToText.Convert(body), MaxBodyInCard);
			fallbackBody = $"<blockquote>{BotUiClient.Html(plain)}</blockquote>";
		}
		else
		{
			var plain = Truncate(TelegramHtmlToText.Convert(body), MaxBodyInCard);
			primaryBody = $"<blockquote>{BotUiClient.Html(plain)}</blockquote>\n"
			              + $"<i>(текст сокращён для предпросмотра, всего {body.Length} симв.)</i>";
			fallbackBody = primaryBody;
		}

		return (header + primaryBody + footer, header + fallbackBody + footer);
	}

	private static void BuildEditableActionRows(
		List<InlineKeyboardButton[]> rows,
		BotPostDetails post,
		string catCode,
		int page,
		bool isFeed,
		bool previewFailed,
		BotSchedulePermissions perms
	)
	{
		var hasText = !string.IsNullOrWhiteSpace(post.TextMessage);
		var hasMedia = post.Media.Count > 0;

		if (perms.CanEditPostContent)
		{
			List<InlineKeyboardButton> textRow =
			[
				InlineKeyboardButton.WithCallbackData(
					"✏️ Изменить текст",
					PostCallback("et", post.Id, catCode, page, isFeed))
			];
			if (hasText && hasMedia)
			{
				textRow.Add(InlineKeyboardButton.WithCallbackData(
					"🧹 Очистить текст",
					PostCallback("cta", post.Id, catCode, page, isFeed)));
			}

			rows.Add([.. textRow]);

			List<InlineKeyboardButton> mediaRow =
			[
				InlineKeyboardButton.WithCallbackData(
					"🖼 Заменить медиа",
					PostCallback("ep", post.Id, catCode, page, isFeed))
			];
			if (hasMedia && hasText)
			{
				mediaRow.Add(InlineKeyboardButton.WithCallbackData(
					"🗑 Убрать медиа",
					PostCallback("cma", post.Id, catCode, page, isFeed)));
			}

			rows.Add([.. mediaRow]);
		}

		List<InlineKeyboardButton> timeRow = [];
		if (perms.CanEditPostTime)
		{
			timeRow.Add(InlineKeyboardButton.WithCallbackData(
				"🕒 Изменить время",
				PostCallback("ed", post.Id, catCode, page, isFeed)));
		}

		if (!isFeed && hasMedia)
		{
			timeRow.Add(InlineKeyboardButton.WithCallbackData(
				"👁 Показать медиа",
				BotNavigation.PostView(post.Id, catCode, page)));
		}
		else if (isFeed && previewFailed && hasMedia)
		{
			timeRow.Add(InlineKeyboardButton.WithCallbackData(
				"🔄 Показать медиа",
				BotNavigation.PostsFeed(post.ScheduleId, catCode, page)));
		}

		if (timeRow.Count > 0)
		{
			rows.Add([.. timeRow]);
		}

		switch (post.State)
		{
			case BotPostState.AwaitingApproval:
			{
				List<InlineKeyboardButton> modRow = [];
				if (perms.CanApprovePosts)
				{
					modRow.Add(InlineKeyboardButton.WithCallbackData(
						"✅ Одобрить",
						PostCallback("ap", post.Id, catCode, page, isFeed)));
				}

				if (perms.CanDeletePosts)
				{
					modRow.Add(InlineKeyboardButton.WithCallbackData(
						"🗑 Удалить",
						PostCallback("da", post.Id, catCode, page, isFeed)));
				}

				if (modRow.Count > 0)
				{
					rows.Add([.. modRow]);
				}

				break;
			}
			case BotPostState.Error:
			{
				List<InlineKeyboardButton> retryRow = [];
				if (perms.CanEditPostTime)
				{
					retryRow.Add(InlineKeyboardButton.WithCallbackData(
						"🔁 В ближайший слот",
						PostCallback("rs", post.Id, catCode, page, isFeed)));
				}

				if (post.ScheduleIsActive && perms.CanPublishNow)
				{
					retryRow.Add(InlineKeyboardButton.WithCallbackData(
						"⚡ Отправить сейчас",
						PostCallback("rn", post.Id, catCode, page, isFeed)));
				}

				if (retryRow.Count > 0)
				{
					rows.Add([.. retryRow]);
				}

				if (perms.CanDeletePosts)
				{
					rows.Add([
						InlineKeyboardButton.WithCallbackData(
							"🗑 Удалить",
							PostCallback("da", post.Id, catCode, page, isFeed))
					]);
				}

				break;
			}
			default:
			{
				List<InlineKeyboardButton> actionRow = [];
				if (post.State == BotPostState.Planned && post.ScheduleIsActive && perms.CanPublishNow)
				{
					actionRow.Add(InlineKeyboardButton.WithCallbackData(
						"⚡ Опубликовать сейчас",
						PostCallback("sn", post.Id, catCode, page, isFeed)));
				}

				if (perms.CanDeletePosts)
				{
					actionRow.Add(InlineKeyboardButton.WithCallbackData(
						"🗑 Удалить",
						PostCallback("da", post.Id, catCode, page, isFeed)));
				}

				if (actionRow.Count > 0)
				{
					rows.Add([.. actionRow]);
				}

				break;
			}
		}
	}

	private static InlineKeyboardButton[] BuildCategoryTabsRow(
		BotScheduleQueueStats stats,
		BotPostListCategory category,
		Func<string, string> callbackFactory
	)
	{
		List<InlineKeyboardButton> tabs =
		[
			InlineKeyboardButton.WithCallbackData(
				TabLabel("📋", stats.PlannedCount, category == BotPostListCategory.Planned),
				callbackFactory("p"))
		];

		if (stats.AwaitingApprovalCount > 0 || category == BotPostListCategory.Moderation)
		{
			tabs.Add(InlineKeyboardButton.WithCallbackData(
				TabLabel("🕒 Мод.", stats.AwaitingApprovalCount, category == BotPostListCategory.Moderation),
				callbackFactory("m")));
		}

		if (stats.ErrorCount > 0 || category == BotPostListCategory.Error)
		{
			tabs.Add(InlineKeyboardButton.WithCallbackData(
				TabLabel("⚠️ Ошибки", stats.ErrorCount, category == BotPostListCategory.Error),
				callbackFactory("e")));
		}

		return [.. tabs];
	}

	private static InlineKeyboardMarkup BuildAfterSendKeyboard(
		BotPostDetails post,
		string catCode,
		int page,
		bool isFeed
	) =>
		isFeed
			? new InlineKeyboardMarkup([
				[
					InlineKeyboardButton.WithCallbackData(
						"▶️ Следующий пост",
						BotNavigation.PostsFeed(post.ScheduleId, catCode, page)),
					InlineKeyboardButton.WithCallbackData(
						"📋 К списку",
						BotNavigation.PostsList(post.ScheduleId, catCode, page / PageSize))
				],
				BotNavigation.NavRow("⬅️ Очередь", BotNavigation.QueueOpen(post.ScheduleId))
			])
			: new InlineKeyboardMarkup([
				BotNavigation.NavRow("⬅️ К списку", BotNavigation.PostsList(post.ScheduleId, catCode, page))
			]);

	private InlineKeyboardMarkup BuildPostResultKeyboard(
		PostEditPayload payload,
		Guid? scheduleId,
		bool openWithPreview
	)
	{
		if (payload.IsFeed && scheduleId is { } feedScheduleId)
		{
			return new InlineKeyboardMarkup([
				[
					InlineKeyboardButton.WithCallbackData(
						"🖼 К ленте",
						BotNavigation.PostsFeed(feedScheduleId, payload.CategoryCode, payload.Page)),
					InlineKeyboardButton.WithCallbackData(
						"📋 К списку",
						BotNavigation.PostsList(feedScheduleId, payload.CategoryCode, payload.Page / PageSize))
				]
			]);
		}

		var postCallback = openWithPreview
			? BotNavigation.PostView(payload.MessageId, payload.CategoryCode, payload.Page)
			: BotNavigation.PostCard(payload.MessageId, payload.CategoryCode, payload.Page);

		List<InlineKeyboardButton[]> rows = [];
		if (scheduleId is { } schId)
		{
			rows.Add([
				InlineKeyboardButton.WithCallbackData("📄 К посту", postCallback),
				InlineKeyboardButton.WithCallbackData(
					"📋 К списку",
					BotNavigation.PostsList(schId, payload.CategoryCode, payload.Page))
			]);
		}
		else
		{
			rows.Add([InlineKeyboardButton.WithCallbackData("📄 К посту", postCallback)]);
		}

		return new InlineKeyboardMarkup(rows);
	}

	private async Task RePromptValidationErrorAsync(
		ITelegramBotClient botClient,
		Guid botId,
		long chatId,
		BotConversationState currentState,
		string htmlError,
		CancellationToken ct
	)
	{
		await ClearPromptMarkupAsync(botClient, chatId, currentState.PromptMessageId, ct);

		var newPrompt = await ui.SendHtmlAsync(
			botClient,
			chatId,
			htmlError,
			BotNavigation.BuildCancelInputKeyboard(),
			ct: ct);

		stateStore.Set(
			botId,
			chatId,
			currentState.InputKey,
			currentState.ScheduleId,
			newPrompt.MessageId,
			currentState.ReturnCallbackData,
			currentState.Payload);
	}

	private async Task ClearPromptMarkupAsync(
		ITelegramBotClient botClient,
		long chatId,
		int? promptMessageId,
		CancellationToken ct
	)
	{
		if (promptMessageId is { } id)
		{
			await ui.ClearMarkupAsync(botClient, chatId, id, ct);
		}
	}

	private static string PostCallback(
		string action,
		Guid messageId,
		string catCode,
		int page,
		bool isFeed = false
	) =>
		isFeed
			? BotCallbackCodec.Build(
				BotNavigation.PostsRoute,
				action,
				BotCallbackCodec.EncodeGuid(messageId),
				catCode,
				page.ToString(CultureInfo.InvariantCulture),
				"f")
			: BotCallbackCodec.Build(
				BotNavigation.PostsRoute,
				action,
				BotCallbackCodec.EncodeGuid(messageId),
				catCode,
				page.ToString(CultureInfo.InvariantCulture));

	private static (BotPostListCategory Category, string Code) ParseCategory(string? raw) => raw switch
	{
		"m" => (BotPostListCategory.Moderation, "m"),
		"e" => (BotPostListCategory.Error, "e"),
		_ => (BotPostListCategory.Planned, "p")
	};

	private static string TabLabel(string title, int count, bool isActive) =>
		isActive ? $"✅ {title} ({count})" : $"{title} ({count})";

	private static string FormatMediaBadge(int photoCount, int videoCount)
	{
		if (photoCount == 0 && videoCount == 0)
		{
			return "📝";
		}

		List<string> parts = [];
		if (photoCount > 0)
		{
			parts.Add(photoCount == 1 ? "🖼" : $"🖼×{photoCount}");
		}

		if (videoCount > 0)
		{
			parts.Add(videoCount == 1 ? "🎬" : $"🎬×{videoCount}");
		}

		return string.Join(' ', parts);
	}

	private static string FormatCompactMediaIcon(int photoCount, int videoCount)
	{
		if (photoCount > 0 && videoCount > 0)
		{
			return "🖼🎬";
		}

		if (photoCount > 0)
		{
			return "🖼";
		}

		return videoCount > 0 ? "🎬" : "📝";
	}

	private static string FormatMediaSummary(IReadOnlyList<BotPostMediaView> media)
	{
		if (media.Count == 0)
		{
			return "нет";
		}

		var photos = media.Count(x => !x.IsVideo);
		var videos = media.Count - photos;
		List<string> parts = [];
		if (photos > 0)
		{
			parts.Add($"🖼 {photos} фото");
		}

		if (videos > 0)
		{
			parts.Add($"🎬 {videos} видео");
		}

		return string.Join(", ", parts);
	}

	private static string Truncate(string text, int maxLength)
	{
		if (string.IsNullOrEmpty(text))
		{
			return string.Empty;
		}

		var singleLine = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
		if (singleLine.Length <= maxLength)
		{
			return singleLine;
		}

		return string.Concat(singleLine.AsSpan(0, maxLength - 1), "…");
	}

	private static int EstimateTelegramPlainLength(string html) =>
		WebUtility.HtmlDecode(HtmlTagRegex().Replace(html, string.Empty)).Length;

	[GeneratedRegex("<[^<>]*>")]
	private static partial Regex HtmlTagRegex();

	private sealed record PostEditPayload(Guid MessageId, string CategoryCode, int Page, bool IsFeed = false);

	private enum SlotActionStatus
	{
		Success,
		Unavailable,
		NoScheduleTime,
		NoFreeSlots
	}

	private sealed record SlotActionOutcome(
		SlotActionStatus Status,
		DateTimeOffset? NewTime,
		string? ScheduleName,
		string? TimeZoneId
	)
	{
		public static SlotActionOutcome Success(DateTimeOffset? newTime, string timeZoneId) =>
			new(SlotActionStatus.Success, newTime, null, timeZoneId);

		public static SlotActionOutcome Unavailable() =>
			new(SlotActionStatus.Unavailable, null, null, null);

		public static SlotActionOutcome NoScheduleTime(string scheduleName) =>
			new(SlotActionStatus.NoScheduleTime, null, scheduleName, null);

		public static SlotActionOutcome NoFreeSlots(string scheduleName) =>
			new(SlotActionStatus.NoFreeSlots, null, scheduleName, null);
	}
}

internal static class BotMediaInputContextExtensions
{
	/// <summary>
	///     Возвращает идентификатор чата первого сообщения группы или чата владельца
	/// </summary>
	/// <param name="ctx"></param>
	/// <returns></returns>
	public static long MessageChatId(this BotMediaInputContext ctx) =>
		ctx.Messages.Count > 0 ? ctx.Messages[0].Chat.Id : ctx.Bot.OwnerChatId;
}

internal sealed class PostTextInputHandler(QueuePostsBotModule module) : IBotInputHandler
{
	public string InputKey => QueuePostsBotModule.TextInputKey;

	public Task HandleInputAsync(BotInputContext ctx, CancellationToken ct) =>
		module.HandleTextInputAsync(ctx, ct);
}

internal sealed class PostTimeInputHandler(QueuePostsBotModule module) : IBotInputHandler
{
	public string InputKey => QueuePostsBotModule.TimeInputKey;

	public Task HandleInputAsync(BotInputContext ctx, CancellationToken ct) =>
		module.HandleTimeInputAsync(ctx, ct);
}

internal sealed class PostMediaInputHandler(QueuePostsBotModule module) : IBotMediaInputHandler
{
	public string InputKey => QueuePostsBotModule.MediaInputKey;

	public Task HandleMediaInputAsync(BotMediaInputContext ctx, CancellationToken ct) =>
		module.HandleMediaInputAsync(ctx, ct);
}
