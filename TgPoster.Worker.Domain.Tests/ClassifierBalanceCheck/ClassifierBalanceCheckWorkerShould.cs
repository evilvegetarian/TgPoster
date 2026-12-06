using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Security.Cryptography;
using Shared.OpenRouter;
using Shared.OpenRouter.Models.Response;
using Shared.Telegram;
using Shouldly;
using Telegram.Bot;
using TgPoster.Exceptions.BadRequest;
using TgPoster.Worker.Domain.ConfigModels;
using TgPoster.Worker.Domain.UseCases.ClassifierBalanceCheck;

namespace TgPoster.Worker.Domain.Tests.ClassifierBalanceCheck;

public sealed class ClassifierBalanceCheckWorkerShould : IDisposable
{
	private const string BotToken = "123456:ABC-DEF1234ghIkl-zyx57W2v1u123ew11";
	private static readonly DateTimeOffset FixedNow = new(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);

	private readonly Mock<IOpenRouterClient> openRouter = new();
	private readonly Mock<IClassifierBalanceCheckStorage> storage = new();
	private readonly Mock<ICryptoAES> crypto = new();
	private readonly TelegramBotManager botManager = new();
	private readonly BotHandler botHandler = new();
	private readonly OpenRouterOptions openRouterOptions = new() { SecretKey = "or-test-key" };
	private readonly TelegramOptions telegramOptions = new() { SecretKey = "tg-aes-key", TelegramSessionId = Guid.Empty };

	private ClassifierBalanceSnapshot? savedSnapshot;

