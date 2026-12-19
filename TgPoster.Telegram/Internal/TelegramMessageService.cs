using Microsoft.Extensions.Logging;
using TgPoster.Telegram.Abstractions;
using TgPoster.Telegram.Internal.Mapping;
using TgPoster.Telegram.Models;
using TL;
using WTelegram;

namespace TgPoster.Telegram.Internal;

internal sealed class TelegramMessageService(
	ILogger<TelegramMessageService> logger,
	ITelegramClientResolver clientResolver,
	ITelegramSessionAlertService alertService) : ITelegramMessageService
{
	private const int MaxFloodWaitSeconds = 60;

	/// <summary>
	/// Ошибка означает, что именно этот аккаунт забанен, исключён или ограничен в чате. Другой аккаунт туда напишет
	/// </summary>
	/// <param name="message"></param>
	/// <returns></returns>
	private static bool IsAccountBanned(string message) =>
		message is "CHANNEL_PRIVATE" or "USER_BANNED_IN_CHANNEL" or "CHAT_RESTRICTED";

	/// <summary>
	/// Ошибка означает, что писать в чат нельзя никому из рядовых участников: это настройка чата, а не бан аккаунта
	/// </summary>
	/// <param name="message"></param>
	/// <returns></returns>
	private static bool IsWriteForbidden(string message) =>
		message is "CHAT_WRITE_FORBIDDEN" or "CHAT_SEND_PLAIN_FORBIDDEN"
		|| message.StartsWith("ALLOW_PAYMENT_REQUIRED", StringComparison.Ordinal);

	/// <summary>
	/// Ошибка означает, что в чате запрещено отправлять медиа: фото, видео, документы, стикеры и т.п.
	/// Проверять после <see cref="IsWriteForbidden" />: CHAT_SEND_PLAIN_FORBIDDEN подходит под оба шаблона
	/// </summary>
	/// <param name="message"></param>
	/// <returns></returns>
	private static bool IsMediaForbidden(string message) =>
		message.StartsWith("CHAT_SEND_", StringComparison.Ordinal)
		&& message.EndsWith("_FORBIDDEN", StringComparison.Ordinal);

	/// <summary>
	///     Ошибка означает, что сессия недействительна и требует переавторизации
	/// </summary>
	/// <param name="message">Текст RPC-ошибки Telegram</param>
	/// <returns>true, если сессия «мертва»</returns>
	private static bool IsSessionDead(string message) =>
		message is "AUTH_KEY_UNREGISTERED" or "SESSION_REVOKED" or "SESSION_EXPIRED"
			or "USER_DEACTIVATED" or "USER_DEACTIVATED_BAN";

	public async Task<TelegramOperationResult<TelegramChatInfo>> ResolveChannelAsync(
		Guid sessionId,
		string username,
		CancellationToken ct = default,
		bool waitOnFloodWait = false
	)
	{
		var raw = await ExecuteWithClientAsync(
			sessionId,
			client => client.Contacts_ResolveUsername(username),
			$"ResolveChannel({username})",
			waitOnFloodWait,
			ct);

		if (!raw.IsSuccess)
		{
			return TelegramOperationResult<TelegramChatInfo>.Failed(raw.Status, raw.ErrorMessage, raw.FloodWaitSeconds);
		}

		if (raw.Value?.Chat is Channel channel)
		{
			return TelegramOperationResult<TelegramChatInfo>.Success(ChatMapper.FromChannel(channel));
		}

		// Канал есть, но этому аккаунту закрыт: бан аккаунта, а не пропавший канал. Id отдаём, чтобы бан
		// записался за аккаунтом, а канал не считался недоступным для всех
		if (raw.Value?.Chat is ChannelForbidden forbidden)
		{
			logger.LogWarning("Telegram ResolveChannel({Username}): канал недоступен аккаунту (ChannelForbidden)",
				username);
			return new TelegramOperationResult<TelegramChatInfo>
			{
				Status = TelegramOperationStatus.ChannelBanned,
				ErrorMessage = "CHANNEL_FORBIDDEN",
				Value = new TelegramChatInfo
				{
					Id = forbidden.id,
					AccessHash = forbidden.access_hash,
					Title = forbidden.title,
					Peer = TelegramPeer.Channel(forbidden.id, forbidden.access_hash)
				}
			};
		}

		logger.LogWarning("Telegram ResolveChannel({Username}): не Channel — трактуем как UsernameNotFound", username);
		return TelegramOperationResult<TelegramChatInfo>.Failed(TelegramOperationStatus.UsernameNotFound);
	}

	public Task<TelegramOperationResult<IReadOnlyList<TelegramChatInfo>>> GetChannelRecommendationsAsync(
		Guid sessionId, TelegramPeer channel, CancellationToken ct) =>
		ExecuteWithClientAsync<IReadOnlyList<TelegramChatInfo>>(sessionId, async client =>
		{
			var result = await client.Channels_GetChannelRecommendations(PeerMapper.ToInputChannel(channel));
			return result.chats.Values.OfType<Channel>()
				.Where(c => c.IsChannel && !c.IsGroup && !string.IsNullOrEmpty(c.MainUsername))
				.Select(ChatMapper.FromChannel)
				.ToList();
		}, "GetChannelRecommendations", false, ct);

	public async Task<TelegramOperationResult<IReadOnlyList<TelegramChatInfo>>> GetAllDialogsAsync(
		Guid sessionId,
		CancellationToken ct = default,
		bool waitOnFloodWait = true
	)
	{
		var raw = await ExecuteWithClientAsync(
			sessionId,
			client => client.Messages_GetAllDialogs(),
			"GetAllDialogs",
			waitOnFloodWait,
			ct);

		if (!raw.IsSuccess)
		{
			return TelegramOperationResult<IReadOnlyList<TelegramChatInfo>>.Failed(
				raw.Status, raw.ErrorMessage, raw.FloodWaitSeconds);
		}

		var list = raw.Value!.chats.Values
			.Select(ChatMapper.SafeMap)
			.Where(c => c is not null)
			.Select(c => c!)
			.ToList();

		return TelegramOperationResult<IReadOnlyList<TelegramChatInfo>>.Success(list);
	}

	public async Task<TelegramOperationResult<IReadOnlyList<TelegramChatInfo>>> GetJoinedChatsAsync(
		Guid sessionId,
		CancellationToken ct = default,
		bool waitOnFloodWait = false
	)
	{
		// В отличие от GetAllDialogs, здесь только чаты, где аккаунт участник: в chats диалогов
		// попадают и каналы, которые всего лишь упомянуты в последних сообщениях.
		// Список приходит одним запросом, поэтому активный чат не теряется, как при постраничном
		// чтении диалогов, где он уезжает вверх списка между страницами
		var raw = await ExecuteWithClientAsync(
			sessionId,
			client => client.Messages_GetAllChats(),
			"GetAllChats",
			waitOnFloodWait,
			ct);

		if (!raw.IsSuccess)
		{
			return TelegramOperationResult<IReadOnlyList<TelegramChatInfo>>.Failed(
				raw.Status, raw.ErrorMessage, raw.FloodWaitSeconds);
		}

		var list = raw.Value!.chats.Values
			.Where(c => c.IsActive)
			.Select(ChatMapper.SafeMap)
			.Where(c => c is not null)
			.Select(c => c!)
			.ToList();

		return TelegramOperationResult<IReadOnlyList<TelegramChatInfo>>.Success(list);
	}

	public async Task<TelegramOperationResult<TelegramJoinedChats>> GetChatMembershipAsync(
		Guid sessionId,
		CancellationToken ct = default,
		bool waitOnFloodWait = false
	)
	{
		var raw = await ExecuteWithClientAsync(
			sessionId,
			client => client.Messages_GetAllChats(),
			"GetAllChats",
			waitOnFloodWait,
			ct);

		if (!raw.IsSuccess)
		{
			return TelegramOperationResult<TelegramJoinedChats>.Failed(
				raw.Status, raw.ErrorMessage, raw.FloodWaitSeconds);
		}

		var chats = raw.Value!.chats.Values;
		return TelegramOperationResult<TelegramJoinedChats>.Success(new TelegramJoinedChats
		{
			Chats = chats
				.Where(c => c.IsActive)
				.Select(ChatMapper.SafeMap)
				.Where(c => c is not null)
				.Select(c => c!)
				.DistinctBy(c => c.Id)
				.ToDictionary(c => c.Id),
			ForbiddenChatIds = chats
				.Where(c => c is ChannelForbidden or ChatForbidden)
				.Select(c => c.ID)
				.ToHashSet()
		});
	}

	public Task<TelegramOperationResult<bool>> LeaveChatAsync(
		Guid sessionId,
		TelegramPeer peer,
		CancellationToken ct = default
	)
	{
		return ExecuteWithClientAsync(
			sessionId,
			async client =>
			{
				try
				{
					if (peer.Type == TelegramPeerType.Chat)
					{
						await client.Messages_DeleteChatUser(peer.Id, new InputUserSelf());
					}
					else
					{
						await client.Channels_LeaveChannel(PeerMapper.ToInputChannel(peer));
					}

					return true;
				}
				catch (RpcException ex) when (ex.Message is "USER_NOT_PARTICIPANT" or "CHANNEL_PRIVATE")
				{
					// Аккаунт уже вышел, его исключили или канал закрылся — цель достигнута
					return false;
				}
			},
			$"LeaveChat({peer.Type} {peer.Id})",
			false,
			ct);
	}

	public async Task<TelegramOperationResult<TelegramHistoryPage>> GetHistoryAsync(
		Guid sessionId,
		TelegramPeer peer,
		int limit,
		int offsetId = 0,
		DateTime? offsetDate = null,
		int minId = 0,
		CancellationToken ct = default,
		bool waitOnFloodWait = true
	)
	{
		var raw = await ExecuteWithClientAsync(
			sessionId,
			client => client.Messages_GetHistory(
				PeerMapper.ToInputPeer(peer),
				limit: limit,
				offset_id: offsetId,
				offset_date: offsetDate ?? default,
				min_id: minId),
			"GetHistory",
			waitOnFloodWait,
			ct);

		return raw.IsSuccess
			? TelegramOperationResult<TelegramHistoryPage>.Success(MessageMapper.MapPage(raw.Value!))
			: TelegramOperationResult<TelegramHistoryPage>.Failed(raw.Status, raw.ErrorMessage, raw.FloodWaitSeconds);
	}

	public async Task<TelegramOperationResult<TelegramHistoryPage>> SearchMessagesAsync(
		Guid sessionId,
		TelegramPeer peer,
		TelegramMessageFilter filter,
		int limit,
		int offsetId = 0,
		int minId = 0,
		int maxId = 0,
		string query = "",
		CancellationToken ct = default,
		bool waitOnFloodWait = true
	)
	{
		var rawFilter = FilterMapper.ToMessagesFilter(filter);
		var raw = await ExecuteWithClientAsync(
			sessionId,
			client => client.Messages_Search(
				PeerMapper.ToInputPeer(peer),
				query,
				rawFilter,
				default,
				default,
				offsetId,
				0,
				limit,
				maxId,
				minId,
				0),
			$"SearchMessages({filter})",
			waitOnFloodWait,
			ct);

		return raw.IsSuccess
			? TelegramOperationResult<TelegramHistoryPage>.Success(MessageMapper.MapPage(raw.Value!))
			: TelegramOperationResult<TelegramHistoryPage>.Failed(raw.Status, raw.ErrorMessage, raw.FloodWaitSeconds);
	}

	public async Task<TelegramOperationResult<TelegramMessage?>> GetChannelMessageAsync(
		Guid sessionId,
		TelegramPeer channel,
		int messageId,
		CancellationToken ct = default,
		bool waitOnFloodWait = false
	)
	{
		var raw = await ExecuteWithClientAsync(
			sessionId,
			async client =>
			{
				var result = await client.Channels_GetMessages(PeerMapper.ToInputChannel(channel), messageId);
				return result.Messages.FirstOrDefault() as Message;
			},
			$"GetChannelMessage({messageId})",
			waitOnFloodWait,
			ct);

		return raw.IsSuccess
			? TelegramOperationResult<TelegramMessage?>.Success(raw.Value is null ? null : MessageMapper.Map(raw.Value))
			: TelegramOperationResult<TelegramMessage?>.Failed(raw.Status, raw.ErrorMessage, raw.FloodWaitSeconds);
	}

	public Task<TelegramOperationResult<int?>> ForwardMessageAsync(
		Guid sessionId,
		TelegramPeer from,
		TelegramPeer to,
		int messageId,
		bool dropAuthor = false,
		bool dropMediaCaptions = false,
		CancellationToken ct = default,
		bool waitOnFloodWait = false
	) => ForwardMessagesAsync(sessionId, from, to, [messageId], dropAuthor, dropMediaCaptions, ct, waitOnFloodWait);

	public async Task<TelegramOperationResult<int?>> ForwardMessagesAsync(
		Guid sessionId,
		TelegramPeer from,
		TelegramPeer to,
		IReadOnlyList<int> messageIds,
		bool dropAuthor = false,
		bool dropMediaCaptions = false,
		CancellationToken ct = default,
		bool waitOnFloodWait = false
	)
	{
		if (messageIds.Count == 0)
		{
			return TelegramOperationResult<int?>.Failed(TelegramOperationStatus.UnknownError, "Список messageIds пуст");
		}

		return await ExecuteWithClientAsync(
			sessionId,
			async client =>
			{
				var randomIds = new long[messageIds.Count];
				for (var i = 0; i < randomIds.Length; i++)
				{
					randomIds[i] = Random.Shared.NextInt64();
				}

				var result = await client.Messages_ForwardMessages(
					PeerMapper.ToInputPeer(from),
					messageIds.ToArray(),
					to_peer: PeerMapper.ToInputPeer(to),
					random_id: randomIds,
					drop_author: dropAuthor,
					drop_media_captions: dropAuthor && dropMediaCaptions);

				return ExtractMessageId(result);
			},
			"ForwardMessages",
			waitOnFloodWait,
			ct);
	}

	public async Task<TelegramOperationResult<int?>> CacheMediaInSavedMessagesAsync(
		Guid sessionId,
		Stream fileStream,
		string fileName,
		string contentType,
		bool isVideo,
		CancellationToken ct = default,
		bool waitOnFloodWait = true
	)
	{
		return await ExecuteWithClientAsync(
			sessionId,
			async client =>
			{
				if (fileStream.CanSeek)
				{
					fileStream.Position = 0;
				}

				var inputFile = await client.UploadFileAsync(fileStream, fileName);
				InputMedia media = isVideo
					? new InputMediaUploadedDocument
					{
						file = inputFile,
						mime_type = string.IsNullOrWhiteSpace(contentType) ? "video/mp4" : contentType,
						attributes =
						[
							new DocumentAttributeFilename { file_name = fileName },
							new DocumentAttributeVideo { flags = DocumentAttributeVideo.Flags.supports_streaming }
						]
					}
					: new InputMediaUploadedPhoto { file = inputFile };

				var result = await client.Messages_SendMedia(
					InputPeer.Self,
					media,
					string.Empty,
					Random.Shared.NextInt64());

				return ExtractMessageId(result);
			},
			$"CacheMediaInSavedMessages({fileName})",
			waitOnFloodWait,
			ct);
	}

	public async Task<TelegramOperationResult<int?>> SendNativeFromSavedMessagesAsync(
		Guid sessionId,
		TelegramPeer to,
		string? htmlText,
		IReadOnlyList<int> savedMessageIds,
		CancellationToken ct = default,
		bool waitOnFloodWait = false
	)
	{
		var client = await clientResolver.GetClientAsync(sessionId, ct);
		if (client is null)
		{
			logger.LogWarning("Telegram SendNativeFromSavedMessages: не удалось получить клиент для сессии {SessionId}",
				sessionId);
			return TelegramOperationResult<int?>.Failed(TelegramOperationStatus.SessionNotFound,
				$"Сессия {sessionId} не найдена или неактивна");
		}

		var result = await ExecuteAsync(sessionId, async () =>
		{
			List<InputMedia> medias = [];
			if (savedMessageIds.Count > 0)
			{
				var inputMessages = savedMessageIds.Select(id => (InputMessage)new InputMessageID { id = id }).ToArray();
				var fetched = await client.Messages_GetMessages(inputMessages);
				var byId = fetched.Messages
					.OfType<Message>()
					.ToDictionary(m => m.id);

				foreach (var savedId in savedMessageIds)
				{
					if (!byId.TryGetValue(savedId, out var msg) || TryExtractInputMedia(msg.media) is not { } inputMedia)
					{
						return (MissingMedia: true, SentId: (int?)null);
					}

					medias.Add(inputMedia);
				}
			}

			var sentId = await SendResolvedMediaOrTextAsync(client, PeerMapper.ToInputPeer(to), medias, htmlText);
			return (MissingMedia: false, SentId: sentId);
		}, "SendNativeFromSavedMessages", waitOnFloodWait, ct);

		if (!result.IsSuccess)
		{
			return TelegramOperationResult<int?>.Failed(result.Status, result.ErrorMessage, result.FloodWaitSeconds);
		}

		return result.Value.MissingMedia
			? TelegramOperationResult<int?>.Failed(TelegramOperationStatus.AccessDenied, "SAVED_MEDIA_MISSING")
			: TelegramOperationResult<int?>.Success(result.Value.SentId);
	}

	public async Task<TelegramOperationResult<int?>> SendChannelPostAsNativeAsync(
		Guid sessionId,
		TelegramPeer sourceChannel,
		TelegramPeer to,
		IReadOnlyList<int> sourceMediaMessageIds,
		string? htmlText,
		CancellationToken ct = default,
		bool waitOnFloodWait = false
	)
	{
		return await ExecuteWithClientAsync(
			sessionId,
			async client =>
			{
				List<InputMedia> medias = [];
				if (sourceMediaMessageIds.Count > 0)
				{
					var inputMessages = sourceMediaMessageIds
						.Select(id => (InputMessage)new InputMessageID { id = id })
						.ToArray();
					var fetched = await client.Channels_GetMessages(PeerMapper.ToInputChannel(sourceChannel), inputMessages);
					var byId = fetched.Messages
						.OfType<Message>()
						.ToDictionary(m => m.id);

					foreach (var msgId in sourceMediaMessageIds)
					{
						if (byId.TryGetValue(msgId, out var msg) && TryExtractInputMedia(msg.media) is { } inputMedia)
						{
							medias.Add(inputMedia);
						}
					}
				}

				return await SendResolvedMediaOrTextAsync(client, PeerMapper.ToInputPeer(to), medias, htmlText);
			},
			"SendChannelPostAsNative",
			waitOnFloodWait,
			ct);
	}

	private static InputMedia? TryExtractInputMedia(MessageMedia? media) => media switch
	{
		MessageMediaPhoto { photo: Photo photo } => new InputMediaPhoto { id = photo },
		MessageMediaDocument { document: Document doc } => new InputMediaDocument { id = doc },
		_ => null
	};

	private static async Task<int?> SendResolvedMediaOrTextAsync(
		Client client,
		InputPeer inputPeer,
		IReadOnlyList<InputMedia> medias,
		string? htmlText
	)
	{
		const int maxCaptionLength = 1024;
		var text = htmlText ?? string.Empty;
		var entities = string.IsNullOrEmpty(text) ? null : client.HtmlToEntities(ref text);

		if (medias.Count == 0)
		{
			var textResult = await client.Messages_SendMessage(
				inputPeer,
				text,
				Random.Shared.NextInt64(),
				entities: entities);
			return ExtractMessageId(textResult);
		}

		var captionFits = text.Length <= maxCaptionLength;
		var captionText = captionFits ? text : string.Empty;
		var captionEntities = captionFits ? entities : null;

		int? firstSentId;
		if (medias.Count == 1)
		{
			var mediaResult = await client.Messages_SendMedia(
				inputPeer,
				medias[0],
				captionText,
				Random.Shared.NextInt64(),
				entities: captionEntities);
			firstSentId = ExtractMessageId(mediaResult);
		}
		else
		{
			var album = medias
				.Select((m, idx) => new InputSingleMedia
				{
					media = m,
					random_id = Random.Shared.NextInt64(),
					message = idx == 0 ? captionText : string.Empty,
					entities = idx == 0 ? captionEntities : null
				})
				.ToArray();

			var albumResult = await client.Messages_SendMultiMedia(inputPeer, album);
			firstSentId = ExtractMessageId(albumResult);
		}

		if (!captionFits && !string.IsNullOrEmpty(text))
		{
			await client.Messages_SendMessage(
				inputPeer,
				text,
				Random.Shared.NextInt64(),
				entities: entities);
		}

		return firstSentId;
	}

	public async Task<TelegramOperationResult<int?>> SendMessageAsync(
		Guid sessionId,
		TelegramPeer peer,
		string text,
		int? replyToMsgId = null,
		CancellationToken ct = default,
		bool waitOnFloodWait = false
	)
	{
		return await ExecuteWithClientAsync(
			sessionId,
			async client =>
			{
				var replyTo = replyToMsgId.HasValue
					? new InputReplyToMessage { reply_to_msg_id = replyToMsgId.Value }
					: null;

				var result = await client.Messages_SendMessage(
					PeerMapper.ToInputPeer(peer),
					text,
					reply_to: replyTo,
					random_id: Random.Shared.NextInt64());

				return ExtractMessageId(result);
			},
			"SendMessage",
			waitOnFloodWait,
			ct);
	}

	public async Task<TelegramOperationResult<int?>> GetDiscussionMessageIdAsync(
		Guid sessionId,
		TelegramPeer channelPeer,
		int postId,
		CancellationToken ct = default,
		bool waitOnFloodWait = false
	)
	{
		return await ExecuteWithClientAsync(
			sessionId,
			async client =>
			{
				var discussion =
					await client.Messages_GetDiscussionMessage(PeerMapper.ToInputPeer(channelPeer), postId);
				return discussion.messages.FirstOrDefault()?.ID;
			},
			$"GetDiscussionMessage({postId})",
			waitOnFloodWait,
			ct);
	}

	public async Task<TelegramOperationResult<string>> ExportMessageLinkAsync(
		Guid sessionId,
		TelegramPeer channel,
		int messageId,
		CancellationToken ct = default,
		bool waitOnFloodWait = false
	)
	{
		return await ExecuteWithClientAsync(
			sessionId,
			async client =>
			{
				var exported = await client.Channels_ExportMessageLink(PeerMapper.ToInputChannel(channel), messageId);
				return exported.link;
			},
			$"ExportMessageLink({messageId})",
			waitOnFloodWait,
			ct);
	}

	public async Task<TelegramOperationResult<int?>> GetFullChannelAsync(
		Guid sessionId,
		TelegramPeer channel,
		CancellationToken ct = default,
		bool waitOnFloodWait = false
	)
	{
		return await ExecuteWithClientAsync(
			sessionId,
			async client =>
			{
				var full = await client.Channels_GetFullChannel(PeerMapper.ToInputChannel(channel));
				return full.full_chat is ChannelFull cf ? (int?)cf.participants_count : null;
			},
			$"GetFullChannel({channel.Id})",
			waitOnFloodWait,
			ct);
	}

	public async Task<TelegramOperationResult> DownloadMediaAsync(
		Guid sessionId,
		TelegramPeer channel,
		int messageId,
		TelegramMessageMedia media,
		Stream target,
		CancellationToken ct = default,
		bool waitOnFloodWait = true
	)
	{
		if (media.Source is null)
		{
			return TelegramOperationResult.Failed(
				TelegramOperationStatus.UnknownError,
				"TelegramMessageMedia.Source отсутствует — медиа неизвестного типа");
		}

		var result = await ExecuteWithClientAsync(
			sessionId,
			async client =>
			{
				var inputChannel = PeerMapper.ToInputChannel(channel);
				try
				{
					await DownloadInternalAsync(client, media.Source, target);
				}
				catch (RpcException ex) when (ex.Message == "FILE_REFERENCE_EXPIRED")
				{
					var refreshed = await client.Channels_GetMessages(inputChannel, messageId);
					var refreshedMedia = (refreshed.Messages.FirstOrDefault() as Message)?.media;
					object? newSource = (refreshedMedia, media.Type) switch
					{
						(MessageMediaPhoto mp, TelegramMediaType.Photo) => mp.photo as Photo,
						(MessageMediaDocument md, TelegramMediaType.Video or TelegramMediaType.Document)
							=> md.document as Document,
						_ => null
					};
					if (newSource is null)
					{
						throw;
					}

					await DownloadInternalAsync(client, newSource, target);
				}

				return 0;
			},
			$"DownloadMedia(msg={messageId})",
			waitOnFloodWait,
			ct);

		return result.IsSuccess
			? TelegramOperationResult.Success()
			: TelegramOperationResult.Failed(result.Status, result.ErrorMessage, result.FloodWaitSeconds);
	}

	private static Task DownloadInternalAsync(Client client, object source, Stream target) => source switch
	{
		Photo photo => client.DownloadFileAsync(photo, target),
		Document doc => client.DownloadFileAsync(doc, target),
		_ => throw new InvalidOperationException($"Неизвестный тип медиа: {source.GetType().Name}")
	};

	private async Task<TelegramOperationResult<T>> ExecuteWithClientAsync<T>(
		Guid sessionId,
		Func<Client, Task<T>> action,
		string operation,
		bool waitOnFloodWait,
		CancellationToken ct
	)
	{
		var client = await clientResolver.GetClientAsync(sessionId, ct);
		if (client is null)
		{
			logger.LogWarning("Telegram {Operation}: не удалось получить клиент для сессии {SessionId}", operation,
				sessionId);
			return TelegramOperationResult<T>.Failed(TelegramOperationStatus.SessionNotFound,
				$"Сессия {sessionId} не найдена или неактивна");
		}

		return await ExecuteAsync(sessionId, () => action(client), operation, waitOnFloodWait, ct);
	}

	internal async Task<TelegramOperationResult<T>> ExecuteAsync<T>(
		Guid sessionId,
		Func<Task<T>> action,
		string operation,
		bool waitOnFloodWait,
		CancellationToken ct
	)
	{
		while (true)
		{
			try
			{
				var value = await action();
				return TelegramOperationResult<T>.Success(value);
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				throw;
			}
			catch (OperationCanceledException ex)
			{
				logger.LogWarning("Telegram {Operation}: внутренний таймаут WTelegram ({Error})", operation,
					ex.Message);
				return TelegramOperationResult<T>.Failed(TelegramOperationStatus.Timeout, ex.Message);
			}
			catch (RpcException ex) when (ex.Message is "USERNAME_NOT_OCCUPIED" or "USERNAME_INVALID")
			{
				logger.LogWarning("Telegram {Operation}: username не найден ({Error})", operation, ex.Message);
				return TelegramOperationResult<T>.Failed(TelegramOperationStatus.UsernameNotFound, ex.Message);
			}
			catch (RpcException ex) when (IsSessionDead(ex.Message))
			{
				logger.LogWarning("Telegram {Operation}: сессия недействительна ({Error})", operation, ex.Message);
				await alertService.NotifyAsync(sessionId, TelegramSessionProblem.AuthorizationRevoked, ex.Message, ct);
				return TelegramOperationResult<T>.Failed(TelegramOperationStatus.SessionNotFound, ex.Message);
			}
			catch (RpcException ex) when (IsAccountBanned(ex.Message))
			{
				logger.LogWarning("Telegram {Operation}: аккаунт заблокирован в чате ({Error})", operation,
					ex.Message);
				return TelegramOperationResult<T>.Failed(TelegramOperationStatus.ChannelBanned, ex.Message);
			}
			catch (RpcException ex) when (IsWriteForbidden(ex.Message))
			{
				logger.LogWarning("Telegram {Operation}: в чат нельзя писать ({Error})", operation, ex.Message);
				return TelegramOperationResult<T>.Failed(TelegramOperationStatus.NoWritePermission, ex.Message);
			}
			catch (RpcException ex) when (IsMediaForbidden(ex.Message))
			{
				logger.LogWarning("Telegram {Operation}: в чат нельзя отправлять медиа ({Error})", operation,
					ex.Message);
				return TelegramOperationResult<T>.Failed(TelegramOperationStatus.NoMediaPermission, ex.Message);
			}
			catch (RpcException ex) when (ex.Message is "TOPIC_CLOSED" or "TOPIC_DELETED")
			{
				logger.LogWarning("Telegram {Operation}: тема форума закрыта или удалена ({Error})", operation,
					ex.Message);
				return TelegramOperationResult<T>.Failed(TelegramOperationStatus.TopicClosed, ex.Message);
			}
			catch (RpcException ex) when (ex.Message is "CHAT_FORWARDS_RESTRICTED")
			{
				logger.LogWarning("Telegram {Operation}: пересылка из источника запрещена ({Error})", operation,
					ex.Message);
				return TelegramOperationResult<T>.Failed(TelegramOperationStatus.ForwardsRestricted, ex.Message);
			}
			catch (RpcException ex) when (ex.Message is "PEER_FLOOD")
			{
				logger.LogWarning("Telegram {Operation}: аккаунт ограничен за спам ({Error})", operation,
					ex.Message);
				await alertService.NotifyAsync(sessionId, TelegramSessionProblem.SpamRestricted, ex.Message, ct);
				return TelegramOperationResult<T>.Failed(TelegramOperationStatus.SpamRestricted, ex.Message);
			}
			catch (RpcException ex) when (ex.Message.StartsWith("FLOOD_WAIT"))
			{
				if (waitOnFloodWait && ex.X <= MaxFloodWaitSeconds)
				{
					logger.LogWarning("Telegram {Operation}: FLOOD_WAIT {Seconds}s, ждём и повторим", operation, ex.X);
					await Task.Delay(TimeSpan.FromSeconds(ex.X + 1), ct);
					continue;
				}

				logger.LogWarning("Telegram {Operation}: FLOOD_WAIT {Seconds}s, возвращаем FloodWait",
					operation, ex.X);
				await alertService.NotifyAsync(
					sessionId, TelegramSessionProblem.FloodWait, $"FLOOD_WAIT {ex.X} сек.", ct);
				return TelegramOperationResult<T>.Failed(TelegramOperationStatus.FloodWait, ex.Message, ex.X);
			}
			catch (RpcException ex) when (ex.Message.StartsWith("SLOWMODE_WAIT"))
			{
				logger.LogWarning("Telegram {Operation}: SLOWMODE_WAIT {Seconds}s, возвращаем SlowMode",
					operation, ex.X);
				return TelegramOperationResult<T>.Failed(TelegramOperationStatus.SlowMode, ex.Message, ex.X);
			}
			catch (RpcException ex) when (ex.Message is "CHANNEL_INVALID" or "PEER_ID_INVALID"
										  or "CHAT_ADMIN_REQUIRED" or "MESSAGE_ID_INVALID")
			{
				logger.LogWarning("Telegram {Operation}: доступ запрещён ({Error})", operation, ex.Message);
				return TelegramOperationResult<T>.Failed(TelegramOperationStatus.AccessDenied, ex.Message);
			}
			catch (RpcException ex)
			{
				logger.LogError(ex, "Telegram {Operation}: неизвестная RPC-ошибка ({Error})", operation, ex.Message);
				return TelegramOperationResult<T>.Failed(TelegramOperationStatus.UnknownError, ex.Message);
			}
			catch (Exception ex)
			{
				logger.LogError(ex, "Telegram {Operation}: непредвиденная ошибка", operation);
				return TelegramOperationResult<T>.Failed(TelegramOperationStatus.UnknownError, ex.Message);
			}
		}
	}

	private static int? ExtractMessageId(UpdatesBase? updates)
	{
		if (updates is null)
		{
			return null;
		}

		return updates.UpdateList
			.OfType<UpdateMessageID>()
			.FirstOrDefault()?.id;
	}
}
