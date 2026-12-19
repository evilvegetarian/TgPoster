using TgPoster.Exceptions.Base;

namespace TgPoster.Exceptions.NotFound;

public sealed class RepostPromoItemNotFoundException(Guid id)
	: NotFoundException($"Креатив пула медиа с ID {id} не найден");
