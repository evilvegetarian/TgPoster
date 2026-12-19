namespace TgPoster.API.Domain.UseCases.Repost.GetRepostPromoFile;

public sealed record RepostPromoFileMetadata(Guid UserId, string S3Key, string ContentType, string FileName);

public interface IGetRepostPromoFileStorage
{
	/// <summary>
	/// Возвращает метаданные файла креатива пула медиа
	/// </summary>
	/// <param name="fileId"></param>
	/// <param name="ct"></param>
	/// <returns></returns>
	Task<RepostPromoFileMetadata?> GetFileMetadataAsync(Guid fileId, CancellationToken ct);
}
