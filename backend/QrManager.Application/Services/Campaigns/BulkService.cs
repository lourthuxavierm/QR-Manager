using System.IO.Compression;
using System.Text;
using System.Text.Json;
using QrManager.Application.Common.Exceptions;
using QrManager.Application.Common.Extensions;
using QrManager.Application.Common.Interfaces;
using QrManager.Application.Common.Models;
using QrManager.Application.Services.Billing;
using QrManager.Application.Services.QrCodes;
using QrManager.Application.Services.Security;
using QrManager.Domain.Entities;
using QrManager.Domain.Enums;

namespace QrManager.Application.Services.Campaigns;

/// <param name="Csv">Header row: name, url and optionally mode (static or dynamic) and tags (separated by |).</param>
/// <param name="ValidateOnly">Checks every row and saves nothing.</param>
public sealed record BulkRequest(string JobName, string Csv, long? BranchId = null, QrDesignSpec? Design = null, bool ValidateOnly = false);
public sealed record BulkRowDto(int Row, string? Name, string? Url, string Mode, bool Valid, string? Error);
public sealed record BulkResultDto(long? JobId, int Total, int Valid, int Invalid, IReadOnlyList<BulkRowDto> Rows);
public sealed record BulkJobDto(long Id, string Name, JobStatus Status, int Total, int Processed, int Failed, DateTime CreatedAt, DateTime? CompletedAt);

