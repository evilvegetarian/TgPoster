using Shared.Enums;
using Shared.YouTube;

namespace TgPoster.Worker.Domain.UseCases.SenderMessageWorker;

public class MessageDetail
{
	public required string Api { get; set; }
	public required long ChannelId { get; set; }
	public List<MessageDto> MessageDto { get; set; } = [];
	public YouTubeAccountDto? YouTubeAccount { get; set; }
	public ScheduleReactionMode ReactionMode { get; set; } = ScheduleReactionMode.Off;
	public string[] ReactionEmojis { get; set; } = [];
}