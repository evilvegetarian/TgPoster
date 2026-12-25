using Amazon.S3;
using Hangfire;
using Hangfire.Dashboard;
using Hangfire.MemoryStorage;
using MassTransit;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Shared;
using Shared.Services;
using TgPoster.Worker.Domain.ConfigModels;
using TgPoster.Worker.Domain.Services.ScheduleAlerts;
using TgPoster.Worker.Domain.UseCases;
using TgPoster.Worker.Domain.UseCases.BotInbox;
using TgPoster.Worker.Domain.UseCases.BotInbox.Modules;
using TgPoster.Worker.Domain.UseCases.BotInbox.Ui;
using TgPoster.Worker.Domain.UseCases.ClassifyChannel;
using TgPoster.Worker.Domain.UseCases.ClassifierBalanceCheck;
using TgPoster.Worker.Domain.UseCases.CleanupChannels;
using TgPoster.Worker.Domain.UseCases.CleanupS3Files;
using TgPoster.Worker.Domain.UseCases.CommentRepostMonitor;
using TgPoster.Worker.Domain.UseCases.CrossPosting;
using TgPoster.Worker.Domain.UseCases.CrossPosting.Media;
using TgPoster.Worker.Domain.UseCases.CrossPosting.Publishing;
using TgPoster.Worker.Domain.UseCases.CrossPosting.Publishing.Bluesky;
using TgPoster.Worker.Domain.UseCases.DiscoverChannelLinks;
using TgPoster.Worker.Domain.UseCases.GenerateMessageAiContentConsumer;
using TgPoster.Worker.Domain.UseCases.ImportRepostDestinations;
using TgPoster.Worker.Domain.UseCases.ParseChannel;
using TgPoster.Worker.Domain.UseCases.ParseChannelConsumer;
using TgPoster.Worker.Domain.UseCases.ParseChannelWorker;
using TgPoster.Worker.Domain.UseCases.ProcessMessageConsumer;
using TgPoster.Worker.Domain.UseCases.RepostMessageConsumer;
using TgPoster.Worker.Domain.UseCases.RepostPool;
using TgPoster.Worker.Domain.UseCases.ScheduleQueueCheck;
using TgPoster.Worker.Domain.UseCases.SendCommentConsumer;
using TgPoster.Worker.Domain.UseCases.SenderMessageWorker;
using TgPoster.Worker.Domain.UseCases.UpdateChannelStats;
using TgPoster.Worker.Domain.UseCases.WorkerJobStatus;

namespace TgPoster.Worker.Domain;

