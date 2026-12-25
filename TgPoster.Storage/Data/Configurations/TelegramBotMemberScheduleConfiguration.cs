using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TgPoster.Storage.Data.Entities;

namespace TgPoster.Storage.Data.Configurations;

internal sealed class TelegramBotMemberScheduleConfiguration : BaseEntityConfiguration<TelegramBotMemberSchedule>
{
	public override void Configure(EntityTypeBuilder<TelegramBotMemberSchedule> builder)
	{
		base.Configure(builder);

		builder.Property(x => x.TelegramBotMemberId)
			.IsRequired();

		builder.Property(x => x.ScheduleId)
			.IsRequired();

		builder.HasIndex(x => new { x.TelegramBotMemberId, x.ScheduleId })
			.IsUnique()
			.HasFilter("\"Deleted\" IS NULL");

		builder.HasOne(x => x.TelegramBotMember)
			.WithMany(x => x.Schedules)
			.HasForeignKey(x => x.TelegramBotMemberId)
			.OnDelete(DeleteBehavior.Cascade);

		builder.HasOne(x => x.Schedule)
			.WithMany()
			.HasForeignKey(x => x.ScheduleId)
			.OnDelete(DeleteBehavior.Cascade);
	}
}