	public ClassifierBalanceCheckWorkerShould()
	{
		var clients = (ConcurrentDictionary<string, TelegramBotClient>)typeof(TelegramBotManager)
			.GetField("clients", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(botManager)!;
		clients[BotToken] = new(BotToken, new HttpClient(botHandler));

		crypto.Setup(x => x.Decrypt("tg-aes-key", "encrypted-bot")).Returns(BotToken);
		storage.Setup(x => x.SaveSnapshotAsync(It.IsAny<ClassifierBalanceSnapshot>(), It.IsAny<CancellationToken>()))
			.Callback<ClassifierBalanceSnapshot, CancellationToken>((s, _) => savedSnapshot = s)
			.Returns(Task.CompletedTask);
	}

	public void Dispose()
	{
		botManager.Dispose();
		botHandler.Dispose();
	}

	[Fact]
	public async Task RefreshSnapshotAsync_SavesSnapshot_WithoutSendingTelegramAlert()
	{
		SetupKeyInfo(limit: 10m, remaining: 0.2m, daily: 0.5m);
		storage.Setup(x => x.GetAlertConfigAsync(It.IsAny<CancellationToken>()))
			.ReturnsAsync(new ClassifierBalanceAlertConfig("encrypted-bot", 100, 1m));
		var sut = CreateSut();

		await sut.RefreshSnapshotAsync();

		savedSnapshot.ShouldNotBeNull();
		savedSnapshot.CheckedAt.ShouldBe(FixedNow);
		savedSnapshot.LimitUsd.ShouldBe(10m);
		savedSnapshot.LimitRemainingUsd.ShouldBe(0.2m);
		savedSnapshot.UsageDailyUsd.ShouldBe(0.5m);
		savedSnapshot.LastError.ShouldBeNull();
		botHandler.Messages.ShouldBeEmpty();
	}

	[Fact]
	public async Task CheckAndNotifyAsync_SkipsAlert_WhenBotNotConfigured()
	{
		SetupKeyInfo(limit: 10m, remaining: 0.1m, daily: 0.5m);
		storage.Setup(x => x.GetAlertConfigAsync(It.IsAny<CancellationToken>()))
			.ReturnsAsync((ClassifierBalanceAlertConfig?)null);
		var sut = CreateSut();

		await sut.CheckAndNotifyAsync();

		savedSnapshot.ShouldNotBeNull();
		botHandler.Messages.ShouldBeEmpty();
	}

	[Fact]
	public async Task CheckAndNotifyAsync_SkipsAlert_WhenRemainingAboveThreshold()
	{
		SetupKeyInfo(limit: 10m, remaining: 3.5m, daily: 0.5m);
		SetupAlertConfig(1.0m);
		var sut = CreateSut();

		await sut.CheckAndNotifyAsync();

		savedSnapshot.ShouldNotBeNull();
		botHandler.Messages.ShouldBeEmpty();
	}

	[Fact]
	public async Task CheckAndNotifyAsync_SendsAlert_WhenRemainingAtOrBelowThreshold()
	{
		SetupKeyInfo(limit: 10m, remaining: 0.85m, daily: 0.25m, label: "classifier-key");
		SetupAlertConfig(1.0m);
		var sut = CreateSut();

		await sut.CheckAndNotifyAsync();

		botHandler.Messages.Count.ShouldBe(1);
		var text = botHandler.Messages[0];
		text.ShouldContain("ниже порога ($1.00)");
		text.ShouldContain("Ключ: classifier-key");
		text.ShouldContain("Остаток: $0.85 из $10.00");
		text.ShouldContain("Расход за сутки: $0.25 (хватит ≈ 3 дн.)");
	}

	[Fact]
	public async Task CheckAndNotifyAsync_SendsAlert_WhenBalanceExhausted()
	{
		SetupKeyInfo(limit: 10m, remaining: 0m, daily: 0.4m);
		SetupAlertConfig(1.0m);
		var sut = CreateSut();

		await sut.CheckAndNotifyAsync();

		botHandler.Messages.Count.ShouldBe(1);
		botHandler.Messages[0].ShouldContain("исчерпан");
		botHandler.Messages[0].ShouldContain("Остаток: $0.00 из $10.00");
	}

	[Fact]
	public async Task CheckAndNotifyAsync_SendsAlert_WhenLimitNotSet()
	{
		SetupKeyInfo(limit: null, remaining: null, daily: 0.1m);
		SetupAlertConfig(1.0m);
		var sut = CreateSut();

		await sut.CheckAndNotifyAsync();

		botHandler.Messages.Count.ShouldBe(1);
		botHandler.Messages[0].ShouldContain("не задан Credit Limit");
		botHandler.Messages[0].ShouldContain("Расход за сутки: $0.10");
	}

	[Fact]
	public async Task CheckAndNotifyAsync_SendsAlert_WhenKeyDisabled()
	{
		SetupKeyInfo(limit: 10m, remaining: 5m, daily: 0m, disabled: true);
		SetupAlertConfig(1.0m);
		var sut = CreateSut();

		await sut.CheckAndNotifyAsync();

		botHandler.Messages.Count.ShouldBe(1);
		botHandler.Messages[0].ShouldContain("отключён");
	}

	[Fact]
	public async Task CheckAndNotifyAsync_SendsAlert_WhenSecretKeyNotConfigured()
	{
		openRouterOptions.SecretKey = "  ";
		SetupAlertConfig(1.0m);
		var sut = CreateSut();

		await sut.CheckAndNotifyAsync();

		savedSnapshot.ShouldNotBeNull();
		savedSnapshot.LastError.ShouldNotBeNull();
		savedSnapshot.LastError.ShouldContain("Не задан ключ OpenRouter");
		botHandler.Messages.Count.ShouldBe(1);
		botHandler.Messages[0].ShouldContain("не задан в конфиге воркера");
	}

	[Fact]
	public async Task CheckAndNotifyAsync_SendsAlert_WhenUnauthorized()
	{
		openRouter.Setup(x => x.GetKeyInfoAsync("or-test-key", It.IsAny<CancellationToken>()))
			.ThrowsAsync(new OpenRouterNotAuthorizedException());
		SetupAlertConfig(1.0m);
		var sut = CreateSut();

		await sut.CheckAndNotifyAsync();

		savedSnapshot.ShouldNotBeNull();
		savedSnapshot.LastError.ShouldBe("Токен не валиден");
		botHandler.Messages.Count.ShouldBe(1);
		botHandler.Messages[0].ShouldContain("401 Unauthorized");
	}

	[Fact]
	public async Task CheckAndNotifyAsync_SendsAlert_WhenOpenRouterFails()
	{
		openRouter.Setup(x => x.GetKeyInfoAsync("or-test-key", It.IsAny<CancellationToken>()))
			.ThrowsAsync(new OpenRouterException("timeout"));
		SetupAlertConfig(1.0m);
		var sut = CreateSut();

		await sut.CheckAndNotifyAsync();

		savedSnapshot.ShouldNotBeNull();
		savedSnapshot.LastError.ShouldNotBeNull();
		savedSnapshot.LastError.ShouldContain("timeout");
		botHandler.Messages.Count.ShouldBe(1);
		botHandler.Messages[0].ShouldContain("Не удалось проверить баланс");
		botHandler.Messages[0].ShouldContain("timeout");
	}

	[Fact]
	public async Task CheckAndNotifyAsync_DoesNotThrow_WhenTelegramDeliveryFails()
	{
		SetupKeyInfo(limit: 10m, remaining: 0.5m, daily: 0.2m);
		SetupAlertConfig(1.0m);
		botHandler.Reject = true;
		var sut = CreateSut();

		await Should.NotThrowAsync(() => sut.CheckAndNotifyAsync());

		botHandler.RequestCount.ShouldBe(1);
	}

	[Theory]
	[InlineData(0, "$0.00")]
	[InlineData(1.5, "$1.50")]
	[InlineData(0.0042, "$0.0042")]
	[InlineData(0.01, "$0.01")]
	public void FormatUsd_FormatsSmallAndStandardAmounts(decimal amount, string expected)
	{
		ClassifierBalanceCheckWorker.FormatUsd(amount).ShouldBe(expected);
	}

	private void SetupAlertConfig(decimal? thresholdUsd) =>
		storage.Setup(x => x.GetAlertConfigAsync(It.IsAny<CancellationToken>()))
			.ReturnsAsync(new ClassifierBalanceAlertConfig("encrypted-bot", 100, thresholdUsd));

	private void SetupKeyInfo(
		decimal? limit,
		decimal? remaining,
		decimal daily,
		bool disabled = false,
		string? label = null
	) =>
		openRouter.Setup(x => x.GetKeyInfoAsync("or-test-key", It.IsAny<CancellationToken>()))
			.ReturnsAsync(new OpenRouterKeyInfo
			{
				Label = label,
				Disabled = disabled,
				Limit = limit,
				LimitRemaining = remaining,
				Usage = 1m,
				UsageDaily = daily,
				UsageWeekly = 2m,
				UsageMonthly = 3m,
				IsFreeTier = false
			});

	private ClassifierBalanceCheckWorker CreateSut()
	{
		var timeProvider = new Mock<TimeProvider>();
		timeProvider.Setup(x => x.GetUtcNow()).Returns(FixedNow);

		var lifetime = new Mock<IHostApplicationLifetime>();
		lifetime.Setup(x => x.ApplicationStopping).Returns(CancellationToken.None);

		return new ClassifierBalanceCheckWorker(
			openRouter.Object,
			storage.Object,
			crypto.Object,
			telegramOptions,
			openRouterOptions,
			botManager,
			timeProvider.Object,
			NullLogger<ClassifierBalanceCheckWorker>.Instance,
			lifetime.Object);
	}

	private sealed class BotHandler : HttpMessageHandler
	{
		public int RequestCount { get; private set; }
		public bool Reject { get; set; }
		public List<string> Messages { get; } = [];

		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
		{
			RequestCount++;
			if (request.Content is not null)
			{
				var body = await request.Content.ReadFromJsonAsync<SendMessagePayload>(ct);
				if (body?.Text is not null)
				{
					Messages.Add(body.Text);
				}
			}

			return Reject
				? new HttpResponseMessage(HttpStatusCode.BadRequest)
				{
					Content = JsonContent.Create(new { ok = false, error_code = 400, description = "rejected" })
				}
				: new HttpResponseMessage(HttpStatusCode.OK)
				{
					Content = JsonContent.Create(new
					{
						ok = true,
						result = new
						{
							message_id = 1,
							date = 1700000000,
							chat = new { id = 100, type = "private", first_name = "User" }
						}
					})
				};
		}

		private sealed class SendMessagePayload
		{
			public string? Text { get; set; }
		}
	}
}
