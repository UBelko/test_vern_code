using DataAccessLayer.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DataAccessLayer.Configurations;

public sealed class WaitlistEntryConfiguration : IEntityTypeConfiguration<WaitlistEntry>
{
    public void Configure(EntityTypeBuilder<WaitlistEntry> builder)
    {
        builder.ToTable("waitlist");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.ClassId).HasColumnName("class_id");
        builder.Property(x => x.UserId).HasColumnName("user_id");
        builder.Property(x => x.Seats).HasColumnName("seats");
        builder.Property(x => x.Status).HasColumnName("status");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.RequestHash).HasColumnName("request_hash");
        builder.Property(x => x.InitialPosition).HasColumnName("initial_position");
        builder.HasOne<Class>().WithMany().HasForeignKey(x => x.ClassId);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
        builder.HasIndex(x => new { x.UserId, x.RequestHash }).IsUnique();
        builder.HasIndex(x => new { x.ClassId, x.UserId }).IsUnique().HasFilter("status = 'waiting'");
        builder.HasIndex(x => new { x.ClassId, x.Id }).HasFilter("status = 'waiting'");
    }
}
