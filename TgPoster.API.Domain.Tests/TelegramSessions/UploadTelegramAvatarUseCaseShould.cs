using Microsoft.AspNetCore.Http;
using Moq;
using Security.IdentityServices;
using Shouldly;
using TgPoster.API.Domain.UseCases.TelegramSessions.UploadTelegramAvatar;
using TgPoster.Exceptions.BadRequest;
using TgPoster.Exceptions.NotFound;
using TgPoster.Telegram.Abstractions;
using TgPoster.Telegram.Models;

namespace TgPoster.API.Domain.Tests.TelegramSessions;

public sealed class UploadTelegramAvatarUseCaseShould
{
	private readonly Mock<IUploadTelegramAvatarStorage> storage = new();
	private readonly Mock<ITelegramProfileService> profileService = new();
	private readonly Guid sessionId = Guid.NewGuid();
	private readonly Guid userId = Guid.NewGuid();
	private readonly UploadTelegramAvatarUseCase sut;

	public UploadTelegramAvatarUseCaseShould()
	{
		var identityProvider = new Mock<IIdentityProvider>();
		identityProvider.Setup(x => x.Current).Returns(new Identity(userId));
		storage.Setup(x => x.ExistsAsync(userId, sessionId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(true);

		sut = new UploadTelegramAvatarUseCase(storage.Object, profileService.Object, identityProvider.Object);
	}

	[Theory]
	[InlineData("avatar.jpg", "image/jpeg")]
	[InlineData("avatar.png", "image/png")]
	[InlineData("avatar.webp", "image/webp")]
	public async Task UploadStream_WhenFileIsValidImage(string fileName, string contentType)
	{
		var file = CreateFormFile(fileName, contentType, [1, 2, 3]);
		profileService.Setup(x => x.UploadAvatarAsync(
				sessionId,
				It.IsAny<Stream>(),
				fileName,
				It.IsAny<CancellationToken>()))
			.ReturnsAsync(new TelegramAccountProfile
			{
				FirstName = "Анна",
				IsPremium = false,
				BioMaxLength = 70,
				HasAvatar = true,
				AvatarUrl = "data:image/png;base64,AA==",
				AvailablePersonalChannels = []
			});

		var result = await sut.Handle(new UploadTelegramAvatarCommand(sessionId, file), CancellationToken.None);

		result.HasAvatar.ShouldBeTrue();
		profileService.Verify(
			x => x.UploadAvatarAsync(sessionId, It.IsAny<Stream>(), fileName, It.IsAny<CancellationToken>()),
			Times.Once);
	}

	[Fact]
	public async Task ThrowNotFound_WhenSessionIsForeign()
	{
		storage.Setup(x => x.ExistsAsync(userId, sessionId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(false);
		var file = CreateFormFile("avatar.jpg", "image/jpeg", [1, 2, 3]);

		await Should.ThrowAsync<TelegramSessionEntityNotFoundException>(() =>
			sut.Handle(new UploadTelegramAvatarCommand(sessionId, file), CancellationToken.None));

		profileService.Verify(
			x => x.UploadAvatarAsync(It.IsAny<Guid>(), It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()),
			Times.Never);
	}

	[Fact]
	public async Task ThrowProfileException_WhenFileIsEmpty()
	{
		var file = CreateFormFile("avatar.jpg", "image/jpeg", []);

		await Should.ThrowAsync<TelegramProfileException>(() =>
			sut.Handle(new UploadTelegramAvatarCommand(sessionId, file), CancellationToken.None));
	}

	[Fact]
	public async Task ThrowProfileException_WhenFileExceedsSizeLimit()
	{
		var fileMock = new Mock<IFormFile>();
		fileMock.Setup(x => x.Length).Returns(10 * 1024 * 1024 + 1);
		fileMock.Setup(x => x.FileName).Returns("avatar.jpg");
		fileMock.Setup(x => x.ContentType).Returns("image/jpeg");

		await Should.ThrowAsync<TelegramProfileException>(() =>
			sut.Handle(new UploadTelegramAvatarCommand(sessionId, fileMock.Object), CancellationToken.None));
	}

	[Theory]
	[InlineData("avatar.gif", "image/gif")]
	[InlineData("avatar.pdf", "application/pdf")]
	[InlineData("avatar.jpg", "application/octet-stream")]
	public async Task ThrowProfileException_WhenFileTypeIsUnsupported(string fileName, string contentType)
	{
		var file = CreateFormFile(fileName, contentType, [1, 2, 3]);

		await Should.ThrowAsync<TelegramProfileException>(() =>
			sut.Handle(new UploadTelegramAvatarCommand(sessionId, file), CancellationToken.None));
	}

	private static IFormFile CreateFormFile(string fileName, string contentType, byte[] content)
	{
		var stream = new MemoryStream(content);
		return new FormFile(stream, 0, content.Length, "file", fileName)
		{
			Headers = new HeaderDictionary(),
			ContentType = contentType
		};
	}
}
