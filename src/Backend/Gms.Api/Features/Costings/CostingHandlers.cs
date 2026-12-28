using Gms.Api.Audit;
using Gms.Api.Common;
using Gms.Api.Features.Notifications;
using Gms.Api.Security;
using Gms.Domain.Costings;
using Gms.Domain.Master;
using Gms.Infrastructure.Persistence;
using Gms.Shared.Common;
using Gms.Shared.Costings;
using Gms.Shared.Problems;
using Microsoft.EntityFrameworkCore;

namespace Gms.Api.Features.Costings;

/// <summary>Membuat dan menyimpan Draft (FSD Costing 4.1). Tarif selalu dihitung server.</summary>
public sealed class CostingDraftHandler(
    GmsDbContext db, ICurrentUser user, IAuditWriter audit, TimeProvider time, CostingDrafts drafts, CostingQueries queries)
{
    public async Task<CostingDetailDto> CreateAsync(CreateCostingRequest request, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await RowLocks.LockFgsAsync(db, [request.FgId], ct);
        var fg = await db.Fgs.AsNoTracking().SingleOrDefaultAsync(f => f.Id == request.FgId, ct) ?? throw ProblemException.NotFound("FG");

        var structure = await CostingStructure.LoadAsync(db, fg.Id, ct);
        if (!fg.IsActive || structure.Sizes.Count == 0 || structure.Steps.Count == 0)
        {
            throw ProblemException.Rule(ProblemCodes.CostingFgNotEligible,
                "Costing hanya untuk FG aktif yang memiliki Size Berlaku dan minimal 1 langkah Internal.");
        }

        if (await drafts.OpenCodeAsync(fg.Id, ct) is { } open)
        {
            throw ProblemException.Rule(ProblemCodes.CostingOpenVersionExists,
                $"FG ini masih memiliki versi terbuka ({open}). Selesaikan atau buang versi itu lebih dulu.");
        }

        var source = await drafts.LatestApprovedAsync(fg.Id, ct);
        var costing = await drafts.AddAsync(fg, structure, source?.Lines ?? [], CostingOrigin.Manual, ct);
        audit.Add(AuditEvents.CostingCreated, "Costing", costing.Id.ToString(), null,
            new { costing.Code, source = source?.Code });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await queries.GetAsync(costing.Id, ct);
    }

    public async Task<CostingDetailDto> SaveAsync(Guid id, SaveCostingRequest request, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var costing = await CostingLoad.LockedAsync(db, id, request.RowVersion, ct);
        CostingLoad.Require(costing, "Ubah", CostingStatus.Draft);

        var structure = await CostingStructure.LoadAsync(db, costing.FgId, ct);
        var desired = Validate(costing.Id, request, structure);

        var before = CostingLoad.Snapshot(costing);
        costing.EffectiveDate = request.EffectiveDate;
        costing.Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();
        // Baris costing WAJIB ikut berubah agar xmin naik walaupun hanya sel yang diubah.
        costing.UpdatedAt = time.GetUtcNow();
        costing.UpdatedBy = user.Id;
        CostingLines.Replace(db, costing, desired);

        audit.Add(AuditEvents.CostingUpdated, "Costing", id.ToString(), before,
            new { costing.EffectiveDate, lines = desired.Select(CostingLoad.Snapshot).ToList() });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        db.ChangeTracker.Clear();
        return await queries.GetAsync(id, ct);
    }

    private static List<CostingLine> Validate(Guid costingId, SaveCostingRequest request, CostingStructure structure)
    {
        var errors = new ErrorBag();
        if (request.Notes?.Trim().Length > CostingLimits.NotesMaxLength)
        {
            errors.Add("notes", $"Catatan maksimal {CostingLimits.NotesMaxLength} karakter.");
        }

        var steps = structure.Steps.ToDictionary(s => s.ProcessId);
        var sizeIds = structure.Sizes.Select(s => s.Id).ToHashSet();
        var given = new Dictionary<Guid, (decimal? Rate, decimal Adjustment, Dictionary<Guid, decimal?> Seconds)>();
        var requested = request.Lines ?? [];
        for (var i = 0; i < requested.Count; i++)
        {
            var line = requested[i];
            var path = $"lines[{i}]";
            if (!steps.ContainsKey(line.ProcessId))
            {
                errors.Add($"{path}.processId", "Proses bukan langkah Internal pada routing FG ini.");
                continue;
            }

            if (given.ContainsKey(line.ProcessId))
            {
                errors.Add($"{path}.processId", "Proses ganda pada permintaan.");
                continue;
            }

            if (line.RatePerSecond is { } rate)
            {
                CostingLoad.CheckNumber(errors, $"{path}.ratePerSecond", "Rate per detik", rate,
                    CostingLimits.RateDecimals, CostingLimits.MaxRatePerSecond);
            }

            if (line.AdjustmentPercent < 0 || line.AdjustmentPercent > CostingLimits.MaxAdjustmentPercent
                || decimal.Round(line.AdjustmentPercent, CostingLimits.PercentDecimals) != line.AdjustmentPercent)
            {
                errors.Add($"{path}.adjustmentPercent",
                    $"Adjustment harus 0 s.d. {CostingLimits.MaxAdjustmentPercent:0} dengan maksimal {CostingLimits.PercentDecimals} desimal.");
            }

            var seconds = new Dictionary<Guid, decimal?>();
            var cells = line.Cells ?? [];
            for (var j = 0; j < cells.Count; j++)
            {
                var cell = cells[j];
                var cellPath = $"{path}.cells[{j}]";
                if (!sizeIds.Contains(cell.SizeId))
                {
                    errors.Add($"{cellPath}.sizeId", "Size bukan Size Berlaku FG ini.");
                }
                else if (!seconds.TryAdd(cell.SizeId, cell.StandardSeconds))
                {
                    errors.Add($"{cellPath}.sizeId", "Sel ganda pada permintaan.");
                }
                else if (cell.StandardSeconds is { } value)
                {
                    CostingLoad.CheckNumber(errors, $"{cellPath}.standardSeconds", "Waktu standar", value,
                        CostingLimits.SecondsDecimals, CostingLimits.MaxStandardSeconds);
                    if (value > 0 && line.RatePerSecond is > 0 and var r && line.AdjustmentPercent >= 0
                        && value <= CostingLimits.MaxStandardSeconds && r <= CostingLimits.MaxRatePerSecond
                        && line.AdjustmentPercent <= CostingLimits.MaxAdjustmentPercent
                        && CostingLines.Tariff(r, value, line.AdjustmentPercent) is null)
                    {
                        errors.Add($"{cellPath}.standardSeconds", "Tarif hasil di luar rentang (membulat menjadi 0 atau terlalu besar).");
                    }
                }
            }

            given[line.ProcessId] = (line.RatePerSecond, line.AdjustmentPercent, seconds);
        }

        errors.ThrowIfAny();

        // Baris/sel yang tidak dikirim disimpan kosong (Draft boleh belum lengkap).
        return structure.Steps.Select(step =>
        {
            var has = given.TryGetValue(step.ProcessId, out var value);
            var rate = has ? value.Rate : null;
            var adjustment = has ? value.Adjustment : 0m;
            return new CostingLine
            {
                CostingId = costingId, ProcessId = step.ProcessId, Seq = step.Seq, RatePerSecond = rate, AdjustmentPercent = adjustment,
                Cells = structure.Sizes.Select(size =>
                {
                    var seconds = has ? value.Seconds.GetValueOrDefault(size.Id) : null;
                    return new CostingCell
                    {
                        CostingId = costingId, ProcessId = step.ProcessId, SizeId = size.Id,
                        StandardSeconds = seconds, Tariff = CostingLines.Tariff(rate, seconds, adjustment),
                    };
                }).ToList(),
            };
        }).ToList();
    }
}