public static class DependencyInjection
{
	public static IServiceCollection AddDomain(this IServiceCollection services, IConfiguration configuration)
	{
		var telegramOptions = configuration.GetSection(nameof(TelegramOptions)).Get<TelegramOptions>()!;
		services.AddSingleton(telegramOptions);

		var repostImportOptions = configuration.GetSection(nameof(RepostImportOptions)).Get<RepostImportOptions>()
		                          ?? new RepostImportOptions();
		services.AddSingleton(repostImportOptions);

		var channelCleanupOptions = configuration.GetSection(nameof(ChannelCleanupOptions)).Get<ChannelCleanupOptions>()
		                            ?? new ChannelCleanupOptions();
		services.AddSingleton(channelCleanupOptions);

		var s3Options = configuration.GetSection(nameof(S3Options)).Get<S3Options>()!;
		services.AddSingleton(s3Options);
		services.AddSingleton<IAmazonS3>(_ =>
			new AmazonS3Client(s3Options.AccessKey, s3Options.SecretKey, new AmazonS3Config
			{
				ServiceURL = s3Options.ServiceUrl,
				ForcePathStyle = true
			}));

		services.AddMassTransient(configuration);

		services.AddHangfire(cfg =>
		{
			cfg.SetDataCompatibilityLevel(CompatibilityLevel.Version_170)
				.UseSimpleAssemblyNameTypeSerializer()
				.UseRecommendedSerializerSettings()
				.UseMemoryStorage();
		});
		services.AddHangfireServer();
		services.AddShared();
		services.AddScoped<ITelegramFileDownloader, TelegramFileDownloader>();
		services.AddScoped<ICrossPostMediaLoader, CrossPostMediaLoader>();
		services.TryAddSingleton(TimeProvider.System);
		services.AddScoped<ICrossPostPublisher, CrossPostPublisher>();
		services.AddMemoryCache();
		services.AddSingleton<BlueskySessionCache>();
		services.AddScoped<ISocialPublisher, BlueskyPublisher>();
		services.AddScoped<CrossPostWorker>();
		services.AddScoped<RepostPoolWorker>();
		services.AddScoped<SenderMessageWorker>();
		services.AddScoped<ParseChannelWorker>();
		services.AddScoped<ParseChannelUseCase>();
		services.AddScoped<CommentRepostMonitorWorker>();
		services.AddScoped<TelegramExecuteServices>();
		services.AddScoped<IScheduleAlertService, ScheduleAlertService>();
		services.AddScoped<ScheduleQueueCheckWorker>();
		services.AddScoped<DiscoverChannelLinksWorker>();
		services.AddScoped<ClassifyChannelWorker>();
		services.AddScoped<ClassifierBalanceCheckWorker>();
		services.AddScoped<UpdateChannelStatsWorker>();
		services.AddScoped<CleanupS3FilesWorker>();
		services.AddScoped<ResumeRepostImportJobsWorker>();
		services.AddScoped<ResumeChannelCleanupJobsWorker>();
		services.AddScoped<HangfireNextRunProvider>();
		services.AddSingleton<PendingBotPostStore>();
		services.AddSingleton<BotConversationStateStore>();
		services.AddSingleton<BotFeedMessageStore>();
		services.AddSingleton<BotMediaGroupBuffer>();
		services.AddScoped<BotUiClient>();
		services.AddScoped<HomeBotModule>();
		services.AddScoped<InboxBotModule>();
		services.AddScoped<PostActionsBotModule>();
		services.AddScoped<ChannelBotModule>();
		services.AddScoped<ScheduleGridBotModule>();
		services.AddScoped<ScheduleQueueBotModule>();
		services.AddScoped<ScheduleSignatureBotModule>();
		services.AddScoped<ScheduleReactionsBotModule>();
		services.AddScoped<QueuePostsBotModule>();
		services.AddScoped<RepostPoolBotModule>();
		services.AddScoped<BotMembersModule>();
		services.AddScoped<IBotCallbackModule>(sp => sp.GetRequiredService<HomeBotModule>());
		services.AddScoped<IBotCallbackModule>(sp => sp.GetRequiredService<InboxBotModule>());
		services.AddScoped<IBotCallbackModule>(sp => sp.GetRequiredService<PostActionsBotModule>());
		services.AddScoped<IBotCallbackModule>(sp => sp.GetRequiredService<ChannelBotModule>());
		services.AddScoped<IBotCallbackModule>(sp => sp.GetRequiredService<ScheduleGridBotModule>());
		services.AddScoped<IBotCallbackModule>(sp => sp.GetRequiredService<ScheduleQueueBotModule>());
		services.AddScoped<IBotCallbackModule>(sp => sp.GetRequiredService<ScheduleSignatureBotModule>());
		services.AddScoped<IBotCallbackModule>(sp => sp.GetRequiredService<ScheduleReactionsBotModule>());
		services.AddScoped<IBotCallbackModule>(sp => sp.GetRequiredService<QueuePostsBotModule>());
		services.AddScoped<IBotCallbackModule>(sp => sp.GetRequiredService<RepostPoolBotModule>());
		services.AddScoped<IBotCallbackModule>(sp => sp.GetRequiredService<BotMembersModule>());
		services.AddScoped<IBotInputHandler, DayTimesInputHandler>();
		services.AddScoped<IBotInputHandler, JitterInputHandler>();
		services.AddScoped<IBotInputHandler, TimeZoneInputHandler>();
		services.AddScoped<IBotInputHandler>(sp => sp.GetRequiredService<ScheduleSignatureBotModule>());
		services.AddScoped<IBotInputHandler>(sp => sp.GetRequiredService<RepostPoolBotModule>());
		services.AddScoped<IBotInputHandler, PostTextInputHandler>();
		services.AddScoped<IBotInputHandler, PostTimeInputHandler>();
		services.AddScoped<IBotInputHandler, MemberInviteNameInputHandler>();
		services.AddScoped<IBotInputHandler, MemberTelegramIdInputHandler>();
		services.AddScoped<IBotInputHandler, MemberRenameInputHandler>();
		services.AddScoped<IBotMediaInputHandler, PostMediaInputHandler>();
		services.AddScoped<IBotMediaInputHandler>(sp => sp.GetRequiredService<RepostPoolBotModule>());
		services.AddScoped<BotInboxUpdateHandler>();
		services.AddHostedService<TelegramBotPollingService>();

		return services;
	}


