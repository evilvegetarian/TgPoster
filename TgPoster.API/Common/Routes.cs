namespace TgPoster.API.Common;

internal static class Routes
{
	private const string Root = "api";
	private const string Version = "v1";
	private const string Base = Root + "/" + Version;

	internal static class Account
	{
		internal const string Root = Base + "/account";
		internal const string SignOn = Root + "/sign-on";
		internal const string SignIn = Root + "/sign-in";
		internal const string RefreshToken = Root + "/refresh-token";
	}

	internal static class Schedule
	{
		internal const string Root = Base + "/schedule";
		internal const string List = Root;
		internal const string Create = Root;
		internal const string Get = Root + "/{id:guid}";
		internal const string Delete = Root + "/{id:guid}";
		internal const string UpdateStatus = Root + "/{id:guid}/status";
		internal const string Update = Root + "/{id:guid}";
	}

	internal static class Day
	{
		internal const string Root = Base + "/day";
		internal const string List = Root;
		internal const string DayOfWeek = Root + "/day-of-week";
		internal const string UpdateTime = Root + "/time";
		internal const string GetBySchedule = Root;
		internal const string Create = Root;
	}

	internal static class TelegramBot
	{
		internal const string Root = Base + "/telegram-bot";
		internal const string List = Root;
		internal const string Create = Root;
		internal const string Get = Root + "/{id:guid}";
		internal const string Delete = Root + "/{id:guid}";
		internal const string Update = Root + "/{id:guid}";
	}

	internal static class TelegramBotMember
	{
		internal const string Root = Base + "/telegram-bot/{botId:guid}/members";
		internal const string List = Root;
		internal const string Create = Root;
		internal const string Update = Root + "/{id:guid}";
		internal const string Delete = Root + "/{id:guid}";
		internal const string RegenerateInvite = Root + "/{id:guid}/regenerate-invite";
	}

	internal static class Message
	{
		internal const string Root = Base + "/message";
		internal const string List = Root;
		internal const string Create = Root;
		internal const string Delete = Root;
		internal const string ApproveMessages = Root;
		internal const string CreateMessagesFromFiles = Root + "/batch-from-files";
		internal const string Get = Root + "/{id:guid}";
		internal const string Update = Root + "/{id:guid}";
		internal const string DeleteFileMessage = Root + "/{id:guid}/files/{fileId:guid}";
		internal const string LoadFiles = Root + "/{id:guid}/file";
		internal const string SendNow = Root + "/{id:guid}";
		internal const string GenerateAiContent = Root + "/{messageId:guid}/ai-content";
		internal const string PreviewAiContent = Root + "/ai-content";
		internal const string GetTime = Root + "/{scheduleId:guid}/time";
		internal const string UpdateAllTime = Root + "/{scheduleId:guid}/times";
		internal const string Shuffle = Root + "/{scheduleId:guid}/shuffle";
		internal const string RetryCrossPost = Root + "/{id:guid}/cross-posts/{crossPostId:guid}/retry";
		internal const string Retry = Root + "/retry";
		internal const string DeleteFromChannel = Root + "/{id:guid}/channel";
	}

	internal static class File
	{
		internal const string Root = Base + "/file";
		internal const string Get = Root + "/{id:guid}";
		internal const string UploadToS3 = Root + "/{id:guid}/upload-s3";
	}

	internal static class ParseChannel
	{
		internal const string Root = Base + "/parse-channel";
		internal const string Create = Root;
		internal const string List = Root;
		internal const string Update = Root + "/{id:guid}";
		internal const string Delete = Root + "/{id:guid}";
		internal const string Refresh = Root + "/{id:guid}/refresh";
		internal const string Stats = Root + "/stats";
		internal const string Runs = Root + "/runs";
		internal const string Status = Root + "/status";
	}

	internal static class OpenRouterSetting
	{
		internal const string Root = Base + "/open-router-setting";
		internal const string Get = Root + "/{id:guid}";
		internal const string Create = Root;
		internal const string List = Root;
		internal const string Update = Root + "/{id:guid}";
		internal const string Delete = Root + "/{id:guid}";
		internal const string UpdateScheduleId = Root + "/{id:guid}";
		internal const string AddSchedule = Root + "/{id:guid}/schedule/{scheduleId:guid}";
	}

	internal static class PromptSetting
	{
		internal const string Root = Base + "/prompt-setting";
		internal const string Get = Root + "/{id:guid}";
		internal const string Create = Root;
		internal const string List = Root;
		internal const string Update = Root + "/{id:guid}";
		internal const string Delete = Root + "/{id:guid}";
		internal const string Generate = Root + "/generate";
	}

	internal static class YouTubeAccount
	{
		internal const string Root = Base + "/youtube";
		internal const string Create = Root;
		internal const string List = Root;
		internal const string CallBack = Root + "/callback";
		internal const string SendVideo = Root + "/{messageId:guid}";
		internal const string Delete = Root + "/{id:guid}";
	}

