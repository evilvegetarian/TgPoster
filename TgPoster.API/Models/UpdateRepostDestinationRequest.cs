using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Shared.Enums;

namespace TgPoster.API.Models;

/// <summary>
/// Обновление целевого канала репоста
/// </summary>
public sealed class UpdateRepostDestinationRequest : IValidatableObject
{
	/// <summary>
	/// Активен ли целевой канал
	/// </summary>
	[Required]
	public required bool IsActive { get; set; }

	/// <summary>
	/// Минимальная задержка перед репостом (секунды)
	/// </summary>
	[Range(0, int.MaxValue)]
	public int DelayMinSeconds { get; set; }

	/// <summary>
	/// Максимальная задержка перед репостом (секунды)
	/// </summary>
	[Range(0, int.MaxValue)]
	public int DelayMaxSeconds { get; set; }

	/// <summary>
	/// Репостить каждое N-е сообщение (1 = каждое)
	/// </summary>
	[Range(1, int.MaxValue)]
	[DefaultValue(1)]
	public int RepostEveryNth { get; set; } = 1;

	/// <summary>
	/// Вероятность пропуска репоста (0-100%)
	/// </summary>
	[Range(0, 100)]
	public int SkipProbability { get; set; }

	/// <summary>
	/// Максимальное количество репостов в день (null = без лимита)
	/// </summary>
	[Range(1, int.MaxValue)]
	public int? MaxRepostsPerDay { get; set; }

	/// <summary>
	/// Пересылать без указания исходного канала
	/// </summary>
	public bool DropAuthor { get; set; }

	/// <summary>
	/// Убирать подпись у медиа (действует только при DropAuthor = true)
	/// </summary>
	public bool DropMediaCaptions { get; set; }

	/// <summary>
	/// Убирать подпись канала при отправке от лица аккаунта (действует только при DropAuthor = true)
	/// </summary>
	public bool RemoveSignature { get; set; }

	/// <summary>
	/// Удалять ссылки и @упоминания при отправке от лица аккаунта (действует только при DropAuthor = true)
	/// </summary>
	public bool RemoveLinks { get; set; }

	/// <summary>
	/// Индивидуальный режим источника контента для этого чата (null — как в кампании)
	/// </summary>
	public RepostSourceMode? SourceModeOverride { get; set; }

	/// <summary>
	/// Кросс-полевая валидация диапазона задержек и параметров пересылки
	/// </summary>
	/// <param name="validationContext"></param>
	/// <returns></returns>
	public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
	{
		if (DelayMaxSeconds < DelayMinSeconds)
		{
			yield return new ValidationResult(
				"DelayMaxSeconds не может быть меньше DelayMinSeconds",
				[nameof(DelayMaxSeconds)]);
		}

		if (DropMediaCaptions && !DropAuthor)
		{
			yield return new ValidationResult(
				"Подпись к медиа можно убрать, только если не указывать исходный канал",
				[nameof(DropMediaCaptions)]);
		}
	}
}
