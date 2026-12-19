using TgPoster.Exceptions.Base;

namespace TgPoster.Exceptions.BadRequest;

public sealed class PromptGenerationException(string message) : DomainException(message);
