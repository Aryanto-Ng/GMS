using Gms.Api.Audit;
using Gms.Api.Common;
using Gms.Api.Features.Costings;
using Gms.Domain.Costings;
using Gms.Domain.Master;
using Gms.Infrastructure.Persistence;
using Gms.Shared.Common;
using Gms.Shared.Costings;
using Gms.Shared.Enums;
using Gms.Shared.Master;
using Gms.Shared.Problems;
using Gms.Shared.Security;
using Microsoft.EntityFrameworkCore;

namespace Gms.Api.Features.Master;

/// <summary>
/// Struktur FG: Size Berlaku, Routing, tarif (hanya baca, dari Costing), kesiapan, dan salin dari FG lain (FSD Master Data 4.8 s.d. 4.11).
/// Setiap perubahan "menyentuh" baris FG sehingga dua penyunting bersamaan terdeteksi (xmin) dan seluruh perubahan
/// beserta tarif yang tidak lagi berlaku tercatat di audit log. Riwayat costing tidak pernah diubah dari sini (FSD E2).
/// </summary>
public sealed class FgStructureHandler(MasterContext ctx, FgHandler fgHandler, CostingDrafts drafts)
{
    private GmsDbContext Db => ctx.Db;

    // ===== Size Berlaku =====

    public async Task<FgSizesDto> GetSizesAsync(Guid fgId, CancellationToken ct)
    {
        var rowVersion = await RowVersionAsync(fgId, ct);
        return new FgSizesDto(await SizeIdsAsync(fgId, ct), rowVersion);
    }

    public async Task<FgSizesDto> SaveSizesAsync(Guid fgId, SaveFgSizesRequest request, CancellationToken ct)
    {
        var fg = await LoadTrackedAsync(fgId, request.RowVersion, ct);
        var errors = new ErrorBag();
        var wanted = (request.SizeIds ?? []).Distinct().ToList();

        if (wanted.Count == 0)
        {
            errors.Add("sizeIds", "FG wajib memiliki minimal 1 Size Berlaku.");
        }

        var known = await Db.Sizes.AsNoTracking().Where(z => wanted.Contains(z.Id))
            .Select(z => new { z.Id, z.Code, z.IsActive }).ToListAsync(ct);
        foreach (var unknown in wanted.Except(known.Select(z => z.Id)))
        {
            errors.Add("sizeIds", $"Size {unknown} tidak ditemukan.");
        }

        var current = await Db.FgSizes.Where(s => s.FgId == fgId).ToListAsync(ct);
        var currentIds = current.Select(s => s.SizeId).ToHashSet();
        foreach (var added in known.Where(z => !currentIds.Contains(z.Id) && !z.IsActive))
        {
            errors.Add("sizeIds", $"Size {added.Code} nonaktif dan tidak dapat ditambahkan.");
        }

        errors.ThrowIfAny();

        var toRemove = current.Where(s => !wanted.Contains(s.SizeId)).ToList();
        var removedIds = toRemove.Select(s => s.SizeId).ToList();
        var live = (await LiveTariffsAsync(fgId, ct)).Where(t => removedIds.Contains(t.SizeId)).ToList();
        var removedSizeCodes = await Db.Sizes.AsNoTracking().Where(z => removedIds.Contains(z.Id))
            .ToDictionaryAsync(z => z.Id, z => z.Code, ct);
        var affected = live.Select(t => new { t.ProcessId, t.SizeId, SizeCode = removedSizeCodes[t.SizeId], t.Rate }).ToList();

        if (affected.Count > 0 && !request.ConfirmRemoveTariffs)
        {
            var violations = affected.GroupBy(a => a.SizeCode)
                .Select(g => new RuleViolation(ProblemCodes.FgSizeHasTariffs, $"Size {g.Key}", g.Count(), null,
                    $"{g.Count()} tarif pada size {g.Key} tidak lagi berlaku untuk FG ini."))
                .ToList();
            throw ProblemException.Rule(ProblemCodes.FgSizeHasTariffs,
                "Size yang dihapus sudah memiliki tarif. Konfirmasi untuk menghapus size (riwayat costing tetap tersimpan).", violations);
        }

        var oldCodes = await SizeCodesAsync(currentIds, ct);
        Db.FgSizes.RemoveRange(toRemove);
        foreach (var sizeId in wanted.Where(id => !currentIds.Contains(id)))
        {
            Db.FgSizes.Add(new FgSize { FgId = fgId, SizeId = sizeId });
        }

        Touch(fg);
        var removedTariffs = affected.Select(a => new { size = a.SizeCode, processId = a.ProcessId, rate = a.Rate }).ToList();
        ctx.Audit.Add(AuditEvents.FgSizesChanged, nameof(Fg), fgId.ToString(),
            new { sizes = oldCodes },
            new { sizes = await SizeCodesAsync(wanted.ToHashSet(), ct), removedTariffs });
        await Db.SaveChangesAsync(ct);

        return new FgSizesDto(await SizeIdsAsync(fgId, ct), fg.RowVersion);
    }

