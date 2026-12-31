using Notrelix.Domain.Operators;

namespace Notrelix.Infrastructure.Data.Configurations.Operators;

public class OperatorOperationConfiguration : IEntityTypeConfiguration<OperatorOperation>
{
    public void Configure(EntityTypeBuilder<OperatorOperation> builder)
    {
        builder.ToTable("operator_operations", DbSchemas.Operators);

        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();

        builder.Property(x => x.OperatorId).HasColumnName("operator_id").IsRequired();
        builder.Property(x => x.Action).HasColumnName("action").IsRequired().HasMaxLength(64);
        builder.Property(x => x.Request).HasColumnName("request").IsRequired().HasMaxLength(2000);
        builder.Property(x => x.ResultJson).HasColumnName("result_json").HasColumnType("jsonb");
        builder.Property(x => x.RequestedAt).HasColumnName("requested_at").IsRequired();
    }
}
