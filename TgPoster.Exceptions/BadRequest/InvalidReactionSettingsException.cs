using TgPoster.Exceptions.Base;

namespace TgPoster.Exceptions.BadRequest;

/// <summary>
/// Исключение, выбрасываемое при некорректных настройках реакций расписания
/// </summary>
/// <param name="message"></param>
public sealed class InvalidReactionSettingsException(string message) : DomainException(message);