    // ===== Routing =====

    public async Task<FgRoutingDto> GetRoutingAsync(Guid fgId, CancellationToken ct)
    {
        var rowVersion = await RowVersionAsync(fgId, ct);
        return new FgRoutingDto(await StepsAsync(fgId, ct), rowVersion);
    }

    public async Task<FgRoutingDto> SaveRoutingAsync(Guid fgId, SaveRoutingRequest request, CancellationToken ct)
    {
        var fg = await LoadTrackedAsync(fgId, request.RowVersion, ct);
        var errors = new ErrorBag();
        var ordered = request.ProcessIds ?? [];

        if (ordered.Count == 0)
        {
            errors.Add("processIds", "Routing minimal 1 langkah.");
        }

        if (ordered.Distinct().Count() != ordered.Count)
        {
            errors.Add("processIds", "Satu proses hanya boleh muncul sekali dalam routing.");
        }

        var processes = await Db.Processes.AsNoTracking().Where(p => ordered.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);
        foreach (var unknown in ordered.Where(id => !processes.ContainsKey(id)).Distinct())
        {
            errors.Add("processIds", $"Proses {unknown} tidak ditemukan.");
        }

        var current = await Db.FgRoutingSteps.Where(s => s.FgId == fgId).ToListAsync(ct);
        var currentProcessIds = current.Select(s => s.ProcessId).ToHashSet();
        foreach (var added in ordered.Where(id => processes.TryGetValue(id, out var p) && !p.IsActive && !currentProcessIds.Contains(id)))
        {
            errors.Add("processIds", $"Proses {processes[added].Code} nonaktif dan tidak dapat ditambahkan.");
        }

        errors.ThrowIfAny();

        var removed = current.Where(s => !ordered.Contains(s.ProcessId)).ToList();
        var removedProcessIds = removed.Select(s => s.ProcessId).ToList();
        var live = (await LiveTariffsAsync(fgId, ct)).Where(t => removedProcessIds.Contains(t.ProcessId)).ToList();
        var removedCodes = await Db.Processes.AsNoTracking().Where(p => removedProcessIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.Code, ct);
        var affected = live.Select(t => new { ProcessCode = removedCodes[t.ProcessId], t.SizeId, t.Rate }).ToList();

        if (affected.Count > 0 && !request.ConfirmRemoveTariffs)
        {
            var violations = affected.GroupBy(a => a.ProcessCode)
                .Select(g => new RuleViolation(ProblemCodes.FgStepHasTariffs, $"Proses {g.Key}", g.Count(), null,
                    $"{g.Count()} tarif pada langkah {g.Key} tidak lagi berlaku untuk FG ini."))
                .ToList();
            throw ProblemException.Rule(ProblemCodes.FgStepHasTariffs,
                "Langkah yang dihapus sudah memiliki tarif. Konfirmasi untuk menghapus langkah (riwayat costing tetap tersimpan).", violations);
        }

        var oldOrder = await StepsAsync(fgId, ct);
        Db.FgRoutingSteps.RemoveRange(removed);

        var byProcess = current.ToDictionary(s => s.ProcessId);
        for (var index = 0; index < ordered.Count; index++)
        {
            var seq = index + 1;
            if (byProcess.TryGetValue(ordered[index], out var step))
            {
                step.Seq = seq;
            }
            else
            {
                Db.FgRoutingSteps.Add(new FgRoutingStep { FgId = fgId, ProcessId = ordered[index], Seq = seq });
            }
        }

        Touch(fg);
        ctx.Audit.Add(AuditEvents.FgRoutingChanged, nameof(Fg), fgId.ToString(),
            new { steps = oldOrder.Select(s => s.ProcessCode).ToList() },
            new
            {
                steps = ordered.Select(id => processes[id].Code).ToList(),
                removedTariffs = affected.Select(a => new { process = a.ProcessCode, a.SizeId, rate = a.Rate }).ToList(),
            });
        await Db.SaveChangesAsync(ct);

        return new FgRoutingDto(await StepsAsync(fgId, ct), fg.RowVersion);
    }