	internal static class SocialAccount
	{
		internal const string Root = Base + "/social-accounts";
		internal const string List = Root;
		internal const string Delete = Root + "/{id:guid}";
		internal const string ConnectBluesky = Root + "/bluesky";
	}

	internal static class CrossPostTarget
	{
		internal const string Root = Base + "/schedule/{scheduleId:guid}/cross-post-targets";
		internal const string List = Root;
		internal const string Create = Root;
		internal const string Update = Root + "/{id:guid}";
		internal const string Delete = Root + "/{id:guid}";
		internal const string Preview = Root + "/preview";
	}

	internal static class TelegramSession
	{
		internal const string Root = Base + "/telegram-session";
		internal const string Create = Root;
		internal const string List = Root;
		internal const string Update = Root + "/{id:guid}";
		internal const string Delete = Root + "/{id:guid}";
		internal const string StartAuth = Root + "/{id:guid}/start-auth";
		internal const string VerifyCode = Root + "/{id:guid}/verify-code";
		internal const string SendPassword = Root + "/{id:guid}/send-password";
		internal const string Import = Root + "/import";
		internal const string Profile = Root + "/{id:guid}/profile";
		internal const string ProfileAvatar = Root + "/{id:guid}/profile/avatar";
	}

	internal static class ChannelCleanup
	{
		internal const string Root = Base + "/channel-cleanup";
		internal const string Preview = Root + "/sessions/{sessionId:guid}/preview";
		internal const string Start = Root + "/sessions/{sessionId:guid}";
		internal const string GetJob = Root + "/jobs/{jobId:guid}";
	}

	internal static class Proxy
	{
		internal const string Root = Base + "/proxy";
		internal const string Create = Root;
		internal const string List = Root;
		internal const string Update = Root + "/{id:guid}";
		internal const string Delete = Root + "/{id:guid}";
	}

	internal static class CommentRepost
	{
		internal const string Root = Base + "/comment-repost";
		internal const string Create = Root;
		internal const string List = Root;
		internal const string Get = Root + "/{id:guid}";
		internal const string Update = Root + "/{id:guid}";
		internal const string Delete = Root + "/{id:guid}";
	}

	internal static class Dashboard
	{
		internal const string Root = Base + "/dashboard";
	}

	internal static class Discover
	{
		internal const string Root = Base + "/discover";
		internal const string List = Root;
		internal const string Similar = Root + "/{id:guid}/similar";
		internal const string Categories = Root + "/categories";
		internal const string Languages = Root + "/languages";
		internal const string Sources = Root + "/sources";
		internal const string Status = Root + "/status";
		internal const string Stats = Root + "/stats";
		internal const string ParseHistory = Root + "/parse-history";
		internal const string Settings = Root + "/settings";
		internal const string ClassificationStats = Root + "/classification/stats";
		internal const string ClassificationHistory = Root + "/classification/history";
		internal const string ClassificationStatus = Root + "/classification/status";
		internal const string ClassificationSettings = Root + "/classification/settings";
		internal const string ClassificationBalance = Root + "/classification/balance";
	}

	internal static class Repost
	{
		internal const string Root = Base + "/repost";
		internal const string CreateSettings = Root + "/settings";
		internal const string ListSettings = Root + "/settings";
		internal const string GetSettings = Root + "/settings/{id:guid}";
		internal const string DeleteSettings = Root + "/settings/{id:guid}";
		internal const string UpdateSettings = Root + "/settings/{id:guid}";
		internal const string AddDestination = Root + "/settings/{settingsId:guid}/destinations";

		internal const string AddDestinationsFromDiscover =
			Root + "/settings/{settingsId:guid}/destinations/from-discover";

		internal const string AddDestinationsFromDiscoverFilter =
			Root + "/settings/{settingsId:guid}/destinations/from-discover-filter";

		internal const string GetImportJob = Root + "/import-jobs/{jobId:guid}";
		internal const string DeleteDestination = Root + "/destinations/{id:guid}";
		internal const string ListDestinations = Root + "/settings/{settingsId:guid}/destinations";
		internal const string SetDestinationsActive = Root + "/settings/{settingsId:guid}/destinations/active";
		internal const string DeleteDestinations = Root + "/settings/{settingsId:guid}/destinations/delete";
		internal const string PurgeDestinations = Root + "/settings/{settingsId:guid}/destinations/purge";
		internal const string RestoreDestination = Root + "/settings/{settingsId:guid}/destinations/{id:guid}/restore";
		internal const string UpdateDestination = Root + "/destinations/{id:guid}";
		internal const string RefreshDestination = Root + "/destinations/{id:guid}/refresh";
		internal const string ListLogs = Root + "/logs";
		internal const string LogsSummary = Root + "/logs/summary";
		internal const string CreatePromoItem = Root + "/settings/{settingsId:guid}/promo-items";
		internal const string UpdatePromoItem = Root + "/promo-items/{id:guid}";
		internal const string DeletePromoItem = Root + "/promo-items/{id:guid}";
		internal const string GetPromoFile = Root + "/promo-files/{fileId:guid}";
	}
}