/// <summary>Perpindahan status (FSD Costing 2.3). Semua aksi dalam satu transaksi di bawah kunci baris FG (ADR-017).</summary>
public sealed class CostingWorkflowHandler(
    GmsDbContext db, ICurrentUser user, IAuditWriter audit, TimeProvider time, AppTimeZone zone,
    CostingQueries queries, NotificationEmitter notify)
{
    private DateOnly Today => zone.Today(time);

    public Task<CostingDetailDto> SubmitAsync(Guid id, uint rowVersion, CancellationToken ct) =>
        RunAsync(id, rowVersion, async costing =>
        {
            CostingLoad.Require(costing, "Pengajuan", CostingStatus.Draft);
            var fg = await ActiveFgAsync(costing.FgId, ct);
            var structure = await CostingStructure.LoadAsync(db, costing.FgId, ct);
            if (structure.Steps.Count == 0 || structure.Sizes.Count == 0)
            {
                throw ProblemException.Rule(ProblemCodes.CostingFgNotEligible, "FG tidak memiliki Size Berlaku atau langkah Internal.");
            }

            // Simpan sesuai routing dan size saat ini (sel baru kosong, sel usang dibuang) sebelum diperiksa.
            var synced = CostingLines.Build(costing.Id, structure, costing.Lines);
            foreach (var line in synced)
            {
                if (costing.Lines.FirstOrDefault(l => l.ProcessId == line.ProcessId) is { RatePerSecond: null })
                {
                    line.RatePerSecond = null;
                    foreach (var cell in line.Cells)
                    {
                        cell.Tariff = null;
                    }
                }
            }

            var violations = new List<RuleViolation>();
            foreach (var (line, step) in synced.Zip(structure.Steps))
            {
                foreach (var (cell, size) in line.Cells.Zip(structure.Sizes))
                {
                    if (cell.Tariff is null)
                    {
                        var reason = line.RatePerSecond is null ? "rate per detik belum diisi"
                            : cell.StandardSeconds is null ? "waktu standar belum diisi" : "tarif hasil di luar rentang";
                        violations.Add(new RuleViolation(ProblemCodes.CostingIncomplete, $"{step.Name} / {size.Code}", null, null,
                            $"{step.Name} size {size.Code}: {reason}."));
                    }
                }
            }

            if (violations.Count > 0)
            {
                throw ProblemException.Rule(ProblemCodes.CostingIncomplete, "Costing belum lengkap.", violations);
            }

            var today = Today;
            if (costing.EffectiveDate is not { } effective || effective < today)
            {
                throw ProblemException.Rule(ProblemCodes.CostingEffectiveDateInvalid,
                    "Tanggal Mulai Berlaku wajib diisi dan tidak boleh sebelum hari ini.");
            }

            await RequireAfterLatestAsync(costing, effective, ct);
            CostingLines.Replace(db, costing, synced);
            costing.Status = CostingStatus.PendingApproval;
            costing.SubmittedBy = user.Id;
            costing.SubmittedAt = time.GetUtcNow();
            costing.DecidedBy = null;
            costing.DecidedAt = null;
            costing.DecisionReason = null;
            audit.Add(AuditEvents.CostingSubmitted, "Costing", id.ToString(), new { status = "Draft" },
                new { status = "PendingApproval", effectiveDate = effective });
            await notify.CostingSubmittedAsync(costing, fg.Code, ct);
        }, ct);

    public Task<CostingDetailDto> RecallAsync(Guid id, uint rowVersion, CancellationToken ct) =>
        RunAsync(id, rowVersion, costing =>
        {
            CostingLoad.Require(costing, "Penarikan", CostingStatus.PendingApproval);
            if (costing.SubmittedBy != user.Id)
            {
                throw new ProblemException(StatusCodes.Status403Forbidden, ProblemTypes.Forbidden, "Akses ditolak.",
                    "Hanya pengaju yang dapat menarik ajuan ini.", ProblemCodes.CostingNotSubmitter);
            }

            costing.Status = CostingStatus.Draft;
            costing.SubmittedBy = null;
            costing.SubmittedAt = null;
            audit.Add(AuditEvents.CostingRecalled, "Costing", id.ToString(), new { status = "PendingApproval" }, new { status = "Draft" });
            return Task.CompletedTask;
        }, ct);

    public Task<CostingDetailDto> ApproveAsync(Guid id, uint rowVersion, CancellationToken ct) =>
        RunAsync(id, rowVersion, async costing =>
        {
            CostingLoad.Require(costing, "Persetujuan", CostingStatus.PendingApproval);
            RequireNotOwn(costing);
            var fg = await ActiveFgAsync(costing.FgId, ct);
            var structure = await CostingStructure.LoadAsync(db, costing.FgId, ct);
            if (!structure.Matches(costing.Lines))
            {
                throw ProblemException.Rule(ProblemCodes.CostingStructureMismatch,
                    "Routing atau Size Berlaku FG sudah berubah. Tarik atau tolak ajuan ini lalu perbarui costing.");
            }

            var today = Today;
            var requested = costing.EffectiveDate!.Value;
            var effective = requested < today ? today : requested; // tidak ada tarif yang berlaku mundur (AC-CS-10)
            await RequireAfterLatestAsync(costing, effective, ct);

            costing.Status = CostingStatus.Approved;
            costing.EffectiveDate = effective;
            costing.DecidedBy = user.Id;
            costing.DecidedAt = time.GetUtcNow();
            costing.DecisionReason = null;
            audit.Add(AuditEvents.CostingApproved, "Costing", id.ToString(),
                new { status = "PendingApproval", effectiveDate = requested },
                new { status = "Approved", effectiveDate = effective, selfApproval = costing.SubmittedBy == user.Id });
            await notify.CostingApprovedAsync(costing, fg.Code, ct);
        }, ct);

    public Task<CostingDetailDto> RejectAsync(Guid id, ReasonRequest request, CancellationToken ct)
    {
        var reason = CostingLoad.RequireReason(request.Reason, "penolakan");
        return RunAsync(id, request.RowVersion, async costing =>
        {
            CostingLoad.Require(costing, "Penolakan", CostingStatus.PendingApproval);
            RequireNotOwn(costing);
            var fgCode = await db.Fgs.AsNoTracking().Where(f => f.Id == costing.FgId).Select(f => f.Code).SingleAsync(ct);
            costing.Status = CostingStatus.Rejected;
            costing.DecidedBy = user.Id;
            costing.DecidedAt = time.GetUtcNow();
            costing.DecisionReason = reason;
            audit.Add(AuditEvents.CostingRejected, "Costing", id.ToString(), new { status = "PendingApproval" },
                new { status = "Rejected", reason });
            await notify.CostingRejectedAsync(costing, fgCode, ct);
        }, ct);
    }

    public Task<CostingDetailDto> ReviseAsync(Guid id, uint rowVersion, CancellationToken ct) =>
        RunAsync(id, rowVersion, costing =>
        {
            CostingLoad.Require(costing, "Revisi", CostingStatus.Rejected);
            // Alasan tolak dipertahankan agar penyusun dapat membacanya sampai diajukan lagi.
            costing.Status = CostingStatus.Draft;
            audit.Add(AuditEvents.CostingRevised, "Costing", id.ToString(), new { status = "Rejected" }, new { status = "Draft" });
            return Task.CompletedTask;
        }, ct);

    public Task<CostingDetailDto> DiscardAsync(Guid id, uint rowVersion, CancellationToken ct) =>
        RunAsync(id, rowVersion, costing =>
        {
            CostingLoad.Require(costing, "Pembuangan", CostingStatus.Draft);
            costing.Status = CostingStatus.Discarded;
            audit.Add(AuditEvents.CostingDiscarded, "Costing", id.ToString(), new { status = "Draft" }, new { status = "Discarded" });
            return Task.CompletedTask;
        }, ct);

    public Task<CostingDetailDto> CancelScheduleAsync(Guid id, ReasonRequest request, CancellationToken ct)
    {
        var reason = CostingLoad.RequireReason(request.Reason, "pembatalan jadwal");
        return RunAsync(id, request.RowVersion, costing =>
        {
            CostingLoad.Require(costing, "Pembatalan jadwal", CostingStatus.Approved);
            if (costing.EffectiveDate <= Today)
            {
                throw ProblemException.StateConflict("Versi ini sudah berlaku sehingga jadwalnya tidak dapat dibatalkan.",
                    ProblemCodes.CostingStatusInvalid);
            }

            costing.Status = CostingStatus.Cancelled;
            costing.CancelledBy = user.Id;
            costing.CancelledAt = time.GetUtcNow();
            costing.DecisionReason = reason;
            audit.Add(AuditEvents.CostingScheduleCancelled, "Costing", id.ToString(),
                new { status = "Approved", costing.EffectiveDate }, new { status = "Cancelled", reason });
            return Task.CompletedTask;
        }, ct);
    }

    private async Task<CostingDetailDto> RunAsync(Guid id, uint rowVersion, Func<Costing, Task> action, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var costing = await CostingLoad.LockedAsync(db, id, rowVersion, ct);
        await action(costing);
        costing.UpdatedAt = time.GetUtcNow();
        costing.UpdatedBy = user.Id;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        db.ChangeTracker.Clear();
        return await queries.GetAsync(id, ct);
    }

    private void RequireNotOwn(Costing costing)
    {
        if (costing.SubmittedBy == user.Id && !user.IsAdministrator)
        {
            throw new ProblemException(StatusCodes.Status403Forbidden, ProblemTypes.Forbidden, "Akses ditolak.",
                "Anda tidak dapat memutuskan costing yang Anda ajukan sendiri.", ProblemCodes.CostingSelfApproval);
        }
    }

    private async Task<Fg> ActiveFgAsync(Guid fgId, CancellationToken ct)
    {
        var fg = await db.Fgs.AsNoTracking().SingleAsync(f => f.Id == fgId, ct);
        return fg.IsActive ? fg : throw ProblemException.Rule(ProblemCodes.CostingFgNotEligible, "FG nonaktif.");
    }

    private async Task RequireAfterLatestAsync(Costing costing, DateOnly effective, CancellationToken ct)
    {
        var latest = await EffectiveTariffs.Approved(db, costing.FgId).Where(c => c.Id != costing.Id)
            .MaxAsync(c => c.EffectiveDate, ct);
        if (latest is { } date && effective <= date)
        {
            throw ProblemException.Rule(ProblemCodes.CostingEffectiveDateInvalid,
                $"Tanggal Mulai Berlaku harus setelah {date.ToString("dd-MM-yyyy", System.Globalization.CultureInfo.InvariantCulture)} "
                + "(versi disetujui terbaru). Batalkan jadwalnya lebih dulu bila ingin memajukan.");
        }
    }
}