	private static void AddMassTransient(this IServiceCollection services, IConfiguration configuration)
	{
		services.AddMassTransit(x =>
		{
			x.AddConsumer<ParseChannelConsumer>(opt =>
			{
				opt.ConcurrentMessageLimit = 1;
			});
			x.AddConsumer<ProcessMessageConsumer>(opt =>
			{
				opt.ConcurrentMessageLimit = 1;
			});
			x.AddConsumer<RepostMessageConsumer>(opt =>
			{
				opt.ConcurrentMessageLimit = 1;
			});
			x.AddConsumer<SendCommentConsumer>(opt =>
			{
				opt.ConcurrentMessageLimit = 1;
			});
			x.AddConsumer<ImportRepostDestinationsConsumer>(opt =>
			{
				opt.ConcurrentMessageLimit = 1;
			});
			x.AddConsumer<CleanupChannelsConsumer>(opt =>
			{
				opt.ConcurrentMessageLimit = 1;
			});
			x.AddConsumer<GenerateMessageAiContentConsumer>(opt =>
			{
				opt.ConcurrentMessageLimit = 2;
			});
			x.UsingPostgres((context, cfg) =>
			{
				cfg.ConfigureEndpoints(context);
			});
			var dataBase = configuration.GetSection(nameof(DataBase)).Get<DataBase>()!;
			x.ConfigureMassTransient(dataBase.ConnectionString);
			x.AddPostgresMigrationHostedService();
		});
	}

