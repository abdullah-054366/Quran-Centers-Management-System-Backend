using System.Diagnostics;
using System.IO.Compression;
using Business_Layer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Npgsql;

namespace QuranCenterManager_API.Controllers;

/// <summary>
/// نسخة احتياطية فورية لقاعدة البيانات، تُنشأ وتُنزّل في الطلب نفسه.
/// لا شيء يُحفظ على الخادم — النسخة المجدولة الليلية مهمة backup-db.sh المنفصلة.
/// </summary>
[ApiController]
[Route("api/Backup")]
[Authorize(Roles = "PlatformAdmin,Admin")]
public class BackupController : ControllerBase
{
    private const int TimeoutMinutes = 10;
    private const long MinValidBytes = 1024;

    private readonly IConfiguration _configuration;
    private readonly AuditBusinessLayer _audit;
    private readonly ILogger<BackupController> _logger;

    public BackupController(IConfiguration configuration, AuditBusinessLayer audit, ILogger<BackupController> logger)
    {
        _configuration = configuration;
        _audit = audit;
        _logger = logger;
    }

    [HttpGet("download", Name = "DownloadBackup")]
    [EnableRateLimiting("BackupLimiter")]
    public async Task<IActionResult> Download(CancellationToken cancellationToken)
    {
        var connectionString = _configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
            return StatusCode(StatusCodes.Status503ServiceUnavailable, "سلسلة الاتصال بقاعدة البيانات غير مضبوطة.");

        NpgsqlConnectionStringBuilder builder;
        try
        {
            builder = new NpgsqlConnectionStringBuilder(connectionString);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Invalid connection string for backup");
            return StatusCode(StatusCodes.Status503ServiceUnavailable, "سلسلة الاتصال بقاعدة البيانات غير صالحة.");
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = "pg_dump",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        startInfo.ArgumentList.Add($"--host={builder.Host ?? "localhost"}");
        startInfo.ArgumentList.Add($"--port={(builder.Port == 0 ? 5432 : builder.Port)}");
        startInfo.ArgumentList.Add($"--username={builder.Username ?? string.Empty}");
        startInfo.ArgumentList.Add($"--dbname={builder.Database ?? string.Empty}");
        startInfo.ArgumentList.Add("--no-owner");
        startInfo.ArgumentList.Add("--no-privileges");
        // كلمة المرور في متغيّر بيئة لا في سطر الأوامر: سطر الأوامر يقرأه أي مستخدم على الجهاز.
        startInfo.Environment["PGPASSWORD"] = builder.Password ?? string.Empty;

        var tempPath = Path.Combine(Path.GetTempPath(), $"halaqa_backup_{Guid.NewGuid():N}.sql.gz");

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromMinutes(TimeoutMinutes));

        Process process;
        try
        {
            process = Process.Start(startInfo)!;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "pg_dump could not be started");
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                "أداة pg_dump غير متوفرة على الخادم. أعد بناء صورة الـ API بعد تحديث Dockerfile.");
        }

        using (process)
        {
            try
            {
                // نكتب إلى ملف مؤقّت أوّلاً ونتحقّق من نجاح العملية قبل التسليم:
                // بدون ذلك قد يُنزّل المستخدم نسخة ناقصة لا يُكتشف عطبها إلا عند الاسترجاع.
                var errorTask = process.StandardError.ReadToEndAsync();

                await using (var file = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
                await using (var gzip = new GZipStream(file, CompressionLevel.SmallestSize))
                {
                    await process.StandardOutput.BaseStream.CopyToAsync(gzip, limit.Token);
                }

                await process.WaitForExitAsync(limit.Token);
                var stdError = await errorTask;

                if (process.ExitCode != 0)
                {
                    _logger.LogError("pg_dump failed. ExitCode={ExitCode}, Error={Error}", process.ExitCode, stdError);
                    TryDelete(tempPath);
                    return StatusCode(StatusCodes.Status500InternalServerError,
                        "فشل إنشاء النسخة الاحتياطية. راجع سجل الخادم.");
                }

                var size = new FileInfo(tempPath).Length;
                if (size < MinValidBytes)
                {
                    _logger.LogError("Backup too small: {Size} bytes. Error={Error}", size, stdError);
                    TryDelete(tempPath);
                    return StatusCode(StatusCodes.Status500InternalServerError,
                        "النسخة الناتجة أصغر من أن تكون صحيحة. لم يُنزّل شيء.");
                }

                var fileName = $"halaqa_db_{DateTime.Now:yyyyMMdd_HHmmss}.sql.gz";
                await this.LogAuditAsync(_audit, "database.backup", "Database", null, builder.Database,
                    $"الحجم: {size} بايت، الملف: {fileName}");

                // DeleteOnClose: الملف المؤقّت يُمحى بمجرّد انتهاء التنزيل.
                var download = new FileStream(tempPath, FileMode.Open, FileAccess.Read, FileShare.None, 81920,
                    FileOptions.Asynchronous | FileOptions.DeleteOnClose);
                return File(download, "application/gzip", fileName);
            }
            catch (OperationCanceledException)
            {
                TryKill(process);
                TryDelete(tempPath);
                return StatusCode(StatusCodes.Status504GatewayTimeout,
                    "تجاوز إنشاء النسخة الوقت المسموح. حاول من الخادم مباشرة.");
            }
        }
    }

    private void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not stop pg_dump after timeout");
        }
    }

    private void TryDelete(string path)
    {
        try
        {
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not delete temp backup {Path}", path);
        }
    }
}