    // ===== Tarif =====

    public async Task<FgTariffGridDto> GetTariffsAsync(Guid fgId, CancellationToken ct) =>
        await BuildGridAsync(fgId, await RowVersionAsync(fgId, ct), ct);

    // ===== Kesiapan =====

    public async Task<FgReadinessDto> GetReadinessAsync(Guid fgId, CancellationToken ct)
    {
        await RowVersionAsync(fgId, ct);
        var version = await EffectiveTariffs.CurrentAsync(Db, fgId, ctx.Today, ct);
        var (ready, items) = await FgReadiness.EvaluateAsync(Db, fgId, version, ct);
        return new FgReadinessDto(ready, items);
    }

    // ===== Salin dari FG lain =====

    public async Task<CopyFgPreviewDto> PreviewCopyAsync(Guid fgId, CopyFgRequest request, CancellationToken ct)
    {
        await RowVersionAsync(fgId, ct);
        if (request.SourceFgId == fgId)
        {
            throw ProblemException.Validation("sourceFgId", "FG sumber harus berbeda dengan FG tujuan.");
        }

        if (!await Db.Fgs.AnyAsync(f => f.Id == request.SourceFgId, ct))
        {
            throw ProblemException.Validation("sourceFgId", "FG sumber tidak ditemukan.");
        }

        var sourceSteps = await StepsAsync(request.SourceFgId, ct);
        if (sourceSteps.Count == 0)
        {
            throw ProblemException.Validation("sourceFgId", "FG sumber belum memiliki routing.");
        }

        var inactive = await Db.Processes.AsNoTracking()
            .Where(p => sourceSteps.Select(s => s.ProcessId).Contains(p.Id) && !p.IsActive)
            .Select(p => p.Code).ToListAsync(ct);
        if (inactive.Count > 0)
        {
            throw ProblemException.Validation("sourceFgId", $"Routing sumber memuat proses nonaktif: {string.Join(", ", inactive)}.");
        }

        var targetSizeIds = (await SizeIdsAsync(fgId, ct)).ToHashSet();
        var source = await drafts.LatestApprovedAsync(request.SourceFgId, ct);
        var sourceCells = source?.Lines.SelectMany(l => l.Cells).ToList() ?? [];
        var skippedIds = sourceCells.Select(c => c.SizeId).Where(id => !targetSizeIds.Contains(id)).Distinct().ToList();
        var skipped = await SizeCodesAsync(skippedIds.ToHashSet(), ct);

        // Tarif hanya dikirim ke pemanggil yang boleh melihatnya.
        var maySee = ctx.User.HasPermission(Permissions.MasterData.Tarif.View) || ctx.User.HasPermission(Permissions.Costing.View);
        var cells = maySee
            ? sourceCells.Where(c => c.Tariff is not null && targetSizeIds.Contains(c.SizeId))
                .Select(c => new TariffCell(c.ProcessId, c.SizeId, c.Tariff)).ToList()
            : [];
        var willOverwrite = await Db.FgRoutingSteps.AnyAsync(s => s.FgId == fgId, ct);
        var costingSkipped = await CostingSkipReasonAsync(fgId, source, targetSizeIds.Count,
            sourceSteps.Any(s => s.ProcessType == ProcessType.Internal), ct);

        return new CopyFgPreviewDto(sourceSteps, cells, skipped, willOverwrite)
        {
            SourceCostingCode = costingSkipped is null ? source!.Code : null,
            CostingSkippedReason = costingSkipped,
        };
    }

