using Notrelix.Infrastructure.Data.Messaging;

namespace Notrelix.Infrastructure.Data.Configurations.Messaging;

public sealed class MessagingStreamSequenceConfiguration : IEntityTypeConfiguration<MessagingStreamSequence>
{
    public void Configure(EntityTypeBuilder<MessagingStreamSequence> builder)
    {
        builder.ToTable("stream_sequences", DbSchemas.Messaging);
        builder.HasKey(x => x.StreamKey);
        builder.Property(x => x.StreamKey).HasMaxLength(320).ValueGeneratedNever();
        builder.Property(x => x.AccountId).IsRequired();
        builder.Property(x => x.WorkspaceId).IsRequired();
        builder.Property(x => x.LastVersion).IsRequired();
        builder.Property(x => x.UpdatedAt).IsRequired();
    }
}

public sealed class MessagingStreamCursorConfiguration : IEntityTypeConfiguration<MessagingStreamCursor>
{
    public void Configure(EntityTypeBuilder<MessagingStreamCursor> builder)
    {
        builder.ToTable("consumer_stream_cursors", DbSchemas.Messaging);
        builder.HasKey(x => new { x.ConsumerName, x.StreamKey });
        builder.Property(x => x.ConsumerName).HasMaxLength(240).ValueGeneratedNever();
        builder.Property(x => x.StreamKey).HasMaxLength(320).ValueGeneratedNever();
        builder.Property(x => x.LastVersion).IsRequired();
        builder.Property(x => x.UpdatedAt).IsRequired();
    }
}

public sealed class MessagingParkedEventConfiguration : IEntityTypeConfiguration<MessagingParkedEvent>
{
    public void Configure(EntityTypeBuilder<MessagingParkedEvent> builder)
    {
        builder.ToTable("parked_events", DbSchemas.Messaging);
        builder.HasKey(x => new { x.ConsumerName, x.StreamKey, x.StreamVersion });
        builder.Property(x => x.ConsumerName).HasMaxLength(240).ValueGeneratedNever();
        builder.Property(x => x.StreamKey).HasMaxLength(320).ValueGeneratedNever();
        builder.Property(x => x.StreamVersion).ValueGeneratedNever();
        builder.Property(x => x.EventId).IsRequired();
        builder.Property(x => x.MessageName).IsRequired().HasMaxLength(240);
        builder.Property(x => x.SchemaVersion).IsRequired();
        builder.Property(x => x.PayloadJson).HasColumnType("jsonb").HasConversion<string>().IsRequired();
        builder.Property(x => x.Status).IsRequired().HasMaxLength(40).HasDefaultValue(MessagingParkedEvent.StatusParked);
        builder.Property(x => x.DeadLetterReason).HasMaxLength(120);
        builder.Property(x => x.ParkedAt).IsRequired();
        builder.HasIndex(x => x.ParkedAt).HasFilter("\"status\" = 'Parked'");
    }
}
