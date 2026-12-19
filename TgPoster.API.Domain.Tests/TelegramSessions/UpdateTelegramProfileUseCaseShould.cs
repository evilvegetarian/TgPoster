using Moq;
using Security.IdentityServices;
using Shouldly;
using TgPoster.API.Domain.UseCases.TelegramSessions.UpdateTelegramProfile;
using TgPoster.Exceptions.BadRequest;
using TgPoster.Exceptions.NotFound;
using TgPoster.Telegram.Abstractions;
using TgPoster.Telegram.Models;

namespace TgPoster.API.Domain.Tests.TelegramSessions;

public sealed class UpdateTelegramProfileUseCaseShould
{
	private readonly Mock<IUpdateTelegramProfileStorage> storage = new();
	private readonly Mock<ITelegramProfileService> profileService = new();
	private readonly Guid sessionId = Guid.NewGuid();
	private readonly Guid userId = Guid.NewGuid();
	private readonly UpdateTelegramProfileUseCase sut;

	public UpdateTelegramProfileUseCaseShould()
	{
		var identityProvider = new Mock<IIdentityProvider>();
		identityProvider.Setup(x => x.Current).Returns(new Identity(userId));
		storage.Setup(x => x.ExistsAsync(userId, sessionId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(true);

		sut = new UpdateTelegramProfileUseCase(storage.Object, profileService.Object, identityProvider.Object);
	}

	[Fact]
	public async Task TrimFieldsAndUpdateProfile_WhenInputIsValid()
	{
		profileService.Setup(x => x.UpdateProfileAsync(
				sessionId,
				It.Is<TelegramProfileUpdate>(u =>
					u.FirstName == "Анна"
					&& u.LastName == "Смирнова"
					&& u.Bio == "Канал @news"
					&& u.PersonalChannelId == 777),
				It.IsAny<CancellationToken>()))
			.ReturnsAsync(CreateProfile());

		var result = await sut.Handle(
			new UpdateTelegramProfileCommand(sessionId, "  Анна  ", "  Смирнова  ", "  Канал @news  ", 777),
			CancellationToken.None);

		result.FirstName.ShouldBe("Анна");
		profileService.VerifyAll();
	}

	[Fact]
	public async Task ThrowNotFound_WhenSessionIsForeign()
	{
		storage.Setup(x => x.ExistsAsync(userId, sessionId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(false);

		await Should.ThrowAsync<TelegramSessionEntityNotFoundException>(() =>
			sut.Handle(new UpdateTelegramProfileCommand(sessionId, "Анна", null, null, null), CancellationToken.None));

		profileService.Verify(
			x => x.UpdateProfileAsync(It.IsAny<Guid>(), It.IsAny<TelegramProfileUpdate>(), It.IsAny<CancellationToken>()),
			Times.Never);
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public async Task ThrowProfileException_WhenFirstNameIsEmpty(string firstName)
	{
		await Should.ThrowAsync<TelegramProfileException>(() =>
			sut.Handle(new UpdateTelegramProfileCommand(sessionId, firstName, null, null, null), CancellationToken.None));
	}

	[Fact]
	public async Task ThrowProfileException_WhenFirstNameExceedsLimit()
	{
		var tooLong = new string('а', 65);

		await Should.ThrowAsync<TelegramProfileException>(() =>
			sut.Handle(new UpdateTelegramProfileCommand(sessionId, tooLong, null, null, null), CancellationToken.None));
	}

	[Fact]
	public async Task ThrowProfileException_WhenLastNameExceedsLimit()
	{
		var tooLong = new string('б', 65);

		await Should.ThrowAsync<TelegramProfileException>(() =>
			sut.Handle(new UpdateTelegramProfileCommand(sessionId, "Имя", tooLong, null, null), CancellationToken.None));
	}

	[Fact]
	public async Task ThrowProfileException_WhenBioExceedsMaxLimit()
	{
		var tooLong = new string('в', 141);

		await Should.ThrowAsync<TelegramProfileException>(() =>
			sut.Handle(new UpdateTelegramProfileCommand(sessionId, "Имя", null, tooLong, null), CancellationToken.None));
	}

	private static TelegramAccountProfile CreateProfile() => new()
	{
		FirstName = "Анна",
		LastName = "Смирнова",
		Bio = "Канал @news",
		IsPremium = false,
		BioMaxLength = 70,
		HasAvatar = false,
		PersonalChannelId = 777,
		AvailablePersonalChannels = []
	};
}
