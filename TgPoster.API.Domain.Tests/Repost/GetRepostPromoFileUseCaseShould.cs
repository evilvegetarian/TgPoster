using System.Text;
using Amazon.S3;
using Amazon.S3.Model;
using Moq;
using Security.IdentityServices;
using Shouldly;
using TgPoster.API.Domain.ConfigModels;
using TgPoster.API.Domain.Services;
using TgPoster.API.Domain.UseCases.Repost.GetRepostPromoFile;
using TgPoster.Exceptions;
using TgPoster.Exceptions.NotFound;

namespace TgPoster.API.Domain.Tests.Repost;

public class GetRepostPromoFileUseCaseShould
{
	private readonly FileAccessTokenService fileAccess =
		new(new TelegramOptions { SecretKey = "test-secret-key" }, TimeProvider.System);
	private readonly Guid fileId = Guid.NewGuid();
	private readonly Mock<IIdentityProvider> identityProvider = new();
	private readonly Mock<IAmazonS3> s3 = new();
	private readonly S3Options s3Options = new()
	{
		AccessKey = "test",
		SecretKey = "test",
		ServiceUrl = "http://127.0.0.1:9000",
		BucketName = "bucket"
	};
	private readonly Mock<IGetRepostPromoFileStorage> storage = new();
	private readonly GetRepostPromoFileUseCase sut;
	private readonly Guid userId = Guid.NewGuid();

	public GetRepostPromoFileUseCaseShould()
	{
		storage.Setup(s => s.GetFileMetadataAsync(fileId, It.IsAny<CancellationToken>()))
			.ReturnsAsync(new RepostPromoFileMetadata(userId, "repost-media/file", "image/jpeg", "photo.jpg"));
		s3.Setup(x => x.GetObjectAsync("bucket", "repost-media/file", It.IsAny<CancellationToken>()))
			.ReturnsAsync(() => new GetObjectResponse
			{
				ResponseStream = new MemoryStream(Encoding.UTF8.GetBytes("img-bytes"))
			});

		sut = new GetRepostPromoFileUseCase(
			storage.Object,
			s3.Object,
			s3Options,
			fileAccess,
			identityProvider.Object);
	}

	[Fact]
	public async Task ReturnFile_WhenValidSignedTokenProvidedWithoutAuth()
	{
		identityProvider.Setup(x => x.Current).Returns(Identity.Anonymous);
		var token = fileAccess.Create(fileId);

		var result = await sut.Handle(new GetRepostPromoFileQuery(fileId, token), CancellationToken.None);

		result.ContentType.ShouldBe("image/jpeg");
		result.FileName.ShouldBe("photo.jpg");
		result.Stream.Length.ShouldBeGreaterThan(0);
	}

	[Fact]
	public async Task ReturnFile_WhenAuthenticatedOwnerWithoutToken()
	{
		identityProvider.Setup(x => x.Current).Returns(new Identity(userId));

		var result = await sut.Handle(new GetRepostPromoFileQuery(fileId, null), CancellationToken.None);

		result.FileName.ShouldBe("photo.jpg");
	}

	[Fact]
	public async Task ThrowAuthorizationRequiredException_WhenAnonymousAndNoValidToken()
	{
		identityProvider.Setup(x => x.Current).Returns(Identity.Anonymous);

		await Should.ThrowAsync<AuthorizationRequiredException>(() =>
			sut.Handle(new GetRepostPromoFileQuery(fileId, "invalid"), CancellationToken.None));
	}

	[Fact]
	public async Task ThrowFileNotExistException_WhenForeignUserWithoutToken()
	{
		identityProvider.Setup(x => x.Current).Returns(new Identity(Guid.NewGuid()));

		await Should.ThrowAsync<FileNotExistException>(() =>
			sut.Handle(new GetRepostPromoFileQuery(fileId, null), CancellationToken.None));
	}
}
