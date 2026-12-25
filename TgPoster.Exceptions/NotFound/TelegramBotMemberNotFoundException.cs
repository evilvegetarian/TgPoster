using TgPoster.Exceptions.Base;

namespace TgPoster.Exceptions.NotFound;

public sealed class TelegramBotMemberNotFoundException(Guid id)
	: NotFoundException($"Участник бота с ID {id} не найден");
