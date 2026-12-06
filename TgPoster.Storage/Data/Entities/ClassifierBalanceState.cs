namespace TgPoster.Storage.Data.Entities;

/// <summary>
/// Последний снимок состояния и баланса ключа OpenRouter классификатора — одна запись на всю систему
/// </summary>
public sealed class ClassifierBalanceState : BaseEntity
{
	/// <summary>
	/// Фиксированный ID единственной записи: обновление из воркера не создаёт дубликатов
	/// </summary>
	public static readonly Guid SingletonId = new("8a3d7c1e-4b2f-4e91-9c5d-7f1a2e6b3d80");

	/// <summary>Когда выполнялась последняя проверка</summary>
	public DateTimeOffset CheckedAt { get; set; }

	/// <summary>Название/метка ключа в OpenRouter</summary>
	public string? Label { get; set; }

	/// <summary>Кредитный лимит ключа в USD (null, если не задан)</summary>
	public decimal? LimitUsd { get; set; }

	/// <summary>Остаток лимита ключа в USD (null, если лимит не задан)</summary>
	public decimal? LimitRemainingUsd { get; set; }

	/// <summary>Период сброса лимита ключа (daily, weekly, monthly или null)</summary>
	public string? LimitReset { get; set; }

	/// <summary>Общий расход ключа в USD</summary>
	public decimal? UsageUsd { get; set; }

	/// <summary>Расход за сутки в USD</summary>
	public decimal? UsageDailyUsd { get; set; }

	/// <summary>Расход за неделю в USD</summary>
	public decimal? UsageWeeklyUsd { get; set; }

	/// <summary>Расход за месяц в USD</summary>
	public decimal? UsageMonthlyUsd { get; set; }

	/// <summary>Отключён ли ключ в OpenRouter</summary>
	public bool IsDisabled { get; set; }

	/// <summary>Бесплатный ли тариф у аккаунта OpenRouter</summary>
	public bool IsFreeTier { get; set; }

	/// <summary>Ошибка последней проверки, если не удалось получить данные</summary>
	public string? LastError { get; set; }
}
