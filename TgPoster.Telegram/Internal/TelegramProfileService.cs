using Microsoft.Extensions.Logging;
using Shared.Enums;
using TgPoster.Exceptions.BadRequest;
using TgPoster.Exceptions.Base;
using TgPoster.Telegram.Abstractions;
using TgPoster.Telegram.Models;
using TL;
using WTelegram;

namespace TgPoster.Telegram.Internal;

internal sealed class TelegramProfileService(
	ITelegramClientResolver clientResolver,
	ITelegramSessionAlertService alertService,
	ILogger<TelegramProfileService> logger
) : ITelegramProfileService
{
	private const int StandardBioMaxLength = 70;
	private const int PremiumBioMaxLength = 140;

	public Task<TelegramAccountProfile> GetProfileAsync(Guid sessionId, CancellationToken ct = default)
	{
		return ExecuteWithClientAsync(sessionId, "GetProfile", BuildProfileAsync, ct);
	}

	public Task<TelegramAccountProfile> UpdateProfileAsync(
		Guid sessionId,
		TelegramProfileUpdate update,
		CancellationToken ct = default
	)
	{
		return ExecuteWithClientAsync(sessionId, "UpdateProfile", async client =>
		{
			var full = await client.Users_GetFullUser(InputUser.Self);
			var user = full.users[full.full_user.id];

			var maxBio = GetBioMaxLength(user);
			var firstName = update.FirstName;
			var lastName = update.LastName ?? string.Empty;
			var bio = update.Bio ?? string.Empty;

			if (bio.Length > maxBio)
			{
				throw new TelegramProfileException($"Описание «О себе» превышает лимит Telegram ({maxBio} символов)");
			}

			var profileChanged = !string.Equals(firstName, user.first_name ?? string.Empty, StringComparison.Ordinal)
			                     || !string.Equals(lastName, user.last_name ?? string.Empty, StringComparison.Ordinal)
			                     || !string.Equals(bio, full.full_user.about ?? string.Empty, StringComparison.Ordinal);

			if (profileChanged)
			{
				await client.Account_UpdateProfile(firstName, lastName, bio);
			}

			var currentPersonalId = full.full_user.personal_channel_id != 0
				? full.full_user.personal_channel_id
				: (long?)null;

			if (update.PersonalChannelId != currentPersonalId)
			{
				if (update.PersonalChannelId is null)
				{
					// В WTelegramClient 4.3.3 null сериализуется в inputChannelEmpty
					await client.Account_UpdatePersonalChannel(null);
				}
				else
				{
					var admined = await client.Channels_GetAdminedPublicChannels(for_personal: true);
					if (!admined.chats.TryGetValue(update.PersonalChannelId.Value, out var chatBase)
					    || chatBase is not Channel targetChannel)
					{
						throw new TelegramProfileException(
							"Выбранный канал недоступен: для закрепления в профиле аккаунт должен быть владельцем публичного канала");
					}

					await client.Account_UpdatePersonalChannel(targetChannel);
				}
			}

			return await BuildProfileAsync(client);
		}, ct);
	}

	public Task<TelegramAccountProfile> UploadAvatarAsync(
		Guid sessionId,
		Stream fileStream,
		string fileName,
		CancellationToken ct = default
	)
	{
		return ExecuteWithClientAsync(sessionId, "UploadAvatar", async client =>
		{
			var inputFile = await client.UploadFileAsync(fileStream, fileName);
			await client.Photos_UploadProfilePhoto(file: inputFile);
			return await BuildProfileAsync(client);
		}, ct);
	}

	public Task<TelegramAccountProfile> DeleteAvatarAsync(Guid sessionId, CancellationToken ct = default)
	{
		return ExecuteWithClientAsync(sessionId, "DeleteAvatar", async client =>
		{
			var full = await client.Users_GetFullUser(InputUser.Self);
			var photoToDelete = full.full_user.profile_photo as Photo;

			if (photoToDelete is null)
			{
				var userPhotos = await client.Photos_GetUserPhotos(InputUser.Self, limit: 1);
				photoToDelete = userPhotos.photos.OfType<Photo>().FirstOrDefault();
			}

			if (photoToDelete is not null)
			{
				await client.Photos_DeletePhotos([
					new InputPhoto
					{
						id = photoToDelete.id,
						access_hash = photoToDelete.access_hash,
						file_reference = photoToDelete.file_reference
					}
				]);
			}

			return await BuildProfileAsync(client);
		}, ct);
	}

	private async Task<TelegramAccountProfile> BuildProfileAsync(Client client)
	{
		var full = await client.Users_GetFullUser(InputUser.Self);
		var user = full.users[full.full_user.id];
		var isPremium = user.flags.HasFlag(User.Flags.premium);
		var bioMaxLength = isPremium ? PremiumBioMaxLength : StandardBioMaxLength;
		var personalChannelId = full.full_user.personal_channel_id != 0
			? full.full_user.personal_channel_id
			: (long?)null;

		var admined = await client.Channels_GetAdminedPublicChannels(for_personal: true);
		List<TelegramPersonalChannel> channels = admined.chats.Values
			.OfType<Channel>()
			.Where(ch => ch.IsChannel && !ch.IsGroup && !string.IsNullOrEmpty(ch.MainUsername))
			.Select(ch => new TelegramPersonalChannel(ch.ID, ch.Title, ch.MainUsername))
			.ToList();

		if (personalChannelId is { } currentId
		    && channels.All(ch => ch.Id != currentId)
		    && full.chats.TryGetValue(currentId, out var currentChat)
		    && currentChat is Channel currentChannel
		    && !string.IsNullOrEmpty(currentChannel.MainUsername))
		{
			channels.Add(new TelegramPersonalChannel(currentChannel.ID, currentChannel.Title, currentChannel.MainUsername));
		}

		channels = channels
			.OrderBy(ch => ch.Title, StringComparer.CurrentCultureIgnoreCase)
			.ToList();

		var hasAvatar = user.photo is UserProfilePhoto || full.full_user.profile_photo is Photo;
		string? avatarUrl = null;
		if (hasAvatar)
		{
			avatarUrl = await TryDownloadAvatarDataUrlAsync(client, user);
		}

		return new TelegramAccountProfile
		{
			FirstName = user.first_name ?? string.Empty,
			LastName = user.last_name,
			Username = user.MainUsername,
			Bio = full.full_user.about,
			IsPremium = isPremium,
			BioMaxLength = bioMaxLength,
			HasAvatar = hasAvatar,
			AvatarUrl = avatarUrl,
			PersonalChannelId = personalChannelId,
			AvailablePersonalChannels = channels
		};
	}

	private async Task<string?> TryDownloadAvatarDataUrlAsync(Client client, User user)
	{
		try
		{
			using var ms = new MemoryStream();
			var fileType = await client.DownloadProfilePhotoAsync(user, ms, false);
			if (ms.Length == 0)
			{
				return null;
			}

			var mime = fileType switch
			{
				Storage_FileType.png => "image/png",
				Storage_FileType.webp => "image/webp",
				Storage_FileType.gif => "image/gif",
				_ => "image/jpeg"
			};

			return $"data:{mime};base64,{Convert.ToBase64String(ms.ToArray())}";
		}
		catch (Exception ex)
		{
			logger.LogWarning(ex, "Не удалось загрузить превью аватарки профиля Telegram");
			return null;
		}
	}

	private async Task<T> ExecuteWithClientAsync<T>(
		Guid sessionId,
		string operation,
		Func<Client, Task<T>> action,
		CancellationToken ct
	)
	{
		var client = await clientResolver.GetClientAsync(sessionId, ct);
		if (client is null)
		{
			throw new TelegramAuthSessionNotFoundException(sessionId);
		}

		return await ExecuteCoreAsync(sessionId, operation, () => action(client), ct);
	}

	internal async Task<T> ExecuteCoreAsync<T>(
		Guid sessionId,
		string operation,
		Func<Task<T>> action,
		CancellationToken ct
	)
	{
		try
		{
			return await action();
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			throw;
		}
		catch (DomainException)
		{
			throw;
		}
		catch (OperationCanceledException ex)
		{
			logger.LogWarning(ex, "Telegram {Operation}: внутренний таймаут WTelegram для сессии {SessionId}",
				operation, sessionId);
			throw new TelegramProfileException("Превышено время ожидания ответа от Telegram");
		}
		catch (RpcException ex) when (IsSessionInvalid(ex))
		{
			logger.LogWarning(ex, "Telegram {Operation}: сессия {SessionId} недействительна ({Error})",
				operation, sessionId, ex.Message);
			await alertService.NotifyAsync(sessionId, TelegramSessionProblem.AuthorizationRevoked, ex.Message, ct);
			throw new TelegramProfileException(
				"Сессия Telegram недействительна или отозвана. Повторите авторизацию аккаунта");
		}
		catch (RpcException ex) when (ex.Message.StartsWith("FLOOD_WAIT", StringComparison.Ordinal))
		{
			logger.LogWarning(ex, "Telegram {Operation}: FLOOD_WAIT {Seconds} сек для сессии {SessionId}",
				operation, ex.X, sessionId);
			await alertService.NotifyAsync(
				sessionId, TelegramSessionProblem.FloodWait, $"FLOOD_WAIT {ex.X} сек.", ct);
			throw new TelegramProfileException(FormatFloodWaitMessage(ex.X));
		}
		catch (RpcException ex)
		{
			logger.LogWarning(ex, "Telegram {Operation}: RPC-ошибка {Error} для сессии {SessionId}",
				operation, ex.Message, sessionId);
			throw new TelegramProfileException(TranslateProfileRpcError(ex.Message));
		}
		catch (Exception ex)
		{
			logger.LogError(ex, "Telegram {Operation}: непредвиденная ошибка для сессии {SessionId}",
				operation, sessionId);
			throw new TelegramProfileException("Не удалось выполнить запрос к Telegram при работе с профилем");
		}
	}

	private static int GetBioMaxLength(User user) =>
		user.flags.HasFlag(User.Flags.premium) ? PremiumBioMaxLength : StandardBioMaxLength;

	private static bool IsSessionInvalid(RpcException ex) =>
		ex.Code == 401
		|| ex.Message is "AUTH_KEY_UNREGISTERED" or "SESSION_REVOKED" or "SESSION_EXPIRED"
			or "USER_DEACTIVATED" or "USER_DEACTIVATED_BAN";

	private static string FormatFloodWaitMessage(int seconds)
	{
		if (seconds <= 0)
		{
			return "Telegram временно ограничил запросы. Попробуйте позже";
		}

		if (seconds < 60)
		{
			return $"Telegram временно ограничил запросы. Повторите через {seconds} сек";
		}

		var minutes = (int)Math.Ceiling(seconds / 60d);
		return $"Telegram временно ограничил запросы. Повторите примерно через {minutes} мин";
	}

	private static string TranslateProfileRpcError(string error) => error switch
	{
		"FIRSTNAME_INVALID" => "Некорректное имя для профиля Telegram",
		"LASTNAME_INVALID" => "Некорректная фамилия для профиля Telegram",
		"ABOUT_TOO_LONG" => "Описание «О себе» превышает допустимую длину в Telegram",
		"PUBLIC_BROADCAST_EXPECTED" => "Можно закрепить только публичный канал (не группу и не супергруппу)",
		"CHAT_ADMIN_REQUIRED" => "Недостаточно прав: для закрепления в профиле аккаунт должен быть владельцем канала",
		"CHANNEL_INVALID" or "CHANNEL_PRIVATE" => "Выбранный канал недоступен или стал приватным",
		"PHOTO_INVALID_DIMENSIONS" => "Неподходящие размеры изображения для аватарки",
		"PHOTO_CROP_SIZE_SMALL" => "Изображение слишком маленькое для аватарки профиля",
		"PHOTO_EXT_INVALID" => "Неподдерживаемый формат изображения. Используйте JPG, PNG или WebP",
		"IMAGE_PROCESS_FAILED" => "Telegram не смог обработать загруженное изображение",
		_ => $"Ошибка Telegram: {error}"
	};
}