    private async Task<string?> CostingSkipReasonAsync(
        Guid fgId, Costing? source, int targetSizes, bool hasInternalStep, CancellationToken ct)
    {
        if (!ctx.User.HasPermission(Permissions.Costing.Create))
        {
            return "Anda tidak memiliki izin membuat costing.";
        }

        if (source is null)
        {
            return "FG sumber belum punya costing yang disetujui.";
        }

        if (source.Lines.All(l => l.Cells.All(c => c.StandardSeconds is null)))
        {
            return "Costing FG sumber tidak memiliki waktu standar (hasil migrasi).";
        }

        if (targetSizes == 0 || !hasInternalStep)
        {
            return "FG tujuan belum memiliki Size Berlaku atau tidak ada langkah Internal.";
        }

        if (!await Db.Fgs.AnyAsync(f => f.Id == fgId && f.IsActive, ct))
        {
            return "FG tujuan nonaktif.";
        }

        return await drafts.OpenCodeAsync(fgId, ct) is { } open ? $"FG tujuan sudah memiliki versi terbuka ({open})." : null;
    }

    public async Task<FgDto> CopyFromAsync(Guid fgId, CopyFgRequest request, CancellationToken ct)
    {
        await using var tx = await Db.Database.BeginTransactionAsync(ct);
        await RowLocks.LockFgsAsync(Db, [fgId], ct);

        var preview = await PreviewCopyAsync(fgId, request, ct);
        if (preview.WillOverwriteExisting && !request.ConfirmOverwrite)
        {
            throw ProblemException.Rule(ProblemCodes.FgCopyNeedsConfirm,
                "FG tujuan sudah memiliki routing. Konfirmasi untuk menimpanya.");
        }

        var fg = await Db.Fgs.SingleAsync(f => f.Id == fgId, ct);
        var oldSteps = await StepsAsync(fgId, ct);

        // Hapus lebih dulu (di luar change tracker) agar tidak bentrok dengan kunci unik (fg_id, process_id).
        await Db.FgRoutingSteps.Where(s => s.FgId == fgId).ExecuteDeleteAsync(ct);

        foreach (var step in preview.Steps)
        {
            Db.FgRoutingSteps.Add(new FgRoutingStep { FgId = fgId, ProcessId = step.ProcessId, Seq = step.Seq });
        }

        Touch(fg);
        ctx.Audit.Add(AuditEvents.FgCopied, nameof(Fg), fgId.ToString(),
            new { steps = oldSteps.Select(s => s.ProcessCode).ToList() },
            new
            {
                sourceFgId = request.SourceFgId, steps = preview.Steps.Select(s => s.ProcessCode).ToList(),
                sourceCosting = preview.SourceCostingCode, skippedSizes = preview.SkippedSizeCodes,
            });
        await Db.SaveChangesAsync(ct);

        if (preview.SourceCostingCode is not null)
        {
            var source = await drafts.LatestApprovedAsync(request.SourceFgId, ct);
            var structure = await CostingStructure.LoadAsync(Db, fgId, ct);
            var draft = await drafts.AddAsync(fg, structure, source!.Lines, CostingOrigin.Manual, ct);
            ctx.Audit.Add(AuditEvents.CostingCreated, "Costing", draft.Id.ToString(), null, new { draft.Code, source = source.Code });
            await Db.SaveChangesAsync(ct);
        }

        await tx.CommitAsync(ct);
        return await fgHandler.GetAsync(fgId, ct);
    }

    // ===== Util =====

    private async Task<Fg> LoadTrackedAsync(Guid fgId, uint rowVersion, CancellationToken ct)
    {
        var fg = await Db.Fgs.SingleOrDefaultAsync(f => f.Id == fgId, ct) ?? throw ProblemException.NotFound("FG");
        Db.Entry(fg).Property(f => f.RowVersion).OriginalValue = rowVersion;
        return fg;
    }

    private void Touch(Fg fg)
    {
        fg.UpdatedAt = ctx.Time.GetUtcNow();
        fg.UpdatedBy = ctx.User.Id;
    }

    private async Task<uint> RowVersionAsync(Guid fgId, CancellationToken ct) =>
        await Db.Fgs.AsNoTracking().Where(f => f.Id == fgId).Select(f => (uint?)f.RowVersion).SingleOrDefaultAsync(ct)
        ?? throw ProblemException.NotFound("FG");

