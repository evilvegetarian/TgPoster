using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TgPoster.Storage.Data.Entities;

namespace TgPoster.Storage.Data.Configurations;

internal sealed class TelegramBotInboxSettingsConfiguration : BaseEntityConfiguration<TelegramBotInboxSettings>
{
	public override void Configure(EntityTypeBuilder<TelegramBotInboxSettings> builder)
	{
		base.Configure(builder);

		builder.HasIndex(x => x.TelegramBotId)
			.IsUnique();

		builder.HasOne(x => x.TelegramBot)
			.WithOne(x => x.InboxSettings)
			.HasForeignKey<TelegramBotInboxSettings>(x => x.TelegramBotId)
			.OnDelete(DeleteBehavior.Cascade);

		builder.HasOne(x => x.ActiveSchedule)
			.WithMany()
			.HasForeignKey(x => x.ActiveScheduleId)
			.OnDelete(DeleteBehavior.SetNull);

		builder.HasOne(x => x.ActiveRepostSettings)
			.WithMany()
			.HasForeignKey(x => x.ActiveRepostSettingsId)
			.OnDelete(DeleteBehavior.SetNull);
	}
}
