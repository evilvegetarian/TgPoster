using System.Net;
using Amazon.S3;
using Amazon.S3.Model;
using MediatR;
using Security.IdentityServices;
using TgPoster.API.Domain.Services;
using TgPoster.API.Domain.UseCases.Repost.GetRepostSettings;
using TgPoster.Exceptions.BadRequest;
using TgPoster.Exceptions.NotFound;

namespace TgPoster.API.Domain.UseCases.Repost.CreateRepostPromoItem;

internal sealed class CreateRepostPromoItemUseCase(
	ICreateRepostPromoItemStorage storage,
	IAmazonS3 s3,
	S3Options s3Options,
	FileAccessTokenService fileAccess,
	IIdentityProvider identity
) : IRequestHandler<CreateRepostPromoItemCommand, RepostPromoItemDto>
{
	private const int MaxFilesPerItem = 10;
	private const string S3Prefix = "repost-media/";

	public async Task<RepostPromoItemDto> Handle(CreateRepostPromoItemCommand request, CancellationToken ct)
	{
		if (!await storage.SettingsExistsAsync(request.RepostSettingsId, identity.Current.UserId, ct))
		{
			throw new RepostSettingsNotFoundException(request.RepostSettingsId);
		}

		var captions = request.CaptionVariants
			.Select(c => c.Trim())
			.Where(c => !string.IsNullOrWhiteSpace(c))
			.ToArray();

		if (request.Files.Count > MaxFilesPerItem)
		{
			throw new InvalidRepostSettingsException($"В одном креативе можно загрузить не более {MaxFilesPerItem} файлов");
		}

		if (request.Files.Count == 0 && captions.Length == 0)
		{
			throw new InvalidRepostSettingsException("Добавьте хотя бы один файл или вариант текста");
		}

		List<NewPromoFileRecord> fileRecords = [];
		for (var i = 0; i < request.Files.Count; i++)
		{
			var file = request.Files[i];
			var contentType = string.IsNullOrWhiteSpace(file.ContentType)
				? "application/octet-stream"
				: file.ContentType;

			var isVideo = contentType.StartsWith("video/", StringComparison.OrdinalIgnoreCase);
			var isImage = contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
			if (!isVideo && !isImage)
			{
				throw new InvalidRepostSettingsException($"Неподдерживаемый тип файла: {contentType}. Допустимы фото и видео");
			}

			var fileId = Guid.NewGuid();
			var s3Key = $"{S3Prefix}{fileId:D}";
			var fileName = Path.GetFileName(file.FileName);
			if (string.IsNullOrWhiteSpace(fileName))
			{
				fileName = isVideo ? $"{fileId:N}.mp4" : $"{fileId:N}.jpg";
			}

			await using var stream = file.OpenReadStream();
			var putResponse = await s3.PutObjectAsync(new PutObjectRequest
			{
				BucketName = s3Options.BucketName,
				Key = s3Key,
				ContentType = contentType,
				InputStream = stream
			}, ct);

			if (putResponse.HttpStatusCode != HttpStatusCode.OK)
			{
				throw new InvalidRepostSettingsException($"Не удалось загрузить файл {fileName} в S3");
			}

			fileRecords.Add(new NewPromoFileRecord(fileId, isVideo, contentType, fileName, s3Key, i));
		}

		var created = await storage.CreateAsync(request.RepostSettingsId, captions, fileRecords, ct);
		return created with
		{
			Files = created.Files
				.Select(f => f with { AccessToken = fileAccess.Create(f.Id) })
				.ToList()
		};
	}
}
