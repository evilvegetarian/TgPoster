using Moq;
using Security.IdentityServices;
using Shouldly;
using TgPoster.API.Domain.UseCases.TelegramSessions.DeleteTelegramAvatar;
using TgPoster.Exceptions.NotFound;
using TgPoster.Telegram.Abstractions;
using TgPoster.Telegram.Models;

namespace TgPoster.API.Domain.Tests.TelegramSessions;

public sealed class DeleteTelegramAvatarUseCaseShould
{
	private readonly Mock<IDeleteTelegramAvatarStorage> storage = new();
	private readonly Mock<ITelegramProfileService> profileService = new();
	private readonly Guid sessionId = Guid.NewGuid();
	private readonly Guid userId = Guid.NewGuid();
	private readonly DeleteTelegramAvatarUseCase sut;

	public DeleteTelegramAvatarUseCaseShould()
	{
		var identityProvider = new Mock<IIdentityProvider>();
		identityProvider.Setup(x => x.Current).Returns(new Identity(userId));
		storage.Setup(x => x.ExistsAsync(userId, sessionId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(true);

		sut = new DeleteTelegramAvatarUseCase(storage.Object, profileService.Object, identityProvider.Object);
	}

	[Fact]
	public async Task DeleteAvatar_WhenSessionBelongsToUser()
	{
		profileService.Setup(x => x.DeleteAvatarAsync(sessionId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(new TelegramAccountProfile
			{
				FirstName = "Иван",
				IsPremium = false,
				BioMaxLength = 70,
				HasAvatar = false,
				AvailablePersonalChannels = []
			});

		var result = await sut.Handle(new DeleteTelegramAvatarCommand(sessionId), CancellationToken.None);

		result.HasAvatar.ShouldBeFalse();
		profileService.Verify(x => x.DeleteAvatarAsync(sessionId, It.IsAny<CancellationToken>()), Times.Once);
	}

	[Fact]
	public async Task ThrowNotFound_WhenSessionIsForeign()
	{
		storage.Setup(x => x.ExistsAsync(userId, sessionId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(false);

		await Should.ThrowAsync<TelegramSessionEntityNotFoundException>(() =>
			sut.Handle(new DeleteTelegramAvatarCommand(sessionId), CancellationToken.None));

		profileService.Verify(x => x.DeleteAvatarAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
	}
}
