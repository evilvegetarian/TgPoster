using TgPoster.Exceptions.Base;

namespace TgPoster.Exceptions.BadRequest;

/// <summary>
///     Исключение, выбрасываемое когда передан некорректный или неизвестный идентификатор часового пояса
/// </summary>
/// <param name="timeZoneId"></param>
public sealed class InvalidTimeZoneException(string timeZoneId)
	: DomainException($"Некорректный часовой пояс: «{timeZoneId}»");