    private async Task<List<Guid>> SizeIdsAsync(Guid fgId, CancellationToken ct) =>
        await Db.FgSizes.AsNoTracking().Where(s => s.FgId == fgId)
            .Join(Db.Sizes, s => s.SizeId, z => z.Id, (s, z) => new { s.SizeId, z.SortOrder, z.Code })
            .OrderBy(z => z.SortOrder).ThenBy(z => z.Code)
            .Select(z => z.SizeId).ToListAsync(ct);

    private async Task<List<string>> SizeCodesAsync(HashSet<Guid> ids, CancellationToken ct) =>
        await Db.Sizes.AsNoTracking().Where(z => ids.Contains(z.Id)).OrderBy(z => z.SortOrder).Select(z => z.Code).ToListAsync(ct);

    private async Task<List<RoutingStepDto>> StepsAsync(Guid fgId, CancellationToken ct) =>
        // Urutkan SEBELUM proyeksi ke DTO: EF tidak dapat menerjemahkan OrderBy pada properti hasil konstruktor.
        await Db.FgRoutingSteps.AsNoTracking().Where(s => s.FgId == fgId)
            .Join(Db.Processes, s => s.ProcessId, p => p.Id, (s, p) => new { s.Seq, p.Id, p.Code, p.Name, p.Type })
            .OrderBy(x => x.Seq)
            .Select(x => new RoutingStepDto(x.Seq, x.Id, x.Code, x.Name, x.Type))
            .ToListAsync(ct);

    private async Task<FgTariffGridDto> BuildGridAsync(Guid fgId, uint rowVersion, CancellationToken ct)
    {
        var steps = await StepsAsync(fgId, ct);
        var sizes = await Db.FgSizes.AsNoTracking().Where(s => s.FgId == fgId)
            .Join(Db.Sizes, s => s.SizeId, z => z.Id, (s, z) => new { z.Id, z.Code, z.Name, z.SortOrder })
            .OrderBy(z => z.SortOrder).ThenBy(z => z.Code)
            .Select(z => new SizeRef(z.Id, z.Code, z.Name, z.SortOrder))
            .ToListAsync(ct);
        var today = ctx.Today;
        var current = await EffectiveTariffs.CurrentAsync(Db, fgId, today, ct);
        var scheduled = await EffectiveTariffs.ScheduledAsync(Db, fgId, today, ct);
        var rates = await EffectiveTariffs.TariffsAsync(Db, current?.Id, ct);

        var internalSteps = steps.Where(s => s.ProcessType == ProcessType.Internal).ToList();
        var cells = internalSteps
            .SelectMany(step => sizes.Select(size =>
                new TariffCell(step.ProcessId, size.Id, rates.TryGetValue((step.ProcessId, size.Id), out var r) ? r : null)))
            .ToList();

        return new FgTariffGridDto(internalSteps, steps.Where(s => s.ProcessType == ProcessType.Vendor).ToList(), sizes, cells, rowVersion)
        {
            EffectiveCostingCode = current?.Code,
            EffectiveDate = current?.EffectiveDate,
            ScheduledCostingCode = scheduled?.Code,
            ScheduledDate = scheduled?.EffectiveDate,
        };
    }

    /// <summary>Tarif versi berlaku dan terjadwal: yang akan hilang dari FG bila langkah atau size dihapus.</summary>
    private async Task<List<(Guid ProcessId, Guid SizeId, decimal Rate)>> LiveTariffsAsync(Guid fgId, CancellationToken ct)
    {
        var today = ctx.Today;
        var current = await EffectiveTariffs.CurrentAsync(Db, fgId, today, ct);
        var scheduled = await EffectiveTariffs.ScheduledAsync(Db, fgId, today, ct);
        var tariffs = await EffectiveTariffs.TariffsAsync(Db, scheduled?.Id, ct);
        foreach (var (key, rate) in await EffectiveTariffs.TariffsAsync(Db, current?.Id, ct))
        {
            tariffs[key] = rate;
        }

        var steps = (await Db.FgRoutingSteps.AsNoTracking().Where(s => s.FgId == fgId).Select(s => s.ProcessId).ToListAsync(ct)).ToHashSet();
        var sizes = (await SizeIdsAsync(fgId, ct)).ToHashSet();
        return tariffs.Where(t => steps.Contains(t.Key.ProcessId) && sizes.Contains(t.Key.SizeId))
            .Select(t => (t.Key.ProcessId, t.Key.SizeId, t.Value)).ToList();
    }
}