	public static void AddHangfire(this WebApplication app)
	{
		app.UseHangfireDashboard("/hangfire", new DashboardOptions
		{
			Authorization = [new AllowAllAuthorizationFilter()]
		});

		using var scope = app.Services.CreateScope();

		// Hangfire хранит задачи в памяти и не переживает рестарт: отложенные SendMessageAsync пропадают,
		// а их посты навсегда остаются InHandle. Разбираем такие посты до запуска джобов
		var senderMessageWorker = scope.ServiceProvider.GetRequiredService<SenderMessageWorker>();
		senderMessageWorker.RecoverAfterRestartAsync(CancellationToken.None)
			.GetAwaiter().GetResult();

		// Источник, на котором парсинг оборвался падением воркера, остаётся InHandle, а его суточный запуск пропускает
		scope.ServiceProvider.GetRequiredService<ParseChannelWorker>().RecoverAfterRestartAsync()
			.GetAwaiter().GetResult();

		var recurringJobManager = scope.ServiceProvider.GetRequiredService<IRecurringJobManager>();

		recurringJobManager.AddOrUpdate<SenderMessageWorker>(
			"process-sender-message-job",
			worker => worker.ProcessMessagesAsync(),
			Cron.Minutely());

		recurringJobManager.AddOrUpdate<ParseChannelWorker>(
			WorkerJobNames.ParseChannels,
			worker => worker.ProcessMessagesAsync(),
			Cron.Daily());

		recurringJobManager.AddOrUpdate<CommentRepostMonitorWorker>(
			"comment-repost-monitor-job",
			worker => worker.CheckForNewPostsAsync(),
			Cron.Minutely());

		recurringJobManager.AddOrUpdate<ScheduleQueueCheckWorker>(
			"schedule-queue-check-job",
			worker => worker.CheckAsync(),
			Cron.Hourly());

		// Тикает каждую минуту: включён ли поиск каналов и пора ли запускаться, решают настройки в БД
		recurringJobManager.AddOrUpdate<DiscoverChannelLinksWorker>(
			WorkerJobNames.DiscoverChannelLinks,
			worker => worker.ProcessChannelsAsync(),
			Cron.Minutely());

		// Тикает каждую минуту: включён ли классификатор и пора ли запускаться, решают настройки в БД
		recurringJobManager.AddOrUpdate<ClassifyChannelWorker>(
			WorkerJobNames.ClassifyChannels,
			worker => worker.ClassifyChannelsAsync(),
			Cron.Minutely());

		// Раз в день проверяет лимит ключа OpenRouter классификатора и при проблемах шлёт оповещение в бота
		recurringJobManager.AddOrUpdate<ClassifierBalanceCheckWorker>(
			"classifier-balance-check-job",
			worker => worker.CheckAndNotifyAsync(),
			Cron.Daily(9));

		// На старте обновляем снимок для интерфейса, не спамя оповещениями при каждом рестарте
		scope.ServiceProvider.GetRequiredService<IBackgroundJobClient>()
			.Enqueue<ClassifierBalanceCheckWorker>(worker => worker.RefreshSnapshotAsync());

		recurringJobManager.AddOrUpdate<UpdateChannelStatsWorker>(
			"update-channel-stats-job",
			worker => worker.UpdateStatsAsync(),
			Cron.Hourly());

		recurringJobManager.AddOrUpdate<CleanupS3FilesWorker>(
			WorkerJobNames.CleanupS3Files,
			worker => worker.CleanupAsync(),
			Cron.Weekly());

		recurringJobManager.AddOrUpdate<ResumeRepostImportJobsWorker>(
			"resume-repost-import-job",
			worker => worker.ResumeAsync(),
			Cron.Minutely());

		recurringJobManager.AddOrUpdate<ResumeChannelCleanupJobsWorker>(
			"resume-channel-cleanup-job",
			worker => worker.ResumeAsync(),
			Cron.Minutely());

		recurringJobManager.AddOrUpdate<CrossPostWorker>(
			"cross-post-job",
			worker => worker.ProcessAsync(),
			Cron.Minutely());

		recurringJobManager.AddOrUpdate<RepostPoolWorker>(
			"repost-pool-job",
			worker => worker.ProcessAsync(),
			Cron.Minutely());

		var statusStorage = scope.ServiceProvider.GetRequiredService<IWorkerJobStatusStorage>();
		var nextRunProvider = scope.ServiceProvider.GetRequiredService<HangfireNextRunProvider>();
		statusStorage.EnsureRegisteredAsync(WorkerJobNames.DiscoverChannelLinks, null, CancellationToken.None)
			.GetAwaiter().GetResult();
		statusStorage.EnsureRegisteredAsync(WorkerJobNames.ClassifyChannels, null, CancellationToken.None)
			.GetAwaiter().GetResult();
		statusStorage.EnsureRegisteredAsync(
				WorkerJobNames.ParseChannels,
				nextRunProvider.GetNextRunAt(WorkerJobNames.ParseChannels),
				CancellationToken.None)
			.GetAwaiter().GetResult();

		var classifyStorage = scope.ServiceProvider.GetRequiredService<IClassifyChannelStorage>();
		var openRouterOptions = scope.ServiceProvider.GetRequiredService<OpenRouterOptions>();
		classifyStorage.EnsureSettingsAsync(
				ClassifyChannelWorker.CreateDefaultSettings(openRouterOptions),
				CancellationToken.None)
			.GetAwaiter().GetResult();

		scope.ServiceProvider.GetRequiredService<IDiscoverChannelLinksStorage>()
			.EnsureSettingsAsync(DiscoverChannelLinksWorker.CreateDefaultSettings(), CancellationToken.None)
			.GetAwaiter().GetResult();
	}

	private class AllowAllAuthorizationFilter : IDashboardAuthorizationFilter
	{
		public bool Authorize(DashboardContext context) => true;
	}
}