/// <summary>Pemuatan terkunci, penjaga status, dan validasi bersama.</summary>
internal static class CostingLoad
{
    /// <summary>Kunci FG lalu muat versi terlacak beserta baris, dengan rowVersion klien. Harus dalam transaksi.</summary>
    public static async Task<Costing> LockedAsync(GmsDbContext db, Guid id, uint rowVersion, CancellationToken ct)
    {
        var fgId = await db.Costings.AsNoTracking().Where(c => c.Id == id).Select(c => (Guid?)c.FgId).SingleOrDefaultAsync(ct)
                   ?? throw ProblemException.NotFound("Costing");
        await RowLocks.LockFgsAsync(db, [fgId], ct);
        var costing = await db.Costings.Include(c => c.Lines).ThenInclude(l => l.Cells).SingleAsync(c => c.Id == id, ct);
        db.Entry(costing).Property(c => c.RowVersion).OriginalValue = rowVersion;
        return costing;
    }

    public static void Require(Costing costing, string aksi, CostingStatus allowed)
    {
        if (costing.Status != allowed)
        {
            throw ProblemException.StateConflict(
                $"{aksi} tidak dapat dilakukan pada costing berstatus {costing.Status}. Muat ulang halaman.",
                ProblemCodes.CostingStatusInvalid);
        }
    }

    public static string RequireReason(string? reason, string aksi)
    {
        var text = reason?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            throw ProblemException.Validation("reason", $"Alasan {aksi} wajib diisi.");
        }

        return text.Length <= CostingLimits.ReasonMaxLength
            ? text
            : throw ProblemException.Validation("reason", $"Alasan maksimal {CostingLimits.ReasonMaxLength} karakter.");
    }

    public static void CheckNumber(ErrorBag errors, string path, string label, decimal value, int decimals, decimal max)
    {
        if (value <= 0)
        {
            errors.Add(path, $"{label} harus lebih dari 0.");
        }
        else if (decimal.Round(value, decimals) != value)
        {
            errors.Add(path, $"{label} maksimal {decimals} digit di belakang koma.");
        }
        else if (value > max)
        {
            errors.Add(path, $"{label} terlalu besar.");
        }
    }

    public static object Snapshot(CostingLine line) => new
    {
        line.ProcessId, line.RatePerSecond, line.AdjustmentPercent,
        cells = line.Cells.Select(c => new { c.SizeId, c.StandardSeconds, c.Tariff }).ToList(),
    };

    public static object Snapshot(Costing costing) => new { costing.EffectiveDate, lines = costing.Lines.Select(Snapshot).ToList() };
}
