using Moq;
using Security.IdentityServices;
using Shouldly;
using TgPoster.API.Domain.UseCases.TelegramSessions.GetTelegramProfile;
using TgPoster.Exceptions.NotFound;
using TgPoster.Telegram.Abstractions;
using TgPoster.Telegram.Models;

namespace TgPoster.API.Domain.Tests.TelegramSessions;

public sealed class GetTelegramProfileUseCaseShould
{
	private readonly Mock<IGetTelegramProfileStorage> storage = new();
	private readonly Mock<ITelegramProfileService> profileService = new();
	private readonly Guid sessionId = Guid.NewGuid();
	private readonly Guid userId = Guid.NewGuid();
	private readonly GetTelegramProfileUseCase sut;

	public GetTelegramProfileUseCaseShould()
	{
		var identityProvider = new Mock<IIdentityProvider>();
		identityProvider.Setup(x => x.Current).Returns(new Identity(userId));
		storage.Setup(x => x.ExistsAsync(userId, sessionId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(true);

		sut = new GetTelegramProfileUseCase(storage.Object, profileService.Object, identityProvider.Object);
	}

	[Fact]
	public async Task ReturnProfile_WhenSessionBelongsToUser()
	{
		profileService.Setup(x => x.GetProfileAsync(sessionId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(new TelegramAccountProfile
			{
				FirstName = "Иван",
				LastName = "Иванов",
				Username = "ivan_test",
				Bio = "Мой канал @mychannel",
				IsPremium = true,
				BioMaxLength = 140,
				HasAvatar = true,
				AvatarUrl = "data:image/jpeg;base64,AA==",
				PersonalChannelId = 12345,
				AvailablePersonalChannels = [new TelegramPersonalChannel(12345, "Мой канал", "mychannel")]
			});

		var result = await sut.Handle(new GetTelegramProfileQuery(sessionId), CancellationToken.None);

		result.FirstName.ShouldBe("Иван");
		result.LastName.ShouldBe("Иванов");
		result.Username.ShouldBe("ivan_test");
		result.Bio.ShouldBe("Мой канал @mychannel");
		result.IsPremium.ShouldBeTrue();
		result.BioMaxLength.ShouldBe(140);
		result.HasAvatar.ShouldBeTrue();
		result.AvatarUrl.ShouldBe("data:image/jpeg;base64,AA==");
		result.PersonalChannelId.ShouldBe(12345);
		result.AvailablePersonalChannels.Count.ShouldBe(1);
		result.AvailablePersonalChannels[0].Username.ShouldBe("mychannel");
	}

	[Fact]
	public async Task ThrowNotFound_WhenSessionIsForeign()
	{
		storage.Setup(x => x.ExistsAsync(userId, sessionId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(false);

		await Should.ThrowAsync<TelegramSessionEntityNotFoundException>(() =>
			sut.Handle(new GetTelegramProfileQuery(sessionId), CancellationToken.None));

		profileService.Verify(x => x.GetProfileAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
	}
}
