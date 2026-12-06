using MediatR;

namespace TgPoster.API.Domain.UseCases.Discover.GetClassificationBalance;

internal sealed class GetClassificationBalanceUseCase(IGetClassificationBalanceStorage storage)
	: IRequestHandler<GetClassificationBalanceQuery, ClassifierBalanceResponse>
{
	public async Task<ClassifierBalanceResponse> Handle(GetClassificationBalanceQuery request, CancellationToken ct)
	{
		var data = await storage.GetBalanceAsync(ct);

		return new ClassifierBalanceResponse
		{
			Status = ResolveStatus(data),
			CheckedAt = data.CheckedAt,
			Label = data.Label,
			LimitUsd = data.LimitUsd,
			LimitRemainingUsd = data.LimitRemainingUsd,
			LimitReset = data.LimitReset,
			UsageUsd = data.UsageUsd,
			UsageDailyUsd = data.UsageDailyUsd,
			UsageWeeklyUsd = data.UsageWeeklyUsd,
			UsageMonthlyUsd = data.UsageMonthlyUsd,
			AlertThresholdUsd = data.AlertThresholdUsd,
			IsAlertEnabled = data.IsAlertEnabled,
			IsFreeTier = data.IsFreeTier,
			LastError = data.LastError
		};
	}

	private static ClassifierBalanceStatus ResolveStatus(ClassifierBalanceDataDto data)
	{
		if (data.CheckedAt is null)
		{
			return ClassifierBalanceStatus.NotChecked;
		}

		if (!string.IsNullOrWhiteSpace(data.LastError))
		{
			return ClassifierBalanceStatus.Error;
		}

		if (data.IsDisabled)
		{
			return ClassifierBalanceStatus.Disabled;
		}

		if (data.LimitUsd is null || data.LimitRemainingUsd is null)
		{
			return ClassifierBalanceStatus.LimitNotSet;
		}

		if (data.LimitRemainingUsd.Value <= 0m)
		{
			return ClassifierBalanceStatus.Exhausted;
		}

		if (data.IsAlertEnabled
		    && data.AlertThresholdUsd.HasValue
		    && data.LimitRemainingUsd.Value <= data.AlertThresholdUsd.Value)
		{
			return ClassifierBalanceStatus.Low;
		}

		return ClassifierBalanceStatus.Ok;
	}
}
