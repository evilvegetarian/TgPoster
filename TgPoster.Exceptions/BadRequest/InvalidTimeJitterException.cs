using TgPoster.Exceptions.Base;

namespace TgPoster.Exceptions.BadRequest;

/// <summary>
///     Исключение, выбрасываемое когда значение случайного разброса времени публикации выходит за допустимый диапазон
/// </summary>
/// <param name="maxMinutes"></param>
public sealed class InvalidTimeJitterException(int maxMinutes)
	: DomainException($"Разброс времени должен быть от 0 до {maxMinutes} минут");
