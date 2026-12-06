using System.ComponentModel.DataAnnotations;

namespace TgPoster.API.Domain.UseCases.Discover.GetClassificationBalance;

/// <summary>
/// Состояние баланса и лимита ключа OpenRouter классификатора
/// </summary>
public enum ClassifierBalanceStatus
{
	/// <summary>Проверка баланса ещё не выполнялась</summary>
	NotChecked,

	/// <summary>Ключ активен и остаток в норме</summary>
	Ok,

	/// <summary>Остаток на ключе опустился до порога предупреждения или ниже</summary>
	Low,

	/// <summary>Лимит ключа исчерпан</summary>
	Exhausted,

	/// <summary>На ключе OpenRouter не задан Credit Limit</summary>
	LimitNotSet,

	/// <summary>Ключ отключён в OpenRouter</summary>
	Disabled,

	/// <summary>Не удалось получить данные ключа (ошибка сети, 401 или ключ не настроен)</summary>
	Error
}

/// <summary>
/// Состояние баланса и расхода API-ключа OpenRouter классификатора
/// </summary>
public sealed record ClassifierBalanceResponse
{
	/// <summary>Текущий статус ключа и баланса</summary>
	[Required]
	public required ClassifierBalanceStatus Status { get; init; }

	/// <summary>Время последней проверки</summary>
	public DateTimeOffset? CheckedAt { get; init; }

	/// <summary>Метка ключа в OpenRouter</summary>
	public string? Label { get; init; }

	/// <summary>Кредитный лимит ключа в USD</summary>
	public decimal? LimitUsd { get; init; }

	/// <summary>Остаток лимита ключа в USD</summary>
	public decimal? LimitRemainingUsd { get; init; }

	/// <summary>Период сброса лимита</summary>
	public string? LimitReset { get; init; }

	/// <summary>Общий расход ключа в USD</summary>
	public decimal? UsageUsd { get; init; }

	/// <summary>Расход за сутки в USD</summary>
	public decimal? UsageDailyUsd { get; init; }

	/// <summary>Расход за неделю в USD</summary>
	public decimal? UsageWeeklyUsd { get; init; }

	/// <summary>Расход за месяц в USD</summary>
	public decimal? UsageMonthlyUsd { get; init; }

	/// <summary>Настроенный порог предупреждения в USD</summary>
	public decimal? AlertThresholdUsd { get; init; }

	/// <summary>Включены ли оповещения в Telegram-бота</summary>
	public required bool IsAlertEnabled { get; init; }

	/// <summary>Бесплатный ли тариф</summary>
	public required bool IsFreeTier { get; init; }

	/// <summary>Текст ошибки последней проверки</summary>
	public string? LastError { get; init; }
}
