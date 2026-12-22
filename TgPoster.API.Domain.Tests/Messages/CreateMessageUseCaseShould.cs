using MassTransit;
using Microsoft.AspNetCore.Http;
using Moq;
using Security.Cryptography;
using Security.IdentityServices;
using Shared.Telegram;
using Shouldly;
using Telegram.Bot;
using TgPoster.API.Domain.ConfigModels;
using TgPoster.API.Domain.Services;
using TgPoster.API.Domain.UseCases.Messages.CreateMessage;
using TgPoster.API.Domain.UseCases.Messages.CreateMessagesFromFiles;

namespace TgPoster.API.Domain.Tests.Messages;

public sealed class CreateMessageUseCaseShould
{
	[Theory]
	[InlineData("Hello", true, true)]
	[InlineData("Hello", false, false)]
	[InlineData(null, true, false)]
	public async Task EnqueueTranslationOnlyForEnabledTextPosts_WhenSaved(string? text, bool pending, bool queue)
	{
		var userId = Guid.NewGuid();
		var messageId = Guid.NewGuid();
		var request = new CreateMessageCommand(Guid.NewGuid(), DateTimeOffset.UtcNow.AddHours(1), text, []);
		var ct = CancellationToken.None;
		var identity = Mock.Of<IIdentityProvider>(x => x.Current == new Identity(userId));
		var storage = new Mock<ICreateMessageStorage>();
		storage.Setup(x => x.ExistScheduleAsync(userId, request.ScheduleId, ct)).ReturnsAsync(true);
		storage.Setup(x => x.CreateMessagesAsync(request.ScheduleId, text, request.TimePosting,
			It.IsAny<List<MediaFileResult>>(), true, null, ct)).ReturnsAsync(messageId);
		storage.Setup(x => x.NeedsTranslationAsync(messageId, userId, ct)).ReturnsAsync(pending);
		var bots = new Mock<IGetTelegramBotStorage>();
		bots.Setup(x => x.GetTelegramBotByScheduleIdAsync(request.ScheduleId, userId, ct))
			.ReturnsAsync(new TelegramBotDto { ApiTelegram = "encrypted", ChatId = 1 });
		var crypto = new Mock<ICryptoAES>();
		crypto.Setup(x => x.Decrypt("key", "encrypted")).Returns("123456:ABC-DEF");
		var tokens = new TelegramTokenService(bots.Object, identity, crypto.Object, new TelegramOptions { SecretKey = "key" });
		var telegram = new Mock<ITelegramService>();
		telegram.Setup(x => x.GetFileMessageInTelegramByFile(It.IsAny<TelegramBotClient>(),
			It.IsAny<List<IFormFile>>(), 1, ct)).ReturnsAsync([]);
		using var manager = new TelegramBotManager();
		var publisher = new Mock<IPublishEndpoint>();
		var sut = new CreateMessageUseCase(storage.Object, identity, telegram.Object, tokens, manager, publisher.Object);

		var response = await sut.Handle(request, ct);

		response.Id.ShouldBe(messageId);
		publisher.Verify(x => x.Publish(It.Is<TranslateMessageContract>(m => m.MessageId == messageId), ct),
			queue ? Times.Once() : Times.Never());
	}
}
