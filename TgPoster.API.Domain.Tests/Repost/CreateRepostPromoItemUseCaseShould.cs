using System.Net;
using System.Text;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.AspNetCore.Http;
using Moq;
using Security.IdentityServices;
using Shouldly;
using TgPoster.API.Domain.ConfigModels;
using TgPoster.API.Domain.Services;
using TgPoster.API.Domain.UseCases.Repost.CreateRepostPromoItem;
using TgPoster.API.Domain.UseCases.Repost.GetRepostSettings;
using TgPoster.Exceptions.BadRequest;
using TgPoster.Exceptions.NotFound;

namespace TgPoster.API.Domain.Tests.Repost;

public class CreateRepostPromoItemUseCaseShould
{
	private readonly FileAccessTokenService fileAccess =
		new(new TelegramOptions { SecretKey = "test-secret-key" }, TimeProvider.System);
	private readonly Mock<IAmazonS3> s3 = new();
	private readonly S3Options s3Options = new()
	{
		AccessKey = "test",
		SecretKey = "test",
		ServiceUrl = "http://127.0.0.1:9000",
		BucketName = "bucket"
	};
	private readonly Guid settingsId = Guid.NewGuid();
	private readonly Mock<ICreateRepostPromoItemStorage> storage = new();
	private readonly CreateRepostPromoItemUseCase sut;
	private readonly Guid userId = Guid.NewGuid();

	public CreateRepostPromoItemUseCaseShould()
	{
		var identityProvider = new Mock<IIdentityProvider>();
		identityProvider.Setup(x => x.Current).Returns(new Identity(userId));

		storage.Setup(s => s.SettingsExistsAsync(settingsId, userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(true);
		s3.Setup(x => x.PutObjectAsync(It.IsAny<PutObjectRequest>(), It.IsAny<CancellationToken>()))
			.ReturnsAsync(new PutObjectResponse { HttpStatusCode = HttpStatusCode.OK });

		sut = new CreateRepostPromoItemUseCase(
			storage.Object,
			s3.Object,
			s3Options,
			fileAccess,
			identityProvider.Object);
	}

	[Fact]
	public async Task UploadMediaToRepostMediaPrefixAndAssignAccessTokens_WhenFilesValid()
	{
		List<string> uploadedKeys = [];
		s3.Setup(x => x.PutObjectAsync(It.IsAny<PutObjectRequest>(), It.IsAny<CancellationToken>()))
			.Callback<PutObjectRequest, CancellationToken>((req, _) => uploadedKeys.Add(req.Key))
			.ReturnsAsync(new PutObjectResponse { HttpStatusCode = HttpStatusCode.OK });

		storage.Setup(s => s.CreateAsync(
				settingsId,
				It.IsAny<string[]>(),
				It.IsAny<IReadOnlyList<NewPromoFileRecord>>(),
				It.IsAny<CancellationToken>()))
			.ReturnsAsync((Guid _, string[] captions, IReadOnlyList<NewPromoFileRecord> files, CancellationToken _) =>
				new RepostPromoItemDto
				{
					Id = Guid.NewGuid(),
					IsActive = true,
					CaptionVariants = captions.ToList(),
					SentCount = 0,
					Created = DateTimeOffset.UtcNow,
					Files = files.Select(f => new RepostPromoFileDto
					{
						Id = f.Id,
						FileType = f.IsVideo ? "Video" : "Photo",
						ContentType = f.ContentType,
						FileName = f.FileName,
						Order = f.Order
					}).ToList()
				});

		var command = new CreateRepostPromoItemCommand(
			settingsId,
			["  Первый текст  ", "   ", "Второй текст"],
			[
				CreateFormFile("photo.jpg", "image/jpeg"),
				CreateFormFile("clip.mp4", "video/mp4")
			]);

		var result = await sut.Handle(command, CancellationToken.None);

		uploadedKeys.Count.ShouldBe(2);
		uploadedKeys.ShouldAllBe(k => k.StartsWith("repost-media/", StringComparison.Ordinal));
		result.CaptionVariants.ShouldBe(["Первый текст", "Второй текст"]);
		result.Files.Count.ShouldBe(2);
		result.Files.ShouldAllBe(f => !string.IsNullOrEmpty(f.AccessToken));
		result.Files.ShouldAllBe(f => fileAccess.IsValid(f.Id, f.AccessToken));
	}

	[Fact]
	public async Task CreateTextOnlyPromoItem_WhenNoFilesProvided()
	{
		storage.Setup(s => s.CreateAsync(
				settingsId,
				It.Is<string[]>(c => c.Length == 1 && c[0] == "Только текст"),
				It.Is<IReadOnlyList<NewPromoFileRecord>>(f => f.Count == 0),
				It.IsAny<CancellationToken>()))
			.ReturnsAsync(new RepostPromoItemDto
			{
				Id = Guid.NewGuid(),
				IsActive = true,
				CaptionVariants = ["Только текст"],
				SentCount = 0,
				Created = DateTimeOffset.UtcNow,
				Files = []
			});

		var result = await sut.Handle(
			new CreateRepostPromoItemCommand(settingsId, ["  Только текст  "], []),
			CancellationToken.None);

		result.Files.ShouldBeEmpty();
		s3.Verify(x => x.PutObjectAsync(It.IsAny<PutObjectRequest>(), It.IsAny<CancellationToken>()), Times.Never);
	}

	[Fact]
	public async Task ThrowRepostSettingsNotFoundException_WhenCampaignMissing()
	{
		var foreignId = Guid.NewGuid();
		storage.Setup(s => s.SettingsExistsAsync(foreignId, userId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(false);

		await Should.ThrowAsync<RepostSettingsNotFoundException>(() =>
			sut.Handle(new CreateRepostPromoItemCommand(foreignId, ["Текст"], []), CancellationToken.None));
	}

	[Fact]
	public async Task ThrowInvalidRepostSettingsException_WhenNoFilesAndNoCaptions()
	{
		await Should.ThrowAsync<InvalidRepostSettingsException>(() =>
			sut.Handle(new CreateRepostPromoItemCommand(settingsId, ["   "], []), CancellationToken.None));
	}

	[Fact]
	public async Task ThrowInvalidRepostSettingsException_WhenMoreThanTenFiles()
	{
		var files = Enumerable.Range(0, 11)
			.Select(i => CreateFormFile($"p{i}.jpg", "image/jpeg"))
			.ToList();

		await Should.ThrowAsync<InvalidRepostSettingsException>(() =>
			sut.Handle(new CreateRepostPromoItemCommand(settingsId, [], files), CancellationToken.None));
	}

	[Fact]
	public async Task ThrowInvalidRepostSettingsException_WhenUnsupportedMimeType()
	{
		var file = CreateFormFile("doc.pdf", "application/pdf");

		await Should.ThrowAsync<InvalidRepostSettingsException>(() =>
			sut.Handle(new CreateRepostPromoItemCommand(settingsId, [], [file]), CancellationToken.None));
		s3.Verify(x => x.PutObjectAsync(It.IsAny<PutObjectRequest>(), It.IsAny<CancellationToken>()), Times.Never);
	}

	private static IFormFile CreateFormFile(string fileName, string contentType)
	{
		var bytes = Encoding.UTF8.GetBytes("test-content");
		var stream = new MemoryStream(bytes);
		return new FormFile(stream, 0, bytes.Length, "files", fileName)
		{
			Headers = new HeaderDictionary(),
			ContentType = contentType
		};
	}
}
