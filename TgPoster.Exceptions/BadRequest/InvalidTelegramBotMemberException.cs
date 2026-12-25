using TgPoster.Exceptions.Base;

namespace TgPoster.Exceptions.BadRequest;

public sealed class InvalidTelegramBotMemberException(string message) : DomainException(message);
