using Moq;
using Shouldly;
using TgPoster.API.Domain.UseCases.Discover.GetClassificationBalance;

namespace TgPoster.API.Domain.Tests.Discover;

public sealed class GetClassificationBalanceUseCaseShould
{
	private readonly Mock<IGetClassificationBalanceStorage> storage = new();
	private readonly GetClassificationBalanceUseCase sut;

	public GetClassificationBalanceUseCaseShould()
	{
		sut = new GetClassificationBalanceUseCase(storage.Object);
	}

	[Fact]
	public async Task ReturnNotChecked_WhenSnapshotDoesNotExist()
	{
		storage.Setup(x => x.GetBalanceAsync(It.IsAny<CancellationToken>()))
			.ReturnsAsync(new ClassifierBalanceDataDto());

		var result = await sut.Handle(new GetClassificationBalanceQuery(), CancellationToken.None);

		result.Status.ShouldBe(ClassifierBalanceStatus.NotChecked);
		result.CheckedAt.ShouldBeNull();
	}

	[Fact]
	public async Task ReturnError_WhenLastErrorIsPresent()
	{
		storage.Setup(x => x.GetBalanceAsync(It.IsAny<CancellationToken>()))
			.ReturnsAsync(new ClassifierBalanceDataDto
			{
				CheckedAt = DateTimeOffset.UtcNow,
				LastError = "Токен не валиден"
			});

		var result = await sut.Handle(new GetClassificationBalanceQuery(), CancellationToken.None);

		result.Status.ShouldBe(ClassifierBalanceStatus.Error);
		result.LastError.ShouldBe("Токен не валиден");
	}

	[Fact]
	public async Task ReturnDisabled_WhenKeyIsDisabled()
	{
		storage.Setup(x => x.GetBalanceAsync(It.IsAny<CancellationToken>()))
			.ReturnsAsync(new ClassifierBalanceDataDto
			{
				CheckedAt = DateTimeOffset.UtcNow,
				IsDisabled = true,
				LimitUsd = 10m,
				LimitRemainingUsd = 5m
			});

		var result = await sut.Handle(new GetClassificationBalanceQuery(), CancellationToken.None);

		result.Status.ShouldBe(ClassifierBalanceStatus.Disabled);
	}

	[Fact]
	public async Task ReturnLimitNotSet_WhenLimitsAreNull()
	{
		storage.Setup(x => x.GetBalanceAsync(It.IsAny<CancellationToken>()))
			.ReturnsAsync(new ClassifierBalanceDataDto
			{
				CheckedAt = DateTimeOffset.UtcNow,
				UsageUsd = 1.25m
			});

		var result = await sut.Handle(new GetClassificationBalanceQuery(), CancellationToken.None);

		result.Status.ShouldBe(ClassifierBalanceStatus.LimitNotSet);
	}

	[Fact]
	public async Task ReturnExhausted_WhenRemainingIsZero()
	{
		storage.Setup(x => x.GetBalanceAsync(It.IsAny<CancellationToken>()))
			.ReturnsAsync(new ClassifierBalanceDataDto
			{
				CheckedAt = DateTimeOffset.UtcNow,
				LimitUsd = 10m,
				LimitRemainingUsd = 0m
			});

		var result = await sut.Handle(new GetClassificationBalanceQuery(), CancellationToken.None);

		result.Status.ShouldBe(ClassifierBalanceStatus.Exhausted);
	}

	[Fact]
	public async Task ReturnLow_WhenAlertEnabledAndRemainingAtOrBelowThreshold()
	{
		storage.Setup(x => x.GetBalanceAsync(It.IsAny<CancellationToken>()))
			.ReturnsAsync(new ClassifierBalanceDataDto
			{
				CheckedAt = DateTimeOffset.UtcNow,
				LimitUsd = 10m,
				LimitRemainingUsd = 1.0m,
				IsAlertEnabled = true,
				AlertThresholdUsd = 1.0m
			});

		var result = await sut.Handle(new GetClassificationBalanceQuery(), CancellationToken.None);

		result.Status.ShouldBe(ClassifierBalanceStatus.Low);
	}

	[Fact]
	public async Task ReturnOk_WhenAlertDisabledEvenIfThresholdWouldTrigger()
	{
		storage.Setup(x => x.GetBalanceAsync(It.IsAny<CancellationToken>()))
			.ReturnsAsync(new ClassifierBalanceDataDto
			{
				CheckedAt = DateTimeOffset.UtcNow,
				LimitUsd = 10m,
				LimitRemainingUsd = 0.5m,
				IsAlertEnabled = false,
				AlertThresholdUsd = 1.0m
			});

		var result = await sut.Handle(new GetClassificationBalanceQuery(), CancellationToken.None);

		result.Status.ShouldBe(ClassifierBalanceStatus.Ok);
	}

	[Fact]
	public async Task ReturnOk_WhenRemainingAboveThreshold()
	{
		storage.Setup(x => x.GetBalanceAsync(It.IsAny<CancellationToken>()))
			.ReturnsAsync(new ClassifierBalanceDataDto
			{
				CheckedAt = DateTimeOffset.UtcNow,
				Label = "my-key",
				LimitUsd = 10m,
				LimitRemainingUsd = 4.5m,
				UsageDailyUsd = 0.3m,
				IsAlertEnabled = true,
				AlertThresholdUsd = 1.0m
			});

		var result = await sut.Handle(new GetClassificationBalanceQuery(), CancellationToken.None);

		result.Status.ShouldBe(ClassifierBalanceStatus.Ok);
		result.Label.ShouldBe("my-key");
		result.UsageDailyUsd.ShouldBe(0.3m);
	}
}
