namespace TgPoster.Worker.Domain.UseCases.ClassifierBalanceCheck;

/// <summary>
/// Настройки оповещения о балансе ключа OpenRouter классификатора
/// </summary>
public sealed record ClassifierBalanceAlertConfig(
	string EncryptedBotToken,
	long OwnerChatId,
	decimal? ThresholdUsd
);

/// <summary>
/// Снимок состояния и лимитов ключа OpenRouter классификатора
/// </summary>
public sealed record ClassifierBalanceSnapshot
{
	public required DateTimeOffset CheckedAt { get; init; }
	public string? Label { get; init; }
	public decimal? LimitUsd { get; init; }
	public decimal? LimitRemainingUsd { get; init; }
	public string? LimitReset { get; init; }
	public decimal? UsageUsd { get; init; }
	public decimal? UsageDailyUsd { get; init; }
	public decimal? UsageWeeklyUsd { get; init; }
	public decimal? UsageMonthlyUsd { get; init; }
	public bool IsDisabled { get; init; }
	public bool IsFreeTier { get; init; }
	public string? LastError { get; init; }
}

/// <summary>
/// Хранилище для проверки и сохранения состояния баланса ключа OpenRouter классификатора
/// </summary>
public interface IClassifierBalanceCheckStorage
{
	/// <summary>
	/// Получить настройки оповещения о балансе (бота и порог); null, если бот не выбран
	/// </summary>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<ClassifierBalanceAlertConfig?> GetAlertConfigAsync(CancellationToken ct);

	/// <summary>
	/// Сохранить последний снимок баланса и лимитов ключа OpenRouter
	/// </summary>
	/// <param name="snapshot"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task SaveSnapshotAsync(ClassifierBalanceSnapshot snapshot, CancellationToken ct);
}
