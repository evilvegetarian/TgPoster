using System.Text.Json.Serialization;

namespace Shared.OpenRouter.Models.Response;

/// <summary>
/// Информация о лимитах и расходе API-ключа OpenRouter
/// </summary>
public sealed class OpenRouterKeyInfo
{
	[JsonPropertyName("label")]
	public string? Label { get; set; }

	[JsonPropertyName("disabled")]
	public bool Disabled { get; set; }

	[JsonPropertyName("limit")]
	public decimal? Limit { get; set; }

	[JsonPropertyName("limit_remaining")]
	public decimal? LimitRemaining { get; set; }

	[JsonPropertyName("limit_reset")]
	public string? LimitReset { get; set; }

	[JsonPropertyName("usage")]
	public decimal Usage { get; set; }

	[JsonPropertyName("usage_daily")]
	public decimal UsageDaily { get; set; }

	[JsonPropertyName("usage_weekly")]
	public decimal UsageWeekly { get; set; }

	[JsonPropertyName("usage_monthly")]
	public decimal UsageMonthly { get; set; }

	[JsonPropertyName("is_free_tier")]
	public bool IsFreeTier { get; set; }
}

internal sealed class OpenRouterKeyInfoResponse
{
	[JsonPropertyName("data")]
	public OpenRouterKeyInfo? Data { get; set; }
}
