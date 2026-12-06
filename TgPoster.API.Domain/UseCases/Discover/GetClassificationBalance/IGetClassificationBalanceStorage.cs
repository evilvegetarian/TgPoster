namespace TgPoster.API.Domain.UseCases.Discover.GetClassificationBalance;

/// <summary>
/// Сырые данные снимка баланса и настроек оповещения из БД
/// </summary>
public sealed record ClassifierBalanceDataDto
{
	public DateTimeOffset? CheckedAt { get; init; }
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
	public decimal? AlertThresholdUsd { get; init; }
	public bool IsAlertEnabled { get; init; }
}

public interface IGetClassificationBalanceStorage
{
	/// <summary>
	/// Прочитать последний снимок баланса ключа OpenRouter и порог оповещения
	/// </summary>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<ClassifierBalanceDataDto> GetBalanceAsync(CancellationToken ct);
}
