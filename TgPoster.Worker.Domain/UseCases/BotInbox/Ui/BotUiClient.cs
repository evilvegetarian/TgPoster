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
	///     Отправляет медиа-превью поста (фото, видео или альбом по частям до 10 файлов)
	/// </summary>
	/// <param name="botClient"></param>
	/// <param name="chatId"></param>
	/// <param name="media"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	public async Task<bool> TrySendMediaPreviewAsync(
		ITelegramBotClient botClient,
		long chatId,
		IReadOnlyList<BotPostMediaView> media,
		CancellationToken ct = default
	)
	{
		if (media.Count == 0)
		{
			return true;
		}

		try
		{
			foreach (var chunk in media.Chunk(10))
			{
				if (chunk.Length == 1)
				{
					var item = chunk[0];
					var file = InputFile.FromFileId(item.TgFileId);
					if (item.IsVideo)
					{
						await botClient.SendVideo(chatId, file, cancellationToken: ct);
					}
					else
					{
						await botClient.SendPhoto(chatId, file, cancellationToken: ct);
					}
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

					await botClient.SendMediaGroup(chatId, album, cancellationToken: ct);
				}
			}

			return true;
		}
		catch (Exception ex) when (ex is not OperationCanceledException)
		{
			logger.LogWarning(ex, "Не удалось отправить медиа-превью поста в чат {ChatId}", chatId);
			return false;
		}
	}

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
