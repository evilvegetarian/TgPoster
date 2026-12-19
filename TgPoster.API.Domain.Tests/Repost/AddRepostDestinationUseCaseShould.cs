using Moq;
using Security.IdentityServices;
using Shared.Enums;
using Shouldly;
using TgPoster.API.Domain.UseCases.Repost.AddRepostDestination;
using TgPoster.Exceptions.BadRequest;
using TgPoster.Exceptions.NotFound;
using TgPoster.Telegram.Abstractions;
using TgPoster.Telegram.Models;

namespace TgPoster.API.Domain.Tests.Repost;

public class AddRepostDestinationUseCaseShould
{
	private readonly Mock<ITelegramChatService> chatService;
	private readonly Guid discoveredId = Guid.NewGuid();
	private readonly Guid sessionId = Guid.NewGuid();
	private readonly Mock<IAddRepostDestinationStorage> storage;
	private readonly AddRepostDestinationUseCase sut;
	private readonly Guid userId = Guid.NewGuid();

	public AddRepostDestinationUseCaseShould()
	{
		storage = new Mock<IAddRepostDestinationStorage>();
		chatService = new Mock<ITelegramChatService>();
		var identityProvider = new Mock<IIdentityProvider>();
		identityProvider.Setup(x => x.Current).Returns(new Identity(userId));

		storage.Setup(s => s.GetSettingsInfoAsync(It.IsAny<Guid>(), userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(new RepostSettingsInfo(sessionId, 0, 0, 1, 0, null, false, false));

		storage.Setup(s => s.UpsertDiscoveredChannelAsync(
				It.IsAny<long>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int?>(),
				It.IsAny<ChatType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(discoveredId);

		sut = new AddRepostDestinationUseCase(storage.Object, chatService.Object, identityProvider.Object);
	}

	[Fact]
	public async Task ThrowRepostSettingsNotFoundException_WhenSettingsMissing()
	{
		storage.Setup(s => s.GetSettingsInfoAsync(It.IsAny<Guid>(), userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync((RepostSettingsInfo?)null);

		var command = new AddRepostDestinationCommand(Guid.NewGuid(), "@channel");

		await Should.ThrowAsync<RepostSettingsNotFoundException>(async () =>
			await sut.Handle(command, CancellationToken.None));
	}

	[Fact]
	public async Task ThrowRepostDestinationAlreadyExists_WhenChannelAlreadyAdded()
	{
		var info = SetupChat(true, true);
		storage.Setup(s => s.DestinationExistsAsync(It.IsAny<Guid>(), info.Id, It.IsAny<CancellationToken>()))
			.ReturnsAsync(true);

		var command = new AddRepostDestinationCommand(Guid.NewGuid(), "@channel");

		await Should.ThrowAsync<RepostDestinationAlreadyExistsException>(async () =>
			await sut.Handle(command, CancellationToken.None));

		VerifyAddDestinationNeverCalled();
	}

	[Fact]
	public async Task ThrowNoWritePermission_WhenCannotSendMessages()
	{
		SetupChat(false, false);

		var command = new AddRepostDestinationCommand(Guid.NewGuid(), "@channel");

		await Should.ThrowAsync<TelegramChatNoWritePermissionException>(async () =>
			await sut.Handle(command, CancellationToken.None));

		VerifyAddDestinationNeverCalled();
	}

	[Fact]
	public async Task ThrowNoMediaPermission_WhenCannotSendMedia()
	{
		SetupChat(true, false);

		var command = new AddRepostDestinationCommand(Guid.NewGuid(), "@channel");

		await Should.ThrowAsync<TelegramChatNoMediaPermissionException>(async () =>
			await sut.Handle(command, CancellationToken.None));

		VerifyAddDestinationNeverCalled();
	}

	[Fact]
	public async Task RecordDiscoverStatus_EvenWhenBlocked()
	{
		var info = SetupChat(false, false);

		var command = new AddRepostDestinationCommand(Guid.NewGuid(), "@channel");

		await Should.ThrowAsync<TelegramChatNoWritePermissionException>(async () =>
			await sut.Handle(command, CancellationToken.None));

		storage.Verify(s => s.UpsertDiscoveredChannelAsync(
			info.Id, It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int?>(),
			It.IsAny<ChatType>(), false, false, It.IsAny<CancellationToken>()), Times.Once);
	}

	[Fact]
	public async Task AddDestinationAndReturnBothIds_WhenPermissionsValid()
	{
		SetupChat(true, true);

		var destinationId = Guid.NewGuid();
		storage.Setup(s => s.AddDestinationAsync(
				It.IsAny<Guid>(), It.IsAny<long>(), It.IsAny<string?>(), It.IsAny<string?>(),
				It.IsAny<int?>(), It.IsAny<ChatType>(), It.IsAny<ChatStatus>(), It.IsAny<string?>(),
				It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(),
				It.IsAny<int?>(), It.IsAny<bool>(), It.IsAny<bool>(),
				It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<RepostSourceMode?>(),
				It.IsAny<CancellationToken>()))
			.ReturnsAsync(destinationId);

		var command = new AddRepostDestinationCommand(Guid.NewGuid(), "@channel");

		var response = await sut.Handle(command, CancellationToken.None);

		response.Id.ShouldBe(destinationId);
		response.DiscoveredChannelId.ShouldBe(discoveredId);
		storage.Verify(s => s.AddDestinationAsync(
			It.IsAny<Guid>(), It.IsAny<long>(), It.IsAny<string?>(), It.IsAny<string?>(),
			It.IsAny<int?>(), It.IsAny<ChatType>(), It.IsAny<ChatStatus>(), It.IsAny<string?>(),
			discoveredId, It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(),
			It.IsAny<int?>(), false, false, false, false, null, It.IsAny<CancellationToken>()), Times.Once);
	}

	[Fact]
	public async Task CopyDefaultSettingsToNewDestination()
	{
		storage.Setup(s => s.GetSettingsInfoAsync(It.IsAny<Guid>(), userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(new RepostSettingsInfo(sessionId, 15, 120, 3, 40, 7, true, true));
		SetupChat(true, true);

		var command = new AddRepostDestinationCommand(Guid.NewGuid(), "@channel");
		await sut.Handle(command, CancellationToken.None);

		storage.Verify(s => s.AddDestinationAsync(
			It.IsAny<Guid>(), It.IsAny<long>(), It.IsAny<string?>(), It.IsAny<string?>(),
			It.IsAny<int?>(), It.IsAny<ChatType>(), It.IsAny<ChatStatus>(), It.IsAny<string?>(),
			It.IsAny<Guid>(), 15, 120, 3, 40, 7, true, true, false, false, null, It.IsAny<CancellationToken>()), Times.Once);
	}

	[Fact]
	public async Task RecordMembersRightsInDiscoverAndAccountBan_WhenAccountIsRestricted()
	{
		var info = SetupChat(false, true, isAccountRestricted: true);

		await Should.ThrowAsync<TelegramChatNoWritePermissionException>(async () =>
			await sut.Handle(new AddRepostDestinationCommand(Guid.NewGuid(), "@channel"), CancellationToken.None));

		storage.Verify(s => s.UpsertDiscoveredChannelAsync(
			info.Id, It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<int?>(),
			It.IsAny<ChatType>(), true, true, It.IsAny<CancellationToken>()), Times.Once);
		storage.Verify(s => s.AddAccountBanAsync(
			sessionId, info.Id, It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
		storage.Verify(s => s.RemoveAccountBanAsync(
			It.IsAny<Guid>(), It.IsAny<long>(), It.IsAny<CancellationToken>()), Times.Never);
	}

	[Fact]
	public async Task NotRecordAccountBan_WhenChatItselfForbidsWriting()
	{
		SetupChat(false, false);

		await Should.ThrowAsync<TelegramChatNoWritePermissionException>(async () =>
			await sut.Handle(new AddRepostDestinationCommand(Guid.NewGuid(), "@channel"), CancellationToken.None));

		storage.Verify(s => s.AddAccountBanAsync(
			It.IsAny<Guid>(), It.IsAny<long>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
	}

	[Fact]
	public async Task RemoveAccountBan_WhenDestinationAdded()
	{
		var info = SetupChat(true, true);

		await sut.Handle(new AddRepostDestinationCommand(Guid.NewGuid(), "@channel"), CancellationToken.None);

		storage.Verify(s => s.RemoveAccountBanAsync(sessionId, info.Id, It.IsAny<CancellationToken>()), Times.Once);
	}

	[Fact]
	public async Task KeepAccountBan_WhenChatForbidsMedia()
	{
		SetupChat(true, false);

		await Should.ThrowAsync<TelegramChatNoMediaPermissionException>(async () =>
			await sut.Handle(new AddRepostDestinationCommand(Guid.NewGuid(), "@channel"), CancellationToken.None));

		storage.Verify(s => s.RemoveAccountBanAsync(
			It.IsAny<Guid>(), It.IsAny<long>(), It.IsAny<CancellationToken>()), Times.Never);
	}

	private TelegramChatInfo SetupChat(bool canSendMessages, bool canSendMedia, bool isAccountRestricted = false)
	{
		var info = new TelegramChatInfo
		{
			Id = 12345,
			AccessHash = 999,
			Title = "Test Channel",
			Username = "testchannel",
			IsChannel = true,
			IsGroup = false,
			CanSendMessages = canSendMessages,
			CanSendMedia = canSendMedia,
			// Личное ограничение аккаунта не меняет общих прав участника
			MembersCanSendMessages = canSendMessages || isAccountRestricted,
			MembersCanSendMedia = canSendMedia || isAccountRestricted,
			IsAccountRestricted = isAccountRestricted,
			Peer = TelegramPeer.Channel(12345, 999)
		};

		chatService.Setup(c => c.GetChatInfoAsync(sessionId, It.IsAny<string>(), It.IsAny<bool>()))
			.ReturnsAsync(info);
		chatService.Setup(c => c.GetFullChannelInfoAsync(sessionId, It.IsAny<TelegramChatInfo>()))
			.ReturnsAsync(new TelegramChannelInfoResult
			{
				Title = info.Title,
				Username = info.Username,
				MemberCount = 1000,
				IsChannel = true,
				IsGroup = false,
				AvatarThumbnail = null
			});

		return info;
	}

	private void VerifyAddDestinationNeverCalled() =>
		storage.Verify(s => s.AddDestinationAsync(
			It.IsAny<Guid>(), It.IsAny<long>(), It.IsAny<string?>(), It.IsAny<string?>(),
			It.IsAny<int?>(), It.IsAny<ChatType>(), It.IsAny<ChatStatus>(), It.IsAny<string?>(),
			It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(),
			It.IsAny<int?>(), It.IsAny<bool>(), It.IsAny<bool>(),
			It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<RepostSourceMode?>(),
			It.IsAny<CancellationToken>()), Times.Never);
}