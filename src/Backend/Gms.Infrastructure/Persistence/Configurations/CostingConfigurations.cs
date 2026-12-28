using Gms.Domain.Costings;
using Gms.Domain.Master;
using Gms.Shared.Costings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gms.Infrastructure.Persistence.Configurations;

internal sealed class CostingConfiguration : IEntityTypeConfiguration<Costing>
{
    public void Configure(EntityTypeBuilder<Costing> builder)
    {
        builder.ToTable("costings", t =>
        {
            t.HasCheckConstraint("ck_costings_version", "version >= 1");
            t.HasCheckConstraint("ck_costings_status", "status IN ('Draft','PendingApproval','Rejected','Approved','Cancelled','Discarded')");
            t.HasCheckConstraint("ck_costings_origin", "origin IN ('Manual','Mass','Migration')");
            t.HasCheckConstraint("ck_costings_effective_date", "status NOT IN ('PendingApproval','Approved') OR effective_date IS NOT NULL");
        });
        builder.GuidKey();
        builder.UseXmin();
        builder.Property(x => x.Code).AsCode(80);
        builder.Property(x => x.Status).AsEnum();
        builder.Property(x => x.Origin).AsEnum();
        builder.Property(x => x.Notes).AsOptionalText(CostingLimits.NotesMaxLength);
        builder.Property(x => x.DecisionReason).AsOptionalText(CostingLimits.ReasonMaxLength);

        builder.HasIndex(x => x.Code).IsUnique();
        builder.HasIndex(x => new { x.FgId, x.Version }).IsUnique();

        // Satu versi terbuka per FG (FSD 2.3).
        builder.HasIndex(x => x.FgId, "ux_costings_open_per_fg").IsUnique()
            .HasFilter("status IN ('Draft','PendingApproval','Rejected')");

        // Tarif per tanggal tidak ambigu; sekaligus indeks pencarian versi berlaku.
        builder.HasIndex(x => new { x.FgId, x.EffectiveDate }, "ux_costings_approved_effective").IsUnique()
            .HasFilter("status = 'Approved'");

        builder.HasIndex(x => x.Status);
        builder.HasIndex(x => x.SubmittedBy);

        builder.HasOne<Fg>().WithMany().HasForeignKey(x => x.FgId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CostingGlobalChange>().WithMany().HasForeignKey(x => x.GlobalChangeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.CostingId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CostingLineConfiguration : IEntityTypeConfiguration<CostingLine>
{
    public void Configure(EntityTypeBuilder<CostingLine> builder)
    {
        builder.ToTable("costing_lines", t =>
        {
            t.HasCheckConstraint("ck_costing_lines_rate", "rate_per_second IS NULL OR rate_per_second > 0");
            t.HasCheckConstraint("ck_costing_lines_adjustment", "adjustment_percent >= 0");
        });
        builder.HasKey(x => new { x.CostingId, x.ProcessId });
        builder.Property(x => x.RatePerSecond).HasPrecision(18, 5);
        builder.Property(x => x.AdjustmentPercent).HasPrecision(9, 2);
        builder.HasOne<Process>().WithMany().HasForeignKey(x => x.ProcessId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Cells).WithOne().HasForeignKey(x => new { x.CostingId, x.ProcessId }).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CostingCellConfiguration : IEntityTypeConfiguration<CostingCell>
{
    public void Configure(EntityTypeBuilder<CostingCell> builder)
    {
        builder.ToTable("costing_cells", t =>
        {
            t.HasCheckConstraint("ck_costing_cells_seconds", "standard_seconds IS NULL OR standard_seconds > 0");
            t.HasCheckConstraint("ck_costing_cells_tariff", "tariff IS NULL OR tariff > 0");
        });
        builder.HasKey(x => new { x.CostingId, x.ProcessId, x.SizeId });
        builder.Property(x => x.StandardSeconds).HasPrecision(12, 2);
        builder.Property(x => x.Tariff).HasPrecision(18, 5);
        builder.HasOne<Size>().WithMany().HasForeignKey(x => x.SizeId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CostingGlobalChangeConfiguration : IEntityTypeConfiguration<CostingGlobalChange>
{
    public void Configure(EntityTypeBuilder<CostingGlobalChange> builder)
    {
        builder.ToTable("costing_global_changes", t =>
        {
            t.HasCheckConstraint("ck_costing_global_changes_status", "status IN ('Draft','Applied','Cancelled')");
            t.HasCheckConstraint("ck_costing_global_changes_percent", "percent > -100 AND percent <> 0");
        });
        builder.GuidKey();
        builder.UseXmin();
        builder.Property(x => x.Code).AsCode(30);
        builder.Property(x => x.Status).AsEnum();
        builder.Property(x => x.Percent).HasPrecision(9, 2);
        builder.Property(x => x.Reason).AsText(CostingLimits.ReasonMaxLength);
        builder.Property(x => x.FgKind).AsOptionalText(100);
        builder.HasIndex(x => x.Code).IsUnique();
        builder.HasIndex(x => x.Status);
        builder.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CostingGlobalChangeItemConfiguration : IEntityTypeConfiguration<CostingGlobalChangeItem>
{
    public void Configure(EntityTypeBuilder<CostingGlobalChangeItem> builder)
    {
        builder.ToTable("costing_global_change_items");
        builder.HasKey(x => new { x.GlobalChangeId, x.FgId });
        builder.Property(x => x.SkipReason).AsOptionalText(300);
        builder.HasOne<CostingGlobalChange>().WithMany().HasForeignKey(x => x.GlobalChangeId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Fg>().WithMany().HasForeignKey(x => x.FgId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Costing>().WithMany().HasForeignKey(x => x.SourceCostingId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Costing>().WithMany().HasForeignKey(x => x.ResultCostingId).OnDelete(DeleteBehavior.Restrict);
    }
}
