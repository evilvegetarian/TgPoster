using TgPoster.Exceptions.Base;

namespace TgPoster.Exceptions.BadRequest;

public sealed class TelegramBotMemberAlreadyExistsException(long chatId)
	: DomainException($"Пользователь с Telegram ID {chatId} уже добавлен к этому боту");
