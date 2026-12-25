using System.Net;
using System.Text;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Logging;
using Shared.Enums;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.ReplyMarkups;
using TgPoster.Worker.Domain.ConfigModels;
using TgPoster.Worker.Domain.UseCases.BotInbox.Ui;

namespace TgPoster.Worker.Domain.UseCases.BotInbox.Modules;

internal sealed class RepostPoolBotModule(
	IBotInboxStorage storage,
	BotConversationStateStore stateStore,
	BotUiClient ui,
	IAmazonS3 s3,
	S3Options s3Options,
	ILogger<RepostPoolBotModule> logger
) : IBotCallbackModule, IBotMediaInputHandler, IBotInputHandler
{
	public const string MediaInputKey = "rp_media";
	public const string CaptionInputKey = "rp_caption";

	private const int PageSize = 6;
	private const int MaxFilesPerItem = 10;
	private const string S3Prefix = "repost-media/";

	public string RoutePrefix => BotNavigation.RepostPoolRoute;

	string IBotMediaInputHandler.InputKey => MediaInputKey;

	string IBotInputHandler.InputKey => CaptionInputKey;

	/// <summary>
	/// Отправляет список кампаний репоста и посева владельца бота
	/// </summary>
	/// <param name="botClient"></param>
	/// <param name="bot"></param>
	/// <param name="chatId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	public async Task SendCampaignsAsync(
		ITelegramBotClient botClient,
		BotPollingTarget bot,
		BotActor actor,
		long chatId,
		CancellationToken ct
	)
	{
		if (!actor.CanViewRepostPool)
		{
			await ui.SendHtmlAsync(
				botClient,
				chatId,
				"⛔️ У вас нет доступа к разделу посева.",
				new InlineKeyboardMarkup([BotNavigation.HomeRow()]),
				ct: ct);
			return;
		}

		var (text, markup) = await BuildCampaignListScreenAsync(bot.BotId, 0, ct);
		await ui.SendHtmlAsync(botClient, chatId, text, markup, ct: ct);
	}

	/// <summary>
	/// Скачивает медиа из Telegram-бота, загружает в S3 и сохраняет креатив в пул кампании
	/// </summary>
	/// <param name="botClient"></param>
	/// <param name="botId"></param>
	/// <param name="repostSettingsId"></param>
	/// <param name="rawText"></param>
	/// <param name="entities"></param>
	/// <param name="media"></param>
	/// <param name="settings"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	public async Task<BotSavePromoOutcome> SaveToPoolAsync(
		ITelegramBotClient botClient,
		Guid botId,
		Guid repostSettingsId,
		string? rawText,
		IReadOnlyList<MessageEntity>? entities,
		IReadOnlyList<BotInboxMediaItem> media,
		BotInboxSettingsDto settings,
		CancellationToken ct
	)
	{
		var campaign = await storage.GetBotRepostCampaignAsync(botId, repostSettingsId, ct);
		if (campaign is null)
		{
			return BotSavePromoOutcome.CampaignUnavailable();
		}

		var formattedText = TelegramMessageTextFormatter.Format(rawText, entities, settings);
		IReadOnlyList<BotInboxMediaItem> filteredMedia = settings.RemoveMedia ? [] : media;

		if (string.IsNullOrWhiteSpace(formattedText) && filteredMedia.Count == 0)
		{
			return BotSavePromoOutcome.EmptyAfterFilters();
		}

		if (filteredMedia.Count > MaxFilesPerItem)
		{
			filteredMedia = filteredMedia.Take(MaxFilesPerItem).ToList();
		}

		List<BotSavePromoFileInput> savedFiles = [];
		for (var i = 0; i < filteredMedia.Count; i++)
		{
			var item = filteredMedia[i];
			var fileId = Guid.NewGuid();
			var s3Key = $"{S3Prefix}{fileId:D}";
			var ext = item.IsVideo ? ".mp4" : ".jpg";
			var fileName = $"{fileId:N}{ext}";

			await using var memory = new MemoryStream();
			await botClient.GetInfoAndDownloadFile(item.TgFileId, memory, ct);
			memory.Position = 0;

			var putResponse = await s3.PutObjectAsync(new PutObjectRequest
			{
				BucketName = s3Options.BucketName,
				Key = s3Key,
				ContentType = item.MimeType,
				InputStream = memory
			}, ct);

			if (putResponse.HttpStatusCode != HttpStatusCode.OK)
			{
				logger.LogWarning("Не удалось загрузить файл из Telegram в S3: {StatusCode} {S3Key}",
					putResponse.HttpStatusCode, s3Key);
				return BotSavePromoOutcome.UploadFailed();
			}

			savedFiles.Add(new BotSavePromoFileInput(fileId, item.IsVideo, item.MimeType, fileName, s3Key, i));
		}

		var captions = string.IsNullOrWhiteSpace(formattedText) ? Array.Empty<string>() : [formattedText];
		var promoItemId = await storage.CreateBotPromoItemAsync(botId, repostSettingsId, captions, savedFiles, ct);
		if (promoItemId is null)
		{
			return BotSavePromoOutcome.CampaignUnavailable();
		}

		return BotSavePromoOutcome.Success(promoItemId.Value, campaign.Name, savedFiles.Count);
	}

	public async Task HandleCallbackAsync(BotCallbackContext ctx, CancellationToken ct)
	{
		if (!ctx.Actor.CanViewRepostPool)
		{
			await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Нет доступа к разделу посева", true, ct);
			return;
		}

		switch (ctx.Data.Action)
		{
			case "list":
			{
				var page = ctx.Data.TryGetIntArg(0, out var p) ? p : 0;
				var (text, markup) = await BuildCampaignListScreenAsync(ctx.Bot.BotId, page, ct);
				await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, markup, ct);
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
				return;
			}
			case "open" when ctx.Data.TryGetGuidArg(0, out var settingsId):
			{
				var (text, markup) = await BuildCampaignScreenAsync(ctx.Bot.BotId, ctx.Actor, settingsId, ct);
				await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, markup, ct);
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
				return;
			}
			case "tgl" when ctx.Data.TryGetGuidArg(0, out var settingsId):
			{
				if (!ctx.Actor.CanManageRepostPool)
				{
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для управления кампанией", true, ct);
					return;
				}

				var campaign = await storage.GetBotRepostCampaignAsync(ctx.Bot.BotId, settingsId, ct);
				if (campaign is null)
				{
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Кампания не найдена", true, ct);
					return;
				}

				await storage.SetBotRepostCampaignActiveAsync(ctx.Bot.BotId, settingsId, !campaign.IsActive, ct);
				var (text, markup) = await BuildCampaignScreenAsync(ctx.Bot.BotId, ctx.Actor, settingsId, ct);
				await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, markup, ct);
				await ui.AnswerCallbackAsync(
					ctx.BotClient,
					ctx.Callback.Id,
					!campaign.IsActive ? "Кампания включена" : "Кампания на паузе",
					ct: ct);
				return;
			}
			case "rep" when ctx.Data.TryGetGuidArg(0, out var settingsId):
			{
				if (!ctx.Actor.CanManageRepostPool)
				{
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для управления кампанией", true, ct);
					return;
				}

				var (text, markup) = await BuildRepeatModeScreenAsync(ctx.Bot.BotId, settingsId, ct);
				await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, markup, ct);
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
				return;
			}
			case "reps" when ctx.Data.TryGetGuidArg(0, out var settingsId)
				&& ctx.Data.TryGetIntArg(1, out var modeValue)
				&& Enum.IsDefined(typeof(RepostPoolRepeatMode), modeValue):
			{
				if (!ctx.Actor.CanManageRepostPool)
				{
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для управления кампанией", true, ct);
					return;
				}

				var mode = (RepostPoolRepeatMode)modeValue;
				int? cooldownDays = ctx.Data.TryGetIntArg(2, out var days) ? days : null;
				var updated = await storage.SetBotRepostRepeatModeAsync(ctx.Bot.BotId, settingsId, mode, cooldownDays, ct);
				if (!updated)
				{
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Кампания не найдена", true, ct);
					return;
				}

				var (text, markup) = await BuildCampaignScreenAsync(ctx.Bot.BotId, ctx.Actor, settingsId, ct);
				await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, markup, ct);
				await ui.AnswerCallbackAsync(
					ctx.BotClient,
					ctx.Callback.Id,
					$"Повторы: {FormatRepeatMode(mode, cooldownDays ?? 7)}",
					ct: ct);
				return;
			}
			case "add" when ctx.Data.TryGetGuidArg(0, out var settingsId):
			{
				if (!ctx.Actor.CanContributeRepostPool)
				{
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для добавления медиа", true, ct);
					return;
				}

				var returnData = BotNavigation.RepostPoolOpen(settingsId);
				var prompt = "📎 Отправьте фото, видео, альбом или текст для добавления в пул медиа кампании.\n\n<i>Применятся текущие фильтры раздела «📥 Приём».</i>";
				await ui.EditHtmlAsync(
					ctx.BotClient,
					ctx.ChatId,
					ctx.MessageId,
					prompt,
					BotNavigation.BuildCancelInputKeyboard(),
					ct);

				stateStore.Set(
					ctx.Bot.BotId,
					ctx.ChatId,
					MediaInputKey,
					promptMessageId: ctx.MessageId,
					returnCallbackData: returnData,
					payload: settingsId);
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
				return;
			}
			case "items" when ctx.Data.TryGetGuidArg(0, out var settingsId):
			{
				var page = ctx.Data.TryGetIntArg(1, out var p) ? p : 0;
				var (text, markup) = await BuildItemsListScreenAsync(ctx.Bot.BotId, ctx.Actor, settingsId, page, ct);
				await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, markup, ct);
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
				return;
			}
			case "view" when ctx.Data.TryGetGuidArg(0, out var promoItemId):
			{
				var (text, markup) = await BuildPromoItemScreenAsync(ctx.Bot.BotId, ctx.Actor, promoItemId, ct);
				await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, markup, ct);
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
				return;
			}
			case "itgl" when ctx.Data.TryGetGuidArg(0, out var promoItemId):
			{
				if (!ctx.Actor.CanManageRepostPool)
				{
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для управления креативами", true, ct);
					return;
				}

				var item = await storage.GetBotPromoItemAsync(ctx.Bot.BotId, promoItemId, ct);
				if (item is null)
				{
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Креатив не найден", true, ct);
					return;
				}

				var nextActive = !item.IsActive;
				await storage.SetBotPromoItemActiveAsync(ctx.Bot.BotId, promoItemId, nextActive, ct);
				var (text, markup) = await BuildPromoItemScreenAsync(ctx.Bot.BotId, ctx.Actor, promoItemId, ct);
				await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, markup, ct);
				await ui.AnswerCallbackAsync(
					ctx.BotClient,
					ctx.Callback.Id,
					nextActive
						? item.IsExhausted ? "Креатив включён заново" : "Креатив включён"
						: "Креатив на паузе",
					ct: ct);
				return;
			}
			case "irst" when ctx.Data.TryGetGuidArg(0, out var promoItemId):
			{
				if (!ctx.Actor.CanManageRepostPool)
				{
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для управления креативами", true, ct);
					return;
				}

				var ok = await storage.ResetBotPromoItemHistoryAsync(ctx.Bot.BotId, promoItemId, ct);
				if (!ok)
				{
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Креатив не найден", true, ct);
					return;
				}

				var (text, markup) = await BuildPromoItemScreenAsync(ctx.Bot.BotId, ctx.Actor, promoItemId, ct);
				await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, markup, ct);
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "История повторов сброшена", ct: ct);
				return;
			}
			case "cap" when ctx.Data.TryGetGuidArg(0, out var promoItemId):
			{
				if (!ctx.Actor.CanContributeRepostPool)
				{
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для добавления подписей", true, ct);
					return;
				}

				var returnData = BotNavigation.RepostPoolItemView(promoItemId);
				await ui.EditHtmlAsync(
					ctx.BotClient,
					ctx.ChatId,
					ctx.MessageId,
					"✏️ Отправьте новый вариант подписи для этого креатива:",
					BotNavigation.BuildCancelInputKeyboard(),
					ct);

				stateStore.Set(
					ctx.Bot.BotId,
					ctx.ChatId,
					CaptionInputKey,
					promptMessageId: ctx.MessageId,
					returnCallbackData: returnData,
					payload: promoItemId);
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
				return;
			}
			case "clrcap" when ctx.Data.TryGetGuidArg(0, out var promoItemId):
			{
				if (!ctx.Actor.CanManageRepostPool)
				{
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для управления креативами", true, ct);
					return;
				}

				var cleared = await storage.ClearBotPromoItemCaptionsAsync(ctx.Bot.BotId, promoItemId, ct);
				var (text, markup) = await BuildPromoItemScreenAsync(ctx.Bot.BotId, ctx.Actor, promoItemId, ct);
				await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, markup, ct);
				await ui.AnswerCallbackAsync(
					ctx.BotClient,
					ctx.Callback.Id,
					cleared ? "Подписи очищены" : "Нельзя очистить текст у креатива без медиа",
					!cleared,
					ct);
				return;
			}
			case "del" when ctx.Data.TryGetGuidArg(0, out var promoItemId):
			{
				if (!ctx.Actor.CanManageRepostPool)
				{
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для удаления креатива", true, ct);
					return;
				}

				var confirmData = BotCallbackCodec.Build(
					BotNavigation.RepostPoolRoute,
					"delok",
					BotCallbackCodec.EncodeGuid(promoItemId));
				var markup = BotNavigation.BuildConfirmKeyboard(
					confirmData,
					BotNavigation.RepostPoolItemView(promoItemId),
					"🗑 Да, удалить",
					"⬅️ Отмена");
				await ui.EditHtmlAsync(
					ctx.BotClient,
					ctx.ChatId,
					ctx.MessageId,
					"Удалить этот креатив из пула медиа? Файлы будут удалены из хранилища.",
					markup,
					ct);
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
				return;
			}
			case "delok" when ctx.Data.TryGetGuidArg(0, out var promoItemId):
			{
				if (!ctx.Actor.CanManageRepostPool)
				{
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "⛔️ Недостаточно прав для удаления креатива", true, ct);
					return;
				}

				var item = await storage.GetBotPromoItemAsync(ctx.Bot.BotId, promoItemId, ct);
				if (item is null)
				{
					await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Креатив не найден", true, ct);
					return;
				}

				var s3Keys = await storage.DeleteBotPromoItemAsync(ctx.Bot.BotId, promoItemId, ct);
				if (s3Keys is not null)
				{
					foreach (var key in s3Keys)
					{
						await s3.DeleteObjectAsync(s3Options.BucketName, key, ct);
					}
				}

				var (text, markup) = await BuildItemsListScreenAsync(ctx.Bot.BotId, ctx.Actor, item.RepostSettingsId, 0, ct);
				await ui.EditHtmlAsync(ctx.BotClient, ctx.ChatId, ctx.MessageId, text, markup, ct);
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, "Креатив удалён", ct: ct);
				return;
			}
			default:
				await ui.AnswerCallbackAsync(ctx.BotClient, ctx.Callback.Id, ct: ct);
				return;
		}
	}

	public async Task HandleMediaInputAsync(BotMediaInputContext ctx, CancellationToken ct)
	{
		if (ctx.State.Payload is not Guid settingsId)
		{
			stateStore.Clear(ctx.Bot.BotId, ctx.Messages[0].Chat.Id);
			return;
		}

		var ordered = ctx.Messages.OrderBy(m => m.MessageId).ToList();
		var first = ordered[0];
		if (!ctx.Actor.CanContributeRepostPool)
		{
			stateStore.Clear(ctx.Bot.BotId, first.Chat.Id);
			await ui.SendHtmlAsync(ctx.BotClient, first.Chat.Id, "⛔️ Недостаточно прав для добавления медиа.", ct: ct);
			return;
		}

		var (rawText, entities) = ExtractTextAndEntities(ordered);
		var media = InboxBotModule.ExtractMedia(ordered);
		var settings = await storage.GetSettingsAsync(ctx.Bot.BotId, first.Chat.Id, ct);

		stateStore.Clear(ctx.Bot.BotId, first.Chat.Id);
		if (ctx.State.PromptMessageId is { } promptId)
		{
			await ui.ClearMarkupAsync(ctx.BotClient, first.Chat.Id, promptId, ct);
		}

		var result = await SaveToPoolAsync(
			ctx.BotClient,
			ctx.Bot.BotId,
			settingsId,
			rawText,
			entities,
			media,
			settings,
			ct);

		var (replyText, replyMarkup) = FormatSaveResult(result, settingsId);
		await ui.SendHtmlAsync(ctx.BotClient, first.Chat.Id, replyText, replyMarkup, first.MessageId, ct);
	}

	public async Task HandleInputAsync(BotInputContext ctx, CancellationToken ct)
	{
		if (ctx.State.Payload is not Guid promoItemId)
		{
			stateStore.Clear(ctx.Bot.BotId, ctx.Message.Chat.Id);
			return;
		}

		if (!ctx.Actor.CanContributeRepostPool)
		{
			stateStore.Clear(ctx.Bot.BotId, ctx.Message.Chat.Id);
			await ui.SendHtmlAsync(ctx.BotClient, ctx.Message.Chat.Id, "⛔️ Недостаточно прав для добавления подписей.", ct: ct);
			return;
		}

		var caption = ctx.Message.Text?.Trim();
		if (string.IsNullOrWhiteSpace(caption))
		{
			await ui.SendHtmlAsync(
				ctx.BotClient,
				ctx.Message.Chat.Id,
				"Отправьте непустой текст подписи или нажмите «Отмена».",
				BotNavigation.BuildCancelInputKeyboard(),
				ct: ct);
			return;
		}

		stateStore.Clear(ctx.Bot.BotId, ctx.Message.Chat.Id);
		if (ctx.State.PromptMessageId is { } promptId)
		{
			await ui.ClearMarkupAsync(ctx.BotClient, ctx.Message.Chat.Id, promptId, ct);
		}

		var ok = await storage.AddBotPromoItemCaptionAsync(ctx.Bot.BotId, promoItemId, caption, ct);
		if (!ok)
		{
			await ui.SendHtmlAsync(ctx.BotClient, ctx.Message.Chat.Id, "⚠️ Креатив не найден.", ct: ct);
			return;
		}

		var (text, markup) = await BuildPromoItemScreenAsync(ctx.Bot.BotId, ctx.Actor, promoItemId, ct);
		await ui.SendHtmlAsync(ctx.BotClient, ctx.Message.Chat.Id, text, markup, ct: ct);
	}

	public static (string Text, InlineKeyboardMarkup? Markup) FormatSaveResult(
		BotSavePromoOutcome outcome,
		Guid repostSettingsId
	)
	{
		return outcome.Status switch
		{
			BotSavePromoStatus.Success => (
				$"✅ Добавлено в пул «<b>{BotUiClient.Html(outcome.CampaignName)}</b>» (файлов: {outcome.FilesCount}).",
				new InlineKeyboardMarkup([
					[
						InlineKeyboardButton.WithCallbackData(
							"🗂 Открыть креатив",
							BotNavigation.RepostPoolItemView(outcome.PromoItemId!.Value)),
						InlineKeyboardButton.WithCallbackData(
							"📣 К кампании",
							BotNavigation.RepostPoolOpen(repostSettingsId))
					]
				])),
			BotSavePromoStatus.EmptyAfterFilters => (
				"⚠️ Креатив не добавлен: после применения фильтров не осталось ни текста, ни медиа.",
				null),
			BotSavePromoStatus.CampaignUnavailable => (
				"⚠️ Кампания посева не найдена или удалена.",
				null),
			_ => ("⚠️ Не удалось загрузить медиа в хранилище.", null)
		};
	}

	private async Task<(string Text, InlineKeyboardMarkup Markup)> BuildCampaignListScreenAsync(
		Guid botId,
		int page,
		CancellationToken ct
	)
	{
		var campaigns = await storage.GetBotRepostCampaignsAsync(botId, ct);
		if (campaigns.Count == 0)
		{
			return (
				"📣 <b>Посев и пулы медиа</b>\n\nКампаний репоста пока нет. Создайте кампанию в веб-интерфейсе.",
				new InlineKeyboardMarkup([BotNavigation.HomeRow()]));
		}

		var rows = BotNavigation.BuildPagedRows(
			campaigns,
			page,
			PageSize,
			c =>
			{
				var icon = c.IsActive ? "🟢" : "⏸";
				return [
					InlineKeyboardButton.WithCallbackData(
						$"{icon} {c.Name} · {c.ActivePromoItemsCount}/{c.PromoItemsCount} медиа",
						BotNavigation.RepostPoolOpen(c.Id))
				];
			},
			BotNavigation.RepostPoolList);

		rows.Add(BotNavigation.HomeRow());
		return ("📣 <b>Посев и пулы медиа</b>\n\nВыберите кампанию:", new InlineKeyboardMarkup(rows));
	}

	private async Task<(string Text, InlineKeyboardMarkup Markup)> BuildCampaignScreenAsync(
		Guid botId,
		BotActor actor,
		Guid settingsId,
		CancellationToken ct
	)
	{
		var c = await storage.GetBotRepostCampaignAsync(botId, settingsId, ct);
		if (c is null)
		{
			return ("⚠️ Кампания не найдена.", new InlineKeyboardMarkup([BotNavigation.HomeRow()]));
		}

		var sb = new StringBuilder();
		sb.Append(c.IsActive ? "🟢 " : "⏸ ")
			.Append("<b>").Append(BotUiClient.Html(c.Name)).AppendLine("</b>");
		sb.Append("Режим: <b>").Append(FormatSourceMode(c.SourceMode)).AppendLine("</b>");
		if (!string.IsNullOrWhiteSpace(c.ScheduleName))
		{
			sb.Append("Канал: ").AppendLine(BotUiClient.Html(c.ScheduleName));
		}

		sb.Append("Чатов: <b>").Append(c.ActiveDestinationsCount).Append('/').Append(c.DestinationsCount).AppendLine("</b>");
		sb.Append("Медиатека: <b>").Append(c.ActivePromoItemsCount).Append('/').Append(c.PromoItemsCount).AppendLine("</b>");
		sb.Append("Повторы: <b>").Append(FormatRepeatMode(c.PoolRepeatMode, c.PoolRepeatCooldownDays)).AppendLine("</b>");

		List<InlineKeyboardButton[]> rows = [];
		List<InlineKeyboardButton> topRow = [];
		if (actor.CanContributeRepostPool)
		{
			topRow.Add(InlineKeyboardButton.WithCallbackData(
				"➕ Добавить медиа",
				BotCallbackCodec.Build(BotNavigation.RepostPoolRoute, "add", BotCallbackCodec.EncodeGuid(c.Id))));
		}

		topRow.Add(InlineKeyboardButton.WithCallbackData(
			$"🗂 Медиатека ({c.PromoItemsCount})",
			BotNavigation.RepostPoolItems(c.Id)));
		rows.Add([.. topRow]);

		if (actor.CanManageRepostPool)
		{
			rows.Add([
				InlineKeyboardButton.WithCallbackData(
					"🔁 Повторы",
					BotCallbackCodec.Build(BotNavigation.RepostPoolRoute, "rep", BotCallbackCodec.EncodeGuid(c.Id))),
				InlineKeyboardButton.WithCallbackData(
					c.IsActive ? "⏸ Пауза" : "▶️ Включить",
					BotCallbackCodec.Build(BotNavigation.RepostPoolRoute, "tgl", BotCallbackCodec.EncodeGuid(c.Id)))
			]);
		}

		rows.Add(BotNavigation.NavRow("⬅️ Кампании", BotNavigation.RepostPoolList()));
		return (sb.ToString(), new InlineKeyboardMarkup(rows));
	}

	private async Task<(string Text, InlineKeyboardMarkup Markup)> BuildRepeatModeScreenAsync(
		Guid botId,
		Guid settingsId,
		CancellationToken ct
	)
	{
		var c = await storage.GetBotRepostCampaignAsync(botId, settingsId, ct);
		if (c is null)
		{
			return ("⚠️ Кампания не найдена.", new InlineKeyboardMarkup([BotNavigation.HomeRow()]));
		}

		var encoded = BotCallbackCodec.EncodeGuid(c.Id);
		string Mark(bool selected, string label) => selected ? $"✅ {label}" : label;

		List<InlineKeyboardButton[]> rows =
		[
			[
				InlineKeyboardButton.WithCallbackData(
					Mark(c.PoolRepeatMode == RepostPoolRepeatMode.CycleLeastRecent, "По кругу (анти-повтор)"),
					BotCallbackCodec.Build(BotNavigation.RepostPoolRoute, "reps", encoded, ((int)RepostPoolRepeatMode.CycleLeastRecent).ToString()))
			],
			[
				InlineKeyboardButton.WithCallbackData(
					Mark(c.PoolRepeatMode == RepostPoolRepeatMode.OncePerChat, "1 раз в каждый чат"),
					BotCallbackCodec.Build(BotNavigation.RepostPoolRoute, "reps", encoded, ((int)RepostPoolRepeatMode.OncePerChat).ToString()))
			],
			[
				InlineKeyboardButton.WithCallbackData(
					Mark(c.PoolRepeatMode == RepostPoolRepeatMode.OnceGlobal, "Одноразовые (1 отправка всего)"),
					BotCallbackCodec.Build(BotNavigation.RepostPoolRoute, "reps", encoded, ((int)RepostPoolRepeatMode.OnceGlobal).ToString()))
			],
			[
				InlineKeyboardButton.WithCallbackData(
					Mark(c.PoolRepeatMode == RepostPoolRepeatMode.CooldownDays && c.PoolRepeatCooldownDays == 7, "Раз в 7 дн."),
					BotCallbackCodec.Build(BotNavigation.RepostPoolRoute, "reps", encoded, ((int)RepostPoolRepeatMode.CooldownDays).ToString(), "7")),
				InlineKeyboardButton.WithCallbackData(
					Mark(c.PoolRepeatMode == RepostPoolRepeatMode.CooldownDays && c.PoolRepeatCooldownDays == 14, "Раз в 14 дн."),
					BotCallbackCodec.Build(BotNavigation.RepostPoolRoute, "reps", encoded, ((int)RepostPoolRepeatMode.CooldownDays).ToString(), "14")),
				InlineKeyboardButton.WithCallbackData(
					Mark(c.PoolRepeatMode == RepostPoolRepeatMode.CooldownDays && c.PoolRepeatCooldownDays == 30, "Раз в 30 дн."),
					BotCallbackCodec.Build(BotNavigation.RepostPoolRoute, "reps", encoded, ((int)RepostPoolRepeatMode.CooldownDays).ToString(), "30"))
			],
			BotNavigation.NavRow("⬅️ Кампания", BotNavigation.RepostPoolOpen(c.Id))
		];

		var text = $"🔁 <b>Повторы креативов — {BotUiClient.Html(c.Name)}</b>\n\n"
		           + $"Текущий режим: <b>{FormatRepeatMode(c.PoolRepeatMode, c.PoolRepeatCooldownDays)}</b>\n\n"
		           + "Отработанные креативы не удаляются — они остаются в медиатеке и их можно включить заново вручную.";

		return (text, new InlineKeyboardMarkup(rows));
	}

	private async Task<(string Text, InlineKeyboardMarkup Markup)> BuildItemsListScreenAsync(
		Guid botId,
		BotActor actor,
		Guid settingsId,
		int page,
		CancellationToken ct
	)
	{
		var result = await storage.GetBotPromoItemsAsync(botId, settingsId, page, PageSize, ct);
		if (result.TotalCount == 0)
		{
			List<InlineKeyboardButton[]> emptyRows = [];
			if (actor.CanContributeRepostPool)
			{
				emptyRows.Add([
					InlineKeyboardButton.WithCallbackData(
						"➕ Добавить медиа",
						BotCallbackCodec.Build(BotNavigation.RepostPoolRoute, "add",
							BotCallbackCodec.EncodeGuid(settingsId)))
				]);
			}

			emptyRows.Add(BotNavigation.NavRow("⬅️ Кампания", BotNavigation.RepostPoolOpen(settingsId)));
			return (
				actor.CanContributeRepostPool
					? "🗂 <b>Медиатека кампании</b>\n\nКреативов пока нет. Нажмите «➕ Добавить медиа»."
					: "🗂 <b>Медиатека кампании</b>\n\nКреативов пока нет.",
				new InlineKeyboardMarkup(emptyRows));
		}

		List<InlineKeyboardButton[]> rows = [];
		foreach (var item in result.Items)
		{
			var icon = item.IsActive ? "🟢" : item.IsExhausted ? "☑️" : "⏸";
			var mediaBadge = item.Files.Count > 0 ? $"📎{item.Files.Count}" : "📝";
			var preview = item.CaptionVariants.Count > 0
				? Truncate(item.CaptionVariants[0], 26)
				: "без текста";
			rows.Add([
				InlineKeyboardButton.WithCallbackData(
					$"{icon} {mediaBadge} {preview} · {item.SentCount}×",
					BotNavigation.RepostPoolItemView(item.Id))
			]);
		}

		var totalPages = Math.Max(1, (result.TotalCount + result.PageSize - 1) / result.PageSize);
		if (totalPages > 1)
		{
			List<InlineKeyboardButton> pager = [];
			if (result.Page > 0)
			{
				pager.Add(InlineKeyboardButton.WithCallbackData("◀️",
					BotNavigation.RepostPoolItems(settingsId, result.Page - 1)));
			}

			pager.Add(InlineKeyboardButton.WithCallbackData($"{result.Page + 1}/{totalPages}", BotCallbackCodec.Noop));
			if (result.Page + 1 < totalPages)
			{
				pager.Add(InlineKeyboardButton.WithCallbackData("▶️",
					BotNavigation.RepostPoolItems(settingsId, result.Page + 1)));
			}

			rows.Add([.. pager]);
		}

		rows.Add(BotNavigation.NavRow("⬅️ Кампания", BotNavigation.RepostPoolOpen(settingsId)));
		return ($"🗂 <b>Медиатека</b> (всего: {result.TotalCount})", new InlineKeyboardMarkup(rows));
	}

	private async Task<(string Text, InlineKeyboardMarkup Markup)> BuildPromoItemScreenAsync(
		Guid botId,
		BotActor actor,
		Guid promoItemId,
		CancellationToken ct
	)
	{
		var item = await storage.GetBotPromoItemAsync(botId, promoItemId, ct);
		if (item is null)
		{
			return ("⚠️ Креатив не найден.", new InlineKeyboardMarkup([BotNavigation.HomeRow()]));
		}

		var sb = new StringBuilder();
		var statusLabel = item.IsActive
			? "🟢 Активен"
			: item.IsExhausted
				? "☑️ Отработан"
				: "⏸ На паузе";
		sb.Append(statusLabel)
			.Append(" · <b>").Append(BotUiClient.Html(item.CampaignName)).AppendLine("</b>");
		sb.Append("Файлов: <b>").Append(item.Files.Count)
			.Append("</b> · Отправок: <b>").Append(item.SentCount).AppendLine("</b>");
		sb.AppendLine();

		if (item.CaptionVariants.Count == 0)
		{
			sb.AppendLine("<i>Без текста (только медиа).</i>");
		}
		else
		{
			sb.AppendLine($"<b>Варианты подписи ({item.CaptionVariants.Count}):</b>");
			for (var i = 0; i < item.CaptionVariants.Count; i++)
			{
				sb.Append(i + 1).Append(". ")
					.AppendLine(BotUiClient.Html(Truncate(item.CaptionVariants[i], 140)));
			}
		}

		var encoded = BotCallbackCodec.EncodeGuid(item.Id);
		List<InlineKeyboardButton[]> rows = [];
		List<InlineKeyboardButton> captionRow = [];
		if (actor.CanContributeRepostPool)
		{
			captionRow.Add(InlineKeyboardButton.WithCallbackData(
				"➕ Вариант подписи",
				BotCallbackCodec.Build(BotNavigation.RepostPoolRoute, "cap", encoded)));
		}

		if (actor.CanManageRepostPool)
		{
			captionRow.Add(InlineKeyboardButton.WithCallbackData(
				"🧹 Очистить подписи",
				BotCallbackCodec.Build(BotNavigation.RepostPoolRoute, "clrcap", encoded)));
		}

		if (captionRow.Count > 0)
		{
			rows.Add([.. captionRow]);
		}

		if (actor.CanManageRepostPool)
		{
			rows.Add([
				InlineKeyboardButton.WithCallbackData(
					item.IsActive ? "⏸ На паузу" : item.IsExhausted ? "▶️ Включить заново" : "▶️ Включить",
					BotCallbackCodec.Build(BotNavigation.RepostPoolRoute, "itgl", encoded)),
				InlineKeyboardButton.WithCallbackData(
					"🗑 Удалить",
					BotCallbackCodec.Build(BotNavigation.RepostPoolRoute, "del", encoded))
			]);

			if (item.SentCount > 0)
			{
				rows.Add([
					InlineKeyboardButton.WithCallbackData(
						"🔄 Сбросить повторы",
						BotCallbackCodec.Build(BotNavigation.RepostPoolRoute, "irst", encoded))
				]);
			}
		}

		rows.Add(BotNavigation.NavRow("⬅️ Медиатека", BotNavigation.RepostPoolItems(item.RepostSettingsId)));

		return (sb.ToString(), new InlineKeyboardMarkup(rows));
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

	private static string FormatSourceMode(RepostSourceMode mode) => mode switch
	{
		RepostSourceMode.ScheduleOnly => "Только канал",
		RepostSourceMode.MediaPoolOnly => "Только пул медиа",
		RepostSourceMode.Mixed => "Микс (канал + пул)",
		_ => mode.ToString()
	};

	private static string FormatRepeatMode(RepostPoolRepeatMode mode, int cooldownDays) => mode switch
	{
		RepostPoolRepeatMode.CycleLeastRecent => "По кругу (анти-повтор)",
		RepostPoolRepeatMode.OncePerChat => "1 раз в каждый чат",
		RepostPoolRepeatMode.OnceGlobal => "Одноразовые (1 отправка всего)",
		RepostPoolRepeatMode.CooldownDays => $"Не чаще 1 раза в {cooldownDays} дн.",
		_ => mode.ToString()
	};

	private static string Truncate(string value, int maxLength) =>
		value.Length > maxLength ? value[..(maxLength - 1)] + "…" : value;
}

internal enum BotSavePromoStatus
{
	Success,
	EmptyAfterFilters,
	CampaignUnavailable,
	UploadFailed
}

internal sealed record BotSavePromoOutcome(
	BotSavePromoStatus Status,
	Guid? PromoItemId,
	string? CampaignName,
	int FilesCount
)
{
	public static BotSavePromoOutcome Success(Guid promoItemId, string campaignName, int filesCount) =>
		new(BotSavePromoStatus.Success, promoItemId, campaignName, filesCount);

	public static BotSavePromoOutcome EmptyAfterFilters() =>
		new(BotSavePromoStatus.EmptyAfterFilters, null, null, 0);

	public static BotSavePromoOutcome CampaignUnavailable() =>
		new(BotSavePromoStatus.CampaignUnavailable, null, null, 0);

	public static BotSavePromoOutcome UploadFailed() =>
		new(BotSavePromoStatus.UploadFailed, null, null, 0);
}
