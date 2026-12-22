using Moq;
using Security.Cryptography;
using Security.IdentityServices;
using Shared.Enums;
using Shared.Telegram;
using Shared.Utilities;
using Shouldly;
using TgPoster.API.Domain.ConfigModels;
using TgPoster.API.Domain.UseCases.Schedules.CreateSchedule;
using TgPoster.API.Domain.UseCases.Schedules.UpdateSchedule;
using TgPoster.Exceptions.BadRequest;
using TgPoster.Exceptions.NotFound;
using InvalidTimeZoneException = TgPoster.Exceptions.BadRequest.InvalidTimeZoneException;

namespace TgPoster.API.Domain.Tests.Schedule;

public sealed class ScheduleYouTubeAccountOwnershipShould : IDisposable
{
	private readonly Mock<ICryptoAES> aes = new();
	private readonly TelegramBotManager botManager = new();
	private readonly Mock<ICreateScheduleStorage> createStorage = new();
	private readonly Mock<IIdentityProvider> identity = new();
	private readonly TelegramOptions options = new() { SecretKey = "key" };
	private readonly Mock<IUpdateScheduleStorage> updateStorage = new();
	private readonly Guid userId = Guid.NewGuid();

	public ScheduleYouTubeAccountOwnershipShould()
	{
		identity.Setup(x => x.Current).Returns(new Identity(userId));
	}

	public void Dispose()
	{
		botManager.Dispose();
	}

	[Fact]
	public async Task CreateThrowsNotFound_WhenYouTubeAccountBelongsToAnotherUser()
	{
		var command = new CreateScheduleCommand("Канал", Guid.NewGuid(), "@channel", Guid.NewGuid());
		createStorage.Setup(x => x.GetApiTokenAsync(command.TelegramBotId, userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync("encrypted");
		var sut = new CreateScheduleUseCase(options, createStorage.Object, identity.Object, aes.Object, botManager);

		await Should.ThrowAsync<YouTubeAccountNotFoundException>(() => sut.Handle(command, CancellationToken.None));

		aes.VerifyNoOtherCalls();
		createStorage.Verify(x => x.CreateScheduleAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<Guid>(),
			It.IsAny<long>(), It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<string>(),
			It.IsAny<CancellationToken>()), Times.Never);
	}

	[Fact]
	public async Task CreateThrowsInvalidTimeZone_WhenIanaIdInvalid()
	{
		var command = new CreateScheduleCommand("Канал", Guid.NewGuid(), "@channel", null, "Invalid/Zone");
		var sut = new CreateScheduleUseCase(options, createStorage.Object, identity.Object, aes.Object, botManager);

		await Should.ThrowAsync<InvalidTimeZoneException>(() => sut.Handle(command, CancellationToken.None));

		createStorage.VerifyNoOtherCalls();
	}

	[Fact]
	public async Task UpdateThrowsNotFound_WhenYouTubeAccountBelongsToAnotherUser()
	{
		var command = new UpdateScheduleCommand(Guid.NewGuid(), "Канал", Guid.NewGuid(), null, null, null);
		var sut = new UpdateScheduleUseCase(updateStorage.Object, identity.Object, options, aes.Object, botManager);

		await Should.ThrowAsync<YouTubeAccountNotFoundException>(() => sut.Handle(command, CancellationToken.None));

		updateStorage.Verify(x => x.UpdateScheduleAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<string?>(),
			It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<bool?>(), It.IsAny<int?>(),
			It.IsAny<string?>(), It.IsAny<ScheduleReactionMode?>(), It.IsAny<string[]?>(),
			null, null, It.IsAny<CancellationToken>()), Times.Never);
	}

	[Fact]
	public async Task UpdateSavesYouTubeAccount_WhenItBelongsToUser()
	{
		var command = new UpdateScheduleCommand(Guid.NewGuid(), "Канал", Guid.NewGuid(), null, null, null);
		updateStorage.Setup(x => x.YouTubeAccountExistsAsync(command.YouTubeAccountId!.Value, userId,
				It.IsAny<CancellationToken>()))
			.ReturnsAsync(true);
		var sut = new UpdateScheduleUseCase(updateStorage.Object, identity.Object, options, aes.Object, botManager);

		await sut.Handle(command, CancellationToken.None);

		updateStorage.Verify(x => x.UpdateScheduleAsync(command.Id, userId, command.Name, command.YouTubeAccountId,
			null, null, null, null, null, null, null, null, null, It.IsAny<CancellationToken>()), Times.Once);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(15)]
	[InlineData(60)]
	public async Task UpdateSavesValidTimeJitter(int jitterMinutes)
	{
		var command = new UpdateScheduleCommand(Guid.NewGuid(), null, null, null, null, null, jitterMinutes);
		var sut = new UpdateScheduleUseCase(updateStorage.Object, identity.Object, options, aes.Object, botManager);

		await sut.Handle(command, CancellationToken.None);

		updateStorage.Verify(x => x.UpdateScheduleAsync(command.Id, userId, null, null,
			null, null, null, jitterMinutes, null, null, null, null, null, It.IsAny<CancellationToken>()), Times.Once);
	}

	[Theory]
	[InlineData(-1)]
	[InlineData(61)]
	public async Task UpdateThrowsInvalidTimeJitter_WhenOutOfRange(int jitterMinutes)
	{
		var command = new UpdateScheduleCommand(Guid.NewGuid(), null, null, null, null, null, jitterMinutes);
		var sut = new UpdateScheduleUseCase(updateStorage.Object, identity.Object, options, aes.Object, botManager);

		await Should.ThrowAsync<InvalidTimeJitterException>(() => sut.Handle(command, CancellationToken.None));

		updateStorage.VerifyNoOtherCalls();
	}

