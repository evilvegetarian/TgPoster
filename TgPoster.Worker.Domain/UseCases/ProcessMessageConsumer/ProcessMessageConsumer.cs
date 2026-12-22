using MassTransit;
using Microsoft.Extensions.Logging;
using Security.Cryptography;
using Shared.Services;
using Shared.Telegram;
using Shared.Video;
using Telegram.Bot;
using Telegram.Bot.Types;
using TgPoster.Telegram.Abstractions;
using TgPoster.Telegram.Models;
using TgPoster.Worker.Domain.ConfigModels;
using TgPoster.Worker.Domain.UseCases.ParseChannel;

namespace TgPoster.Worker.Domain.UseCases.ProcessMessageConsumer;

internal sealed class ProcessMessageConsumer(
	VideoService videoService,
	ICryptoAES cryptoAes,
	TelegramOptions telegramOptions,
	TelegramExecuteServices telegramExecuteServices,
	TimePostingService timePostingService,
	IProcessMessageConsumerStorage storage,
	ITelegramMessageService tgMessages,
	TelegramBotManager botManager,
	IPublishEndpoint publishEndpoint,
	ILogger<ProcessMessageConsumer> logger
) : IConsumer<ProcessMessage>
{
	public async Task Consume(ConsumeContext<ProcessMessage> context)
	{
		var command = context.Message;
		var sourceMessageId = command.Messages.Min(m => m.Id);

		// Повторная доставка той же команды или повторный парсинг не должны создавать второй пост
		if (await storage.IsSourceMessageParsedAsync(command.Id, sourceMessageId, context.CancellationToken))
		{
			logger.LogInformation("Сообщение {SourceMessageId} источника {SettingId} уже спарсено, пропускаем",
				sourceMessageId, command.Id);
			return;
		}

		var parameters = await storage.GetChannelParsingParametersAsync(command.Id, context.CancellationToken);
		var channelName = parameters!.ChannelName;
		var chatId = parameters.ChatId;
		var isNeedVerified = parameters.IsNeedVerified;
		var scheduleId = parameters.ScheduleId;
		var deleteMedia = parameters.DeleteMedia;
		var deleteText = parameters.DeleteText;
		var encryptedToken = parameters.Token;
		var useAi = parameters.UseAi
		            && !string.IsNullOrWhiteSpace(parameters.TokenOpenRouter)
		            && !string.IsNullOrWhiteSpace(parameters.ModelOpenRouter);

		var ct = context.CancellationToken;

		var token = cryptoAes.Decrypt(telegramOptions.SecretKey, encryptedToken);
		var telegramBot = botManager.GetClient(token);

		var sessionId = parameters.TelegramSessionId;

		var resolveResult = await tgMessages.ResolveChannelAsync(sessionId, channelName, ct);
		if (!resolveResult.IsSuccess)
		{
			logger.LogError("Не удалось найти канал по имени: {ChannelName} ({Status})",
				channelName, resolveResult.Status);
			return;
		}

		var channel = resolveResult.Value!;
		var channelPeer = channel.Peer;

		var messageDto = new MessageDto
		{
			IsNeedVerified = isNeedVerified,
			TranslationLanguage = parameters.TranslationLanguage,
			TranslationSeparator = parameters.TranslationSeparator,
			ScheduleId = scheduleId,
			ChannelParsingSettingId = command.Id,
			SourceMessageId = sourceMessageId
		};

		var downloadedMedia = new List<DownloadedMedia>();
		try
		{
			foreach (var part in command.Messages)
			{
				await Task.Delay(2000, ct);
				var messageResult = await tgMessages.GetChannelMessageAsync(sessionId, channelPeer, part.Id, ct);
				if (!messageResult.IsSuccess || messageResult.Value is not { } message)
				{
					continue;
				}

				if (!deleteMedia && message.Media is { } media)
				{
					if (part.IsPhoto && media.Type == TelegramMediaType.Photo)
					{
						var stream = new MemoryStream();
						var downloadResult = await tgMessages.DownloadMediaAsync(
							sessionId, channelPeer, part.Id, media, stream, ct);
						if (!downloadResult.IsSuccess)
						{
							logger.LogWarning("Не удалось скачать фото для сообщения {MessageId}: {Status} {Error}",
								part.Id, downloadResult.Status, downloadResult.ErrorMessage);
							await stream.DisposeAsync();
							continue;
						}

						stream.Position = 0;
						downloadedMedia.Add(new DownloadedMedia
						{
							Stream = stream, IsPhoto = true, MimeType = "image/jpeg"
						});
					}
					else if (part.IsVideo
					         && media.Type is TelegramMediaType.Video or TelegramMediaType.Document)
					{
						var stream = new MemoryStream();
						var downloadResult = await tgMessages.DownloadMediaAsync(
							sessionId, channelPeer, part.Id, media, stream, ct);
						if (!downloadResult.IsSuccess)
						{
							logger.LogWarning("Не удалось скачать видео для сообщения {MessageId}: {Status} {Error}",
								part.Id, downloadResult.Status, downloadResult.ErrorMessage);
							await stream.DisposeAsync();
							continue;
						}

						stream.Position = 0;
						downloadedMedia.Add(new DownloadedMedia
						{
							Stream = stream, IsVideo = true, MimeType = media.MimeType ?? "video/mp4"
						});
					}
				}

				// У альбома подпись для перевода часто есть только у первого файла
				if (parameters.TranslationLanguage is null || !string.IsNullOrWhiteSpace(message.Text))
					messageDto.Text = !deleteText && !string.IsNullOrEmpty(message.Text) ? message.Text : null;
			}

			var messagesToDelete = new List<int>();

			if (!deleteMedia && downloadedMedia.Count > 0)
			{
				await Task.Delay(3000, ct);

				var photos = downloadedMedia.Where(m => m.IsPhoto).ToList();
				var videos = downloadedMedia.Where(m => m.IsVideo).ToList();

				if (photos.Count > 1)
				{
					var botMessages = await telegramExecuteServices.SendMedia(
						telegramBot,
						chatId,
						() => photos
							.Select(p => (IAlbumInputMedia)new InputMediaPhoto(new InputFileStream(p.OpenRead())))
							.ToList(),
						5,
						ct);

					foreach (var msg in botMessages)
					{
						var photoId = msg.Photo?
							.OrderByDescending(x => x.FileSize)
							.Select(x => x.FileId)
							.FirstOrDefault();
						if (photoId is not null)
						{
							messageDto.Media.Add(new MediaDto { FileId = photoId, MimeType = "image/jpeg" });
						}

						messagesToDelete.Add(msg.MessageId);
					}
				}
				else if (photos.Count == 1)
				{
					var photo = photos[0];
					var photoMessage = await telegramExecuteServices.SendPhoto(
						telegramBot, chatId, () => new InputFileStream(photo.OpenRead()), 5, ct);

					var photoId = photoMessage.Photo?
						.OrderByDescending(x => x.FileSize)
						.Select(x => x.FileId)
						.FirstOrDefault();
					if (photoId is not null)
					{
						messageDto.Media.Add(new MediaDto { FileId = photoId, MimeType = "image/jpeg" });
					}

					messagesToDelete.Add(photoMessage.MessageId);
				}

				foreach (var video in videos)
				{
					if (photos.Count > 0 || videos.IndexOf(video) > 0)
					{
						await Task.Delay(2000, ct);
					}

					video.Stream.Position = 0;
					var previews = await videoService.ExtractScreenshotsAsync(video.Stream, 3);
					video.Stream.Position = 0;

					var botMessages = await telegramExecuteServices.SendMedia(
						telegramBot,
						chatId,
						() =>
						{
							List<IAlbumInputMedia> album =
								[new InputMediaVideo(new InputFileStream(video.OpenRead(), "video.mp4"))];
							album.AddRange(previews.Select(preview =>
								(IAlbumInputMedia)new InputMediaPhoto(new InputFileStream(OpenRead(preview)))));
							return album;
						},
						5,
						ct);

					var previewPhotoIds = botMessages
						.Select(m => m.Photo?
							.OrderByDescending(x => x.FileSize)
							.Select(x => x.FileId)
							.FirstOrDefault())
						.Where(x => x != null)
						.Distinct().ToList();
					var videoId = botMessages.Select(m => m.Video?.FileId).FirstOrDefault(v => v != null);

					messagesToDelete.AddRange(botMessages.Select(m => m.MessageId));

					if (videoId is not null)
					{
						messageDto.Media.Add(new MediaDto
						{
							MimeType = video.MimeType,
							FileId = videoId,
							PreviewPhotoIds = previewPhotoIds!
						});
					}

					foreach (var preview in previews)
					{
						await preview.DisposeAsync();
					}
				}

				foreach (var msgId in messagesToDelete)
				{
					await telegramBot.DeleteMessage(chatId, msgId, ct);
				}
			}
		}
		catch (Exception e)
		{
			logger.LogError(e, "Ошибка во время обработки медиа для ScheduleId: {ScheduleId}", scheduleId);
			throw;
		}
		finally
		{
			foreach (var media in downloadedMedia)
			{
				await media.DisposeAsync();
			}
		}

		if (messageDto.Media.Count > 0 || !string.IsNullOrEmpty(messageDto.Text))
		{
			var lastMessageTimePosting = await storage.GeLastMessageTimePostingAsync(scheduleId, ct);
			var scheduleTime = await storage.GetScheduleTimeAsync(scheduleId, ct);
			var postingTime = timePostingService.GetTimeForPosting(
				1, scheduleTime, lastMessageTimePosting, parameters.TimeJitterMinutes);
			messageDto.TimePosting = postingTime.First();
			var createdMessageId = await storage.CreateMessageAsync(messageDto, ct);
			if (useAi && createdMessageId is { } messageId)
			{
				await publishEndpoint.Publish(new GenerateMessageAiContentContract { MessageId = messageId }, ct);
			}
			else if (createdMessageId is { } id && parameters.TranslationLanguage is not null
			         && !string.IsNullOrWhiteSpace(messageDto.Text))
			{
				await publishEndpoint.Publish(new TranslateMessageContract(id), ct);
			}
		}
	}

	/// <summary>
	///     Создаёт одноразовую обёртку для чтения поверх буфера исходного потока.
	///     HttpClient закрывает переданные ему потоки после завершения запроса, поэтому каждая попытка
	///     отправки должна получать собственную обёртку. Копирования данных не происходит — буфер общий
	/// </summary>
	/// <param name="source">Исходный поток с содержимым медиа</param>
	/// <returns>Поток только для чтения поверх того же буфера</returns>
	private static MemoryStream OpenRead(MemoryStream source)
	{
		return new MemoryStream(source.GetBuffer(), 0, (int)source.Length, false, true);
	}

	private sealed class DownloadedMedia : IAsyncDisposable
	{
		public required MemoryStream Stream { get; init; }
		public bool IsPhoto { get; init; }
		public bool IsVideo { get; init; }
		public required string MimeType { get; init; }

		public ValueTask DisposeAsync() => Stream.DisposeAsync();

		/// <summary>
		///     Возвращает свежий поток для чтения содержимого — по одному на каждую попытку отправки
		/// </summary>
		/// <returns>Поток только для чтения поверх буфера скачанного медиа</returns>
		public MemoryStream OpenRead() => ProcessMessageConsumer.OpenRead(Stream);
	}
}