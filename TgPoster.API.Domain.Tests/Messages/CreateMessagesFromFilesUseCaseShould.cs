using MassTransit;
using Microsoft.AspNetCore.Http;
using Moq;
using Security.Cryptography;
using Security.IdentityServices;
using Shared.Services;
using Shared.Telegram;
using Shouldly;
using Telegram.Bot;
using TgPoster.API.Domain.ConfigModels;
using TgPoster.API.Domain.Services;
using TgPoster.API.Domain.UseCases.Messages.CreateMessagesFromFiles;

namespace TgPoster.API.Domain.Tests.Messages;

public sealed class CreateMessagesFromFilesUseCaseShould : IDisposable
{
	private readonly TelegramBotManager botManager = new();
	private readonly Mock<IBus> bus = new();
	private readonly Guid firstId = Guid.NewGuid();
	private readonly Guid scheduleId = Guid.NewGuid();
	private readonly Guid secondId = Guid.NewGuid();
	private readonly Mock<ICreateMessagesFromFilesUseCaseStorage> storage = new();
	private readonly CreateMessagesFromFilesUseCase sut;

	public CreateMessagesFromFilesUseCaseShould()
	{
		var userId = Guid.NewGuid();
		var identity = new Mock<IIdentityProvider>();
		identity.Setup(x => x.Current).Returns(new Identity(userId));

		var crypto = new Mock<ICryptoAES>();
		crypto.Setup(x => x.Decrypt("tg-secret", "enc-bot")).Returns("123456:ABC-DEF");

		var botStorage = new Mock<IGetTelegramBotStorage>();
		botStorage.Setup(x => x.GetTelegramBotByScheduleIdAsync(scheduleId, userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(new TelegramBotDto { ApiTelegram = "enc-bot", ChatId = 1 });

		var telegramService = new Mock<ITelegramService>();
		telegramService.Setup(x => x.GetFileMessageInTelegramByFile(
				It.IsAny<TelegramBotClient>(),
				It.IsAny<List<IFormFile>>(),
				1,
				It.IsAny<CancellationToken>()))
			.ReturnsAsync([
				new MediaFileResult { FileId = "f1", MimeType = "image/jpeg" },
				new MediaFileResult { FileId = "f2", MimeType = "image/jpeg" }
			]);

		storage.Setup(x => x.GetExistMessageTimePostingAsync(scheduleId, It.IsAny<CancellationToken>()))
			.ReturnsAsync([]);
		storage.Setup(x => x.GetScheduleTimeAsync(scheduleId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(Enum.GetValues<DayOfWeek>()
				.ToDictionary(d => d, _ => new List<TimeOnly> { new(10, 0), new(12, 0) }));
		storage.Setup(x => x.CreateMessagesAsync(
				scheduleId,
				It.IsAny<List<MediaFileResult>>(),
				It.IsAny<List<DateTimeOffset>>(),
				It.IsAny<CancellationToken>()))
			.ReturnsAsync([firstId, secondId]);

		var tokenService = new TelegramTokenService(
			botStorage.Object, identity.Object, crypto.Object, new TelegramOptions { SecretKey = "tg-secret" });

		sut = new CreateMessagesFromFilesUseCase(
			storage.Object, telegramService.Object, new TimePostingService(), tokenService, botManager, bus.Object);
	}

	public void Dispose() => botManager.Dispose();

	[Fact]
	public async Task PublishAiGenerationContracts_WhenScheduleHasAiConfigured()
	{
		storage.Setup(x => x.HasAiGenerationConfiguredAsync(scheduleId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(true);
		var command = new CreateMessagesFromFilesCommand(scheduleId, [CreateFile("a.jpg"), CreateFile("b.jpg")]);

		await sut.Handle(command, CancellationToken.None);

		bus.Verify(
			x => x.Publish(
				It.Is<GenerateMessageAiContentContract>(c => c.MessageId == firstId),
				It.IsAny<CancellationToken>()),
			Times.Once);
		bus.Verify(
			x => x.Publish(
				It.Is<GenerateMessageAiContentContract>(c => c.MessageId == secondId),
				It.IsAny<CancellationToken>()),
			Times.Once);
	}

	[Fact]
	public async Task SkipPublishingAiContracts_WhenScheduleHasNoAiConfigured()
	{
		storage.Setup(x => x.HasAiGenerationConfiguredAsync(scheduleId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(false);
		var command = new CreateMessagesFromFilesCommand(scheduleId, [CreateFile("a.jpg"), CreateFile("b.jpg")]);

		await sut.Handle(command, CancellationToken.None);

		bus.Verify(
			x => x.Publish(It.IsAny<GenerateMessageAiContentContract>(), It.IsAny<CancellationToken>()),
			Times.Never);
	}

	private static IFormFile CreateFile(string name)
	{
		var stream = new MemoryStream([1, 2, 3]);
		return new FormFile(stream, 0, 3, "Files", name)
		{
			Headers = new HeaderDictionary(),
			ContentType = "image/jpeg"
		};
	}
}