	[Theory]
	[InlineData("Europe/Moscow", "Europe/Moscow")]
	[InlineData("america/new_york", "America/New_York")]
	public async Task UpdateSavesCanonicalTimeZone_WhenIanaIdValid(string input, string expectedCanonical)
	{
		var command = new UpdateScheduleCommand(Guid.NewGuid(), null, null, null, null, null, null, input);
		var sut = new UpdateScheduleUseCase(updateStorage.Object, identity.Object, options, aes.Object, botManager);

		await sut.Handle(command, CancellationToken.None);

		updateStorage.Verify(x => x.UpdateScheduleAsync(command.Id, userId, null, null,
			null, null, null, null, expectedCanonical, null, null, null, null, It.IsAny<CancellationToken>()), Times.Once);
	}

	[Fact]
	public async Task UpdateThrowsInvalidTimeZone_WhenIanaIdInvalid()
	{
		var command = new UpdateScheduleCommand(Guid.NewGuid(), null, null, null, null, null, null, "Invalid/Zone");
		var sut = new UpdateScheduleUseCase(updateStorage.Object, identity.Object, options, aes.Object, botManager);

		await Should.ThrowAsync<InvalidTimeZoneException>(() => sut.Handle(command, CancellationToken.None));

		updateStorage.VerifyNoOtherCalls();
	}

	[Theory]
	[InlineData("en", "  ◇ ◆ ◇  ", "◇ ◆ ◇")]
	[InlineData("ru", "", "")]
	[InlineData("", null, null)]
	public async Task SaveTranslationSettings_WhenScheduleUpdated(string language, string? input, string? separator)
	{
		var command = new UpdateScheduleCommand(Guid.NewGuid(), null, null, null, null, null,
			TranslationLanguage: language, TranslationSeparator: input);
		var sut = new UpdateScheduleUseCase(updateStorage.Object, identity.Object, options, aes.Object, botManager);

		await sut.Handle(command, CancellationToken.None);

		updateStorage.Verify(x => x.UpdateScheduleAsync(command.Id, userId, null, null, null, null, null, null,
			null, null, null, language, separator, It.IsAny<CancellationToken>()), Times.Once);
	}

	[Fact]
	public async Task UpdateSavesNormalizedDeduplicatedReactions_WhenValid()
	{
		var command = new UpdateScheduleCommand(
			Guid.NewGuid(), null, null, null, null, null, null, null,
			ScheduleReactionMode.Selected, ["❤️", "❤", " 👍 ", "⚡️"]);
		var sut = new UpdateScheduleUseCase(updateStorage.Object, identity.Object, options, aes.Object, botManager);

		await sut.Handle(command, CancellationToken.None);

		updateStorage.Verify(x => x.UpdateScheduleAsync(
			command.Id, userId, null, null, null, null, null, null, null,
			ScheduleReactionMode.Selected,
			It.Is<string[]>(arr => arr.SequenceEqual(new[] { "❤", "👍", "⚡" })),
			null, null, It.IsAny<CancellationToken>()), Times.Once);
	}

	[Fact]
	public async Task UpdateThrowsInvalidReactionSettings_WhenEmojiUnsupported()
	{
		var command = new UpdateScheduleCommand(
			Guid.NewGuid(), null, null, null, null, null, null, null,
			ScheduleReactionMode.Selected, ["👍", "✅"]);
		var sut = new UpdateScheduleUseCase(updateStorage.Object, identity.Object, options, aes.Object, botManager);

		await Should.ThrowAsync<InvalidReactionSettingsException>(() => sut.Handle(command, CancellationToken.None));

		updateStorage.VerifyNoOtherCalls();
	}

	[Fact]
	public async Task UpdateThrowsInvalidReactionSettings_WhenSelectedModeHasNoEmojis()
	{
		var command = new UpdateScheduleCommand(
			Guid.NewGuid(), null, null, null, null, null, null, null,
			ScheduleReactionMode.Selected, []);
		var sut = new UpdateScheduleUseCase(updateStorage.Object, identity.Object, options, aes.Object, botManager);

		await Should.ThrowAsync<InvalidReactionSettingsException>(() => sut.Handle(command, CancellationToken.None));

		updateStorage.VerifyNoOtherCalls();
	}

	[Fact]
	public async Task UpdateSwitchesReactionModeToOff_WhenClearingEmojisInSelectedMode()
	{
		var id = Guid.NewGuid();
		updateStorage.Setup(x => x.GetReactionSettingsAsync(id, userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(new ScheduleReactionSettings(ScheduleReactionMode.Selected, ["👍"]));
		var command = new UpdateScheduleCommand(id, null, null, null, null, null, null, null, null, []);
		var sut = new UpdateScheduleUseCase(updateStorage.Object, identity.Object, options, aes.Object, botManager);

		await sut.Handle(command, CancellationToken.None);

		updateStorage.Verify(x => x.UpdateScheduleAsync(
			id, userId, null, null, null, null, null, null, null,
			ScheduleReactionMode.Off,
			It.Is<string[]>(arr => arr.Length == 0),
			null, null, It.IsAny<CancellationToken>()), Times.Once);
	}
}
