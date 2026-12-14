using DataAccessLayer.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DataAccessLayer.Configurations;

public class PassConfiguration : IEntityTypeConfiguration<Pass>
{
    public void Configure(EntityTypeBuilder<Pass> builder)
    {
        // решение: абонементы меняют и вне API. База запрещает отрицательный баланс и второй абонемент владельца.
        builder.ToTable("passes", table => table.HasCheckConstraint("CK_passes_remaining_visits", "remaining_visits >= 0"));

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id).HasColumnName("id");
        builder.Property(x => x.UserId).HasColumnName("user_id");
        builder.Property(x => x.RemainingVisits).HasColumnName("remaining_visits");
        builder.Property(x => x.ValidUntil).HasColumnName("valid_until").HasColumnType("date");

        builder
            .HasOne<User>()
            .WithOne()
            .HasForeignKey<Pass>(x => x.UserId);
    }
}
