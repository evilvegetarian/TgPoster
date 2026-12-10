using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;

namespace TgPoster.Worker.Domain.UseCases.BotInbox.Ui;

internal sealed class BotUiClient(ILogger<BotUiClient> logger)
{
	private static readonly LinkPreviewOptions DisabledPreview = new() { IsDisabled = true };

	/// <summary>
	///     Экранирует пользовательскую строку для безопасной вставки в Telegram HTML
	/// </summary>
	/// <param name="text"></param>
	/// <returns></returns>
	public static string Html(string? text) =>
		string.IsNullOrEmpty(text)
			? string.Empty
			: text.Replace("&", "&amp;", StringComparison.Ordinal)
				.Replace("<", "&lt;", StringComparison.Ordinal)
				.Replace(">", "&gt;", StringComparison.Ordinal);

	/// <summary>
	///     Отправляет сообщение с HTML-разметкой и отключённым предпросмотром ссылок
	/// </summary>
	/// <param name="botClient"></param>
	/// <param name="chatId"></param>
	/// <param name="htmlText"></param>
	/// <param name="replyMarkup"></param>
	/// <param name="replyToMessageId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	public Task<Message> SendHtmlAsync(
		ITelegramBotClient botClient,
		long chatId,
		string htmlText,
		IReplyMarkup? replyMarkup = null,
		int? replyToMessageId = null,
		CancellationToken ct = default
	)
	{
		var replyParams = replyToMessageId is { } replyId
			? new ReplyParameters { MessageId = replyId }
			: null;

		return botClient.SendMessage(
			chatId,
			htmlText,
			parseMode: ParseMode.Html,
			replyParameters: replyParams,
			linkPreviewOptions: DisabledPreview,
			replyMarkup: replyMarkup,
			cancellationToken: ct);
	}

	/// <summary>
	///     Редактирует существующее сообщение в HTML-формате, игнорируя ошибку отсутствия изменений
	/// </summary>
	/// <param name="botClient"></param>
	/// <param name="chatId"></param>
	/// <param name="messageId"></param>
	/// <param name="htmlText"></param>
	/// <param name="replyMarkup"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	public async Task EditHtmlAsync(
		ITelegramBotClient botClient,
		long chatId,
		int messageId,
		string htmlText,
		InlineKeyboardMarkup? replyMarkup = null,
		CancellationToken ct = default
	)
	{
		try
		{
			await botClient.EditMessageText(
				chatId,
				messageId,
				htmlText,
				parseMode: ParseMode.Html,
				linkPreviewOptions: DisabledPreview,
				replyMarkup: replyMarkup,
				cancellationToken: ct);
		}
		catch (ApiRequestException ex) when (ex.Message.Contains("message is not modified",
			StringComparison.OrdinalIgnoreCase))
		{
			logger.LogDebug("Сообщение {MessageId} не изменено при обновлении меню", messageId);
		}
		catch (ApiRequestException ex) when (ex.Message.Contains("there is no text in the message to edit",
			StringComparison.OrdinalIgnoreCase))
		{
			await SendHtmlAsync(botClient, chatId, htmlText, replyMarkup, ct: ct);
			await TryDeleteMessagesAsync(botClient, chatId, [messageId], ct);
		}
	}

	/// <summary>
	///     Убирает inline-кнопки у сообщения (например, у старого запроса текстового ввода)
	/// </summary>
	/// <param name="botClient"></param>
	/// <param name="chatId"></param>
	/// <param name="messageId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	public async Task ClearMarkupAsync(
		ITelegramBotClient botClient,
		long chatId,
		int messageId,
		CancellationToken ct = default
	)
	{
		try
		{
			await botClient.EditMessageReplyMarkup(
				chatId,
				messageId,
				replyMarkup: null,
				cancellationToken: ct);
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			logger.LogDebug(ex, "Не удалось убрать кнопки у сообщения {MessageId}", messageId);
		}
	}

	/// <summary>
	///     Отправляет HTML-сообщение с запасным вариантом при ошибке разбора сущностей Telegram
	/// </summary>
	/// <param name="botClient"></param>
	/// <param name="chatId"></param>
	/// <param name="htmlText"></param>
	/// <param name="fallbackHtmlText"></param>
	/// <param name="replyMarkup"></param>
	/// <param name="replyToMessageId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	public async Task<Message> SendHtmlWithFallbackAsync(
		ITelegramBotClient botClient,
		long chatId,
		string htmlText,
		string fallbackHtmlText,
		IReplyMarkup? replyMarkup = null,
		int? replyToMessageId = null,
		CancellationToken ct = default
	)
	{
		try
		{
			return await SendHtmlAsync(botClient, chatId, htmlText, replyMarkup, replyToMessageId, ct);
		}
		catch (ApiRequestException ex) when (ex.Message.Contains("can't parse entities",
			StringComparison.OrdinalIgnoreCase))
		{
			logger.LogWarning(ex, "Не удалось разобрать HTML при отправке сообщения в чат {ChatId}, использую запасной текст",
				chatId);
			return await SendHtmlAsync(botClient, chatId, fallbackHtmlText, replyMarkup, replyToMessageId, ct);
		}
	}

	/// <summary>
	///     Редактирует HTML-сообщение с запасным вариантом при ошибке разбора сущностей Telegram
	/// </summary>
	/// <param name="botClient"></param>
	/// <param name="chatId"></param>
	/// <param name="messageId"></param>
	/// <param name="htmlText"></param>
	/// <param name="fallbackHtmlText"></param>
	/// <param name="replyMarkup"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	public async Task EditHtmlWithFallbackAsync(
		ITelegramBotClient botClient,
		long chatId,
		int messageId,
		string htmlText,
		string fallbackHtmlText,
		InlineKeyboardMarkup? replyMarkup = null,
		CancellationToken ct = default
	)
	{
		try
		{
			await EditHtmlAsync(botClient, chatId, messageId, htmlText, replyMarkup, ct);
		}
		catch (ApiRequestException ex) when (ex.Message.Contains("can't parse entities",
			StringComparison.OrdinalIgnoreCase))
		{
			logger.LogWarning(ex,
				"Не удалось разобрать HTML при редактировании сообщения {MessageId} в чате {ChatId}, использую запасной текст",
				messageId, chatId);
			await EditHtmlAsync(botClient, chatId, messageId, fallbackHtmlText, replyMarkup, ct);
		}
	}

	/// <summary>
	///     Безопасно удаляет указанные сообщения из чата
	/// </summary>
	/// <param name="botClient"></param>
	/// <param name="chatId"></param>
	/// <param name="messageIds"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	public async Task TryDeleteMessagesAsync(
		ITelegramBotClient botClient,
		long chatId,
		IEnumerable<int> messageIds,
		CancellationToken ct = default
	)
	{
		foreach (var messageId in messageIds.Distinct())
		{
			try
			{
				await botClient.DeleteMessage(chatId, messageId, cancellationToken: ct);
			}
			catch (Exception ex) when (ex is not OperationCanceledException)
			{
				logger.LogDebug(ex, "Не удалось удалить сообщение {MessageId} в чате {ChatId}", messageId, chatId);
			}
		}
	}

	/// <summary>
	///     Отправляет медиа-превью поста (фото, видео или альбом по частям до 10 файлов)
	/// </summary>
	/// <param name="botClient"></param>
	/// <param name="chatId"></param>
	/// <param name="media"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	public async Task<MediaPreviewResult> TrySendMediaPreviewAsync(
		ITelegramBotClient botClient,
		long chatId,
		IReadOnlyList<BotPostMediaView> media,
		CancellationToken ct = default
	)
	{
		if (media.Count == 0)
		{
			return new MediaPreviewResult(true, []);
		}

		List<int> sentIds = [];
		try
		{
			foreach (var chunk in media.Chunk(10))
			{
				if (chunk.Length == 1)
				{
					var item = chunk[0];
					var file = InputFile.FromFileId(item.TgFileId);
					var sent = item.IsVideo
						? await botClient.SendVideo(chatId, file, cancellationToken: ct)
						: await botClient.SendPhoto(chatId, file, cancellationToken: ct);
					sentIds.Add(sent.MessageId);
				}
				else
				{
					var album = chunk
						.Select<BotPostMediaView, IAlbumInputMedia>(item =>
						{
							var file = InputFile.FromFileId(item.TgFileId);
							return item.IsVideo ? new InputMediaVideo(file) : new InputMediaPhoto(file);
						})
						.ToList();

					var messages = await botClient.SendMediaGroup(chatId, album, cancellationToken: ct);
					sentIds.AddRange(messages.Select(m => m.MessageId));
				}
			}

			return new MediaPreviewResult(true, sentIds);
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			logger.LogWarning(ex, "Не удалось отправить медиа-превью поста в чат {ChatId}", chatId);
			return new MediaPreviewResult(false, sentIds);
		}
	}

	/// <summary>
	///     Отправляет одиночное фото или видео с HTML-подписью и inline-клавиатурой
	/// </summary>
	/// <param name="botClient"></param>
	/// <param name="chatId"></param>
	/// <param name="media"></param>
	/// <param name="htmlCaption"></param>
	/// <param name="fallbackHtmlCaption"></param>
	/// <param name="replyMarkup"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	public async Task<MediaCaptionSendResult> TrySendSingleMediaWithCaptionAsync(
		ITelegramBotClient botClient,
		long chatId,
		BotPostMediaView media,
		string htmlCaption,
		string fallbackHtmlCaption,
		InlineKeyboardMarkup? replyMarkup = null,
		CancellationToken ct = default
	)
	{
		try
		{
			var message = await SendSingleMediaAsync(botClient, chatId, media, htmlCaption, replyMarkup, ct);
			return new MediaCaptionSendResult(MediaCaptionSendStatus.Sent, message);
		}
		catch (ApiRequestException ex) when (ex.Message.Contains("can't parse entities",
			StringComparison.OrdinalIgnoreCase))
		{
			logger.LogWarning(ex,
				"Не удалось разобрать HTML при отправке подписи к медиа в чат {ChatId}, использую запасной текст",
				chatId);
			try
			{
				var message = await SendSingleMediaAsync(
					botClient, chatId, media, fallbackHtmlCaption, replyMarkup, ct);
				return new MediaCaptionSendResult(MediaCaptionSendStatus.Sent, message);
			}
			catch (ApiRequestException fallbackEx) when (IsCaptionTooLong(fallbackEx))
			{
				return new MediaCaptionSendResult(MediaCaptionSendStatus.CaptionTooLong, null);
			}
			catch (Exception fallbackEx) when (fallbackEx is not OperationCanceledException)
			{
				logger.LogWarning(fallbackEx, "Не удалось отправить медиа с запасной подписью в чат {ChatId}", chatId);
				return new MediaCaptionSendResult(MediaCaptionSendStatus.Failed, null);
			}
		}
		catch (ApiRequestException ex) when (IsCaptionTooLong(ex))
		{
			return new MediaCaptionSendResult(MediaCaptionSendStatus.CaptionTooLong, null);
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			logger.LogWarning(ex, "Не удалось отправить медиа с подписью в чат {ChatId}", chatId);
			return new MediaCaptionSendResult(MediaCaptionSendStatus.Failed, null);
		}
	}

	private static Task<Message> SendSingleMediaAsync(
		ITelegramBotClient botClient,
		long chatId,
		BotPostMediaView media,
		string caption,
		InlineKeyboardMarkup? replyMarkup,
		CancellationToken ct
	)
	{
		var file = InputFile.FromFileId(media.TgFileId);
		return media.IsVideo
			? botClient.SendVideo(
				chatId,
				file,
				caption: caption,
				parseMode: ParseMode.Html,
				replyMarkup: replyMarkup,
				cancellationToken: ct)
			: botClient.SendPhoto(
				chatId,
				file,
				caption: caption,
				parseMode: ParseMode.Html,
				replyMarkup: replyMarkup,
				cancellationToken: ct);
	}

	private static bool IsCaptionTooLong(ApiRequestException ex) =>
		ex.Message.Contains("caption is too long", StringComparison.OrdinalIgnoreCase);

	/// <summary>
	///     Безопасно отвечает на нажатие inline-кнопки
	/// </summary>
	/// <param name="botClient"></param>
	/// <param name="callbackQueryId"></param>
	/// <param name="text"></param>
	/// <param name="showAlert"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	public async Task AnswerCallbackAsync(
		ITelegramBotClient botClient,
		string callbackQueryId,
		string? text = null,
		bool showAlert = false,
		CancellationToken ct = default
	)
	{
		try
		{
			await botClient.AnswerCallbackQuery(
				callbackQueryId,
				text: text,
				showAlert: showAlert,
				cancellationToken: ct);
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			logger.LogDebug(ex, "Не удалось ответить на callback {CallbackQueryId}", callbackQueryId);
		}
	}
}

internal sealed record MediaPreviewResult(bool IsSuccess, IReadOnlyList<int> MessageIds);

internal enum MediaCaptionSendStatus
{
	Sent,
	CaptionTooLong,
	Failed
}

internal sealed record MediaCaptionSendResult(MediaCaptionSendStatus Status, Message? Message);
