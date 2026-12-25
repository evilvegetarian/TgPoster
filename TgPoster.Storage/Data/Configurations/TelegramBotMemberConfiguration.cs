using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TgPoster.Storage.Data.Entities;

namespace TgPoster.Storage.Data.Configurations;

internal sealed class TelegramBotMemberConfiguration : BaseEntityConfiguration<TelegramBotMember>
{
	public override void Configure(EntityTypeBuilder<TelegramBotMember> builder)
	{
		base.Configure(builder);

		builder.Property(x => x.TelegramBotId)
			.IsRequired();

		builder.Property(x => x.DisplayName)
			.HasMaxLength(100)
			.IsRequired();

		builder.Property(x => x.TelegramUsername)
			.HasMaxLength(100);

		builder.Property(x => x.TelegramFirstName)
			.HasMaxLength(200);

		builder.Property(x => x.InviteToken)
			.HasMaxLength(64);

		builder.Property(x => x.RepostPoolAccess)
			.HasConversion<string>()
			.HasMaxLength(50)
			.IsRequired();

		builder.HasIndex(x => new { x.TelegramBotId, x.ChatId })
			.IsUnique()
			.HasFilter("\"Deleted\" IS NULL AND \"ChatId\" IS NOT NULL");

		builder.HasIndex(x => x.InviteToken)
			.IsUnique()
			.HasFilter("\"Deleted\" IS NULL AND \"InviteToken\" IS NOT NULL");

		builder.HasOne(x => x.TelegramBot)
			.WithMany(x => x.Members)
			.HasForeignKey(x => x.TelegramBotId)
			.OnDelete(DeleteBehavior.Cascade);
	}
}
