using Notrelix.Infrastructure.Data.Analytics;

namespace Notrelix.Infrastructure.Data.Configurations.Analytics;

public sealed class ProjectionCheckConfiguration : IEntityTypeConfiguration<ProjectionCheck>
{
    public void Configure(EntityTypeBuilder<ProjectionCheck> builder)
    {
        builder.ToTable("projection_checks", DbSchemas.Analytics);

        builder.HasKey(x => x.ProjectionName);
        builder.Property(x => x.ProjectionName).HasMaxLength(80);
    }
}