public interface IBulkService
{
    Task<BulkResultDto> RunAsync(long organizationId, BulkRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<BulkJobDto>> ListAsync(long organizationId, CancellationToken ct = default);
    Task<FileResult> DownloadAsync(long organizationId, long jobId, string format, CancellationToken ct = default);
}

/// <summary>Up to <see cref="MaxRows"/> codes per file, in one transaction: valid rows are created, invalid rows are reported.</summary>
public sealed class BulkService(IRepository<BulkJob> jobs, IRepository<BulkJobItem> items, IRepository<QrCode> codes, IRepository<Branch> branches, IQrCodeWriter writer,
    IQrCodeService qrCodes, IEntitlementService entitlements, IAccessService access, IAuditLogService audit, IUnitOfWork unitOfWork, TimeProvider clock) : IBulkService
{
    public const int MaxRows = 500;
    private const int MaxCsvLength = 1_000_000;
    private static readonly string[] Columns = ["name", "url", "mode", "tags"];

    private sealed record Row(int Number, string? Name, string? Url, string Mode, PreparedQrCode? Item, string? Error);

    public async Task<BulkResultDto> RunAsync(long organizationId, BulkRequest request, CancellationToken ct = default)
    {
        await entitlements.RequireAsync(organizationId, Features.BulkGeneration, ct);
        (await access.GetAsync(ct)).Require("bulk.manage", request.BranchId);
        if (request.BranchId is { } branch && !await branches.Query().AnySafeAsync(b => b.OrganizationId == organizationId && b.Id == branch && b.RecordStatus == RecordStatus.Active, ct))
            throw new AppException("Choose an active branch.");
        var design = (request.Design ?? new QrDesignSpec()).Validated();
        var rows = await ReadAsync(request, design, ct);
        var valid = rows.Where(r => r.Item is not null).ToList();
        BulkResultDto Result(long? jobId) => new(jobId, rows.Count, valid.Count, rows.Count - valid.Count,
            [.. rows.Select(r => new BulkRowDto(r.Number, r.Name, r.Url, r.Mode, r.Item is not null, r.Error))]);

        var dynamicCount = valid.Count(r => r.Item!.Mode == QrMode.Dynamic);
        if (request.ValidateOnly)
        {
            await RequireCapacityAsync(organizationId, dynamicCount, ct);
            return Result(null);
        }
        if (valid.Count == 0) throw new AppException("No row is valid. Check the file and try again.");

        var jobId = await unitOfWork.InTransactionAsync(async () =>
        {
            await RequireCapacityAsync(organizationId, dynamicCount, ct);
            var now = clock.GetUtcNow().UtcDateTime;
            var job = BulkJob.Start(organizationId, request.BranchId, request.JobName, rows.Count, now);
            await jobs.AddAsync(job, ct);
            await unitOfWork.SaveChangesAsync(ct);
            var created = await writer.InsertAsync(organizationId, [.. valid.Select(r => r.Item!)], ct);
            foreach (var row in rows)
            {
                var item = BulkJobItem.Create(job, row.Number, JsonSerializer.Serialize(new { row.Name, row.Url, row.Mode }, JsonSerializerOptions.Web));
                if (row.Item is null) item.Fail(row.Error!, now);
                else item.Succeed(created[valid.IndexOf(row)].Id, now);
                await items.AddAsync(item, ct);
            }
            job.Complete(rows.Count, rows.Count - valid.Count, clock.GetUtcNow().UtcDateTime);
            await audit.RecordAsync(organizationId, "bulk.completed", "bulk_job", job.Id, newValues: new { job.JobName, created = valid.Count, failed = job.FailedItems }, ct: ct);
            await unitOfWork.SaveChangesAsync(ct);
            return job.Id;
        }, $"qr-create:{organizationId}", ct);
        return Result(jobId);
    }

    public async Task<IReadOnlyList<BulkJobDto>> ListAsync(long organizationId, CancellationToken ct = default)
    {
        var query = jobs.Query().Where(j => j.OrganizationId == organizationId);
        if ((await access.GetAsync(ct)).BranchLimit("bulk.manage") is { } limit) query = query.Where(j => j.BranchId != null && limit.Contains(j.BranchId.Value));
        return [.. (await query.OrderByDescending(j => j.Id).Take(100).ToListSafeAsync(ct))
            .Select(j => new BulkJobDto(j.Id, j.JobName, j.Status, j.TotalItems, j.ProcessedItems, j.FailedItems, j.CreatedAt, j.CompletedAt))];
    }

    public async Task<FileResult> DownloadAsync(long organizationId, long jobId, string format, CancellationToken ct = default)
    {
        var job = await jobs.Query().FirstOrDefaultSafeAsync(j => j.OrganizationId == organizationId && j.Id == jobId, ct);
        if (job is null || !(await access.GetAsync(ct)).Covers("bulk.manage", job.BranchId)) throw new NotFoundException("Bulk job not found.");
        var made = await items.Query().Where(i => i.OrganizationId == organizationId && i.BulkJobId == jobId && i.GeneratedQrId != null).OrderBy(i => i.RowNumber).ToListSafeAsync(ct);
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var item in made)
            {
                var file = await qrCodes.ExportAsync(organizationId, item.GeneratedQrId!.Value, format, 1000, ct);
                await using var entry = zip.CreateEntry($"{item.RowNumber:000} {file.FileName}").Open();
                await entry.WriteAsync(file.Content, ct);
            }
        }
        return new FileResult(buffer.ToArray(), "application/zip", QrFileNames.Safe(job.JobName) + ".zip");
    }

    private async Task RequireCapacityAsync(long organizationId, int adding, CancellationToken ct)
    {
        if (adding == 0) return;
        var used = await codes.Query().Where(c => c.OrganizationId == organizationId && c.QrMode == QrMode.Dynamic && c.LifecycleStatus != QrLifecycleStatus.Archived).CountSafeAsync(ct);
        await entitlements.RequireCapacityAsync(organizationId, Features.DynamicQr, used, adding, ct);
    }

    private async Task<List<Row>> ReadAsync(BulkRequest request, QrDesignSpec design, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Csv)) throw new AppException("Choose a CSV file.");
        if (request.Csv.Length > MaxCsvLength) throw new AppException("The file is larger than 1 MB.");
        var lines = Csv.Parse(request.Csv.TrimStart('\uFEFF'));
        var header = lines[0].Select(h => h.Trim().ToLowerInvariant()).ToList();
        if (!header.Contains("name") || !header.Contains("url")) throw new AppException("The first row must have the columns name and url.");
        if (header.FirstOrDefault(h => !Columns.Contains(h)) is { } unknown) throw new AppException($"Unknown column \"{unknown}\". Use name, url, mode and tags.");
        if (header.Distinct().Count() != header.Count) throw new AppException("A column appears twice.");
        var data = lines.Skip(1).ToList();
        if (data.Count == 0) throw new AppException("The file has no rows under the header.");
        if (data.Count > MaxRows) throw new AppException($"The file has {data.Count:N0} rows. The limit is {MaxRows} per file.");

        var result = new List<Row>();
        for (var i = 0; i < data.Count; i++)
        {
            var cells = data[i];
            string? Cell(string column) => header.IndexOf(column) is >= 0 and var at && at < cells.Count && cells[at].Trim() is { Length: > 0 } v ? v : null;
            var (name, url, mode) = (Cell("name"), Cell("url"), (Cell("mode") ?? "static").ToLowerInvariant());
            try
            {
                if (cells.Count != header.Count) throw new AppException($"The row has {cells.Count} cells; the header has {header.Count}.");
                if (mode is not ("static" or "dynamic")) throw new AppException("Mode must be static or dynamic.");
                var item = await writer.PrepareAsync(new CreateQrCodeRequest(name ?? "", QrType.Url, mode == "dynamic" ? QrMode.Dynamic : QrMode.Static,
                    new() { ["url"] = url }, request.BranchId, Cell("tags")?.Split('|').ToList(), design), ct);
                result.Add(new Row(i + 2, name, url, mode, item, null));
            }
            catch (Exception ex) when (ex is AppException or ArgumentException)
            {
                result.Add(new Row(i + 2, name, url, mode, null, ex.Message));
            }
        }
        return result;
    }
}

/// <summary>RFC 4180 CSV: quoted cells, doubled quotes, line breaks inside quotes.</summary>
public static class Csv
{
    public static List<List<string>> Parse(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c != '"') cell.Append(c);
                else if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                else quoted = false;
            }
            else if (c == '"' && cell.Length == 0) quoted = true;
            else if (c == ',') { row.Add(cell.ToString()); cell.Clear(); }
            else if (c is '\n' or '\r')
            {
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                EndRow();
            }
            else cell.Append(c);
        }
        if (quoted) throw new AppException("A quoted cell is not closed.");
        EndRow();
        return rows;

        void EndRow()
        {
            row.Add(cell.ToString());
            cell.Clear();
            if (row.Any(v => v.Trim().Length > 0)) rows.Add(row);
            row = [];
        }
    }

    /// <summary>One line. Cells a spreadsheet would run as a formula are prefixed with an apostrophe.</summary>
    public static string Line(params object?[] cells) => string.Join(',', cells.Select(value =>
    {
        var text = Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "";
        if (value is string && text.Length > 0 && text[0] is '=' or '+' or '-' or '@' or '\t' or '\r') text = "'" + text;
        return text.AsSpan().ContainsAny("\",\r\n") ? $"\"{text.Replace("\"", "\"\"")}\"" : text;
    }));
}
