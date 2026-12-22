namespace TgPoster.Worker.Domain.UseCases.ParseChannel;

public class MessageDto
{
	public string? Text { get; set; }
	public string? TranslationLanguage { get; init; }
	public string? TranslationSeparator { get; init; }
	public Guid ScheduleId { get; set; }
	public Guid? ChannelParsingSettingId { get; set; }
	public int? SourceMessageId { get; set; }
	public bool IsNeedVerified { get; set; }
	public DateTimeOffset TimePosting { get; set; }
	public List<MediaDto> Media { get; set; } = [];
}