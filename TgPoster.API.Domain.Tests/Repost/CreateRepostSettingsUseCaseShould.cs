using Moq;
using Security.IdentityServices;
using Shared.Enums;
using Shouldly;
using TgPoster.API.Domain.UseCases.Repost.CreateRepostSettings;
using TgPoster.Exceptions.BadRequest;
using TgPoster.Exceptions.NotFound;
using TgPoster.Telegram.Abstractions;
using TgPoster.Telegram.Models;

namespace TgPoster.API.Domain.Tests.Repost;

public class CreateRepostSettingsUseCaseShould
{
	private readonly Mock<ITelegramChatService> chatService = new();
	private readonly Guid sessionId = Guid.NewGuid();
	private readonly Guid settingsId = Guid.NewGuid();
	private readonly Mock<ICreateRepostSettingsStorage> storage = new();
	private readonly CreateRepostSettingsUseCase sut;
	private readonly Guid userId = Guid.NewGuid();

	public CreateRepostSettingsUseCaseShould()
	{
		var identityProvider = new Mock<IIdentityProvider>();
		identityProvider.Setup(x => x.Current).Returns(new Identity(userId));

		storage.Setup(s => s.TelegramSessionExistsAndActiveAsync(sessionId, userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(true);
		storage.Setup(s => s.CreateRepostSettingsAsync(
				userId, It.IsAny<Guid?>(), It.IsAny<string?>(), sessionId,
				It.IsAny<RepostSourceMode>(), It.IsAny<List<long>>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(settingsId);

		sut = new CreateRepostSettingsUseCase(storage.Object, chatService.Object, identityProvider.Object);
	}

	[Fact]
	public async Task CreateMediaPoolCampaign_WhenScheduleIdIsNullAndNameProvided()
	{
		chatService.Setup(c => c.GetChatInfoAsync(sessionId, "@target", It.IsAny<bool>()))
			.ReturnsAsync(new TelegramChatInfo
			{
				Id = -100123,
				AccessHash = 1,
				Title = "Target",
				Peer = TelegramPeer.Channel(-100123, 1)
			});

		var command = new CreateRepostSettingsCommand(
			null,
			"  Посев в чатах  ",
			sessionId,
			RepostSourceMode.MediaPoolOnly,
			["@target"]);

		var response = await sut.Handle(command, CancellationToken.None);

		response.Id.ShouldBe(settingsId);
		storage.Verify(s => s.ScheduleExistsAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()),
			Times.Never);
		storage.Verify(s => s.CreateRepostSettingsAsync(
			userId,
			null,
			"Посев в чатах",
			sessionId,
			RepostSourceMode.MediaPoolOnly,
			It.Is<List<long>>(list => list.Count == 1 && list[0] == -100123),
			It.IsAny<CancellationToken>()), Times.Once);
	}

	[Fact]
	public async Task ThrowInvalidRepostSettingsException_WhenScheduleIsNullAndNameIsEmpty()
	{
		var command = new CreateRepostSettingsCommand(
			null,
			"   ",
			sessionId,
			RepostSourceMode.MediaPoolOnly,
			[]);

		await Should.ThrowAsync<InvalidRepostSettingsException>(() =>
			sut.Handle(command, CancellationToken.None));

		storage.Verify(s => s.CreateRepostSettingsAsync(
			It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<Guid>(),
			It.IsAny<RepostSourceMode>(), It.IsAny<List<long>>(), It.IsAny<CancellationToken>()), Times.Never);
	}

	[Fact]
	public async Task ThrowInvalidRepostSettingsException_WhenScheduleIsNullAndModeIsNotMediaPoolOnly()
	{
		var command = new CreateRepostSettingsCommand(
			null,
			"Посев",
			sessionId,
			RepostSourceMode.Mixed,
			[]);

		await Should.ThrowAsync<InvalidRepostSettingsException>(() =>
			sut.Handle(command, CancellationToken.None));

		storage.Verify(s => s.CreateRepostSettingsAsync(
			It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<Guid>(),
			It.IsAny<RepostSourceMode>(), It.IsAny<List<long>>(), It.IsAny<CancellationToken>()), Times.Never);
	}

	[Fact]
	public async Task ThrowScheduleNotFoundException_WhenScheduleDoesNotExist()
	{
		var scheduleId = Guid.NewGuid();
		storage.Setup(s => s.ScheduleExistsAsync(scheduleId, userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(false);

		var command = new CreateRepostSettingsCommand(
			scheduleId,
			"Кампания",
			sessionId,
			RepostSourceMode.ScheduleOnly,
			[]);

		await Should.ThrowAsync<ScheduleNotFoundException>(() =>
			sut.Handle(command, CancellationToken.None));
	}
}
