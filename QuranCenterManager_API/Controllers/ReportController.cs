using Business_Layer;
using Data_Access_Layer.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace QuranCenterManager_API.Controllers;

/// <summary>
/// تقارير الحضور والتسميع. المدى ميلادي دائماً؛ التقويم الهجري عرضٌ في العميل.
/// مدير المنصّة خارج القائمة: بيانات الطلاب ملك المركز.
/// </summary>
[ApiController]
[Route("api/Reports")]
[Authorize(Roles = "CenterAdmin,Teacher")]
public class ReportController : ControllerBase
{
    /// <summary>سقف المدى: تقرير أطول من سنة ونصف يعني خطأً في الإدخال غالباً.</summary>
    private const int MaxDays = 550;

    private readonly ReportBusinessLayer _business;
    private readonly AuditBusinessLayer _audit;

    public ReportController(ReportBusinessLayer business, AuditBusinessLayer audit)
    {
        _business = business;
        _audit = audit;
    }

    private bool TryScope(out int centerId, out int? teacherId)
    {
        teacherId = null;
        centerId = 0;

        if (!int.TryParse(User.FindFirst("centerId")?.Value, out centerId) || centerId < 1)
            return false;

        if (!User.IsInRole("Teacher")) return true;

        if (!int.TryParse(User.FindFirst("teacherId")?.Value, out var parsed) || parsed < 1)
            return false;

        teacherId = parsed;
        return true;
    }

    private string? ValidateRange(DateOnly from, DateOnly to)
    {
        if (from > to) return "تاريخ البداية بعد تاريخ النهاية.";
        if (to.DayNumber - from.DayNumber > MaxDays) return "المدى أطول ممّا يسمح به التقرير.";
        return null;
    }

    [HttpGet("halaqa", Name = "GetHalaqaReport")]
    public async Task<ActionResult<HalaqaReportDTO>> GetHalaqaReport(
        [FromQuery] int halaqaId, [FromQuery] DateOnly from, [FromQuery] DateOnly to)
    {
        if (halaqaId < 1) return BadRequest("اختر الحلقة.");

        var invalid = ValidateRange(from, to);
        if (invalid is not null) return BadRequest(invalid);

        if (!TryScope(out var centerId, out var teacherId)) return Forbid();

        var report = await _business.GetHalaqaReportAsync(halaqaId, from, to, centerId, teacherId);
        if (report is null) return NotFound("الحلقة غير موجودة.");

        // التقرير يحمل أسماء الطلاب وحضورهم ويغادر النظام: يستحق أثراً.
        await this.LogAuditAsync(_audit, "report.halaqa", "Halaqa", halaqaId, report.HalaqaName,
            $"من {from:yyyy-MM-dd} إلى {to:yyyy-MM-dd}، طلاب: {report.Totals.Students}");

        return Ok(report);
    }

    [HttpGet("center", Name = "GetCenterReport")]
    [Authorize(Roles = "CenterAdmin")]
    public async Task<ActionResult<CenterReportDTO>> GetCenterReport(
        [FromQuery] DateOnly from, [FromQuery] DateOnly to)
    {
        var invalid = ValidateRange(from, to);
        if (invalid is not null) return BadRequest(invalid);

        if (!TryScope(out var centerId, out _)) return Forbid();

        var report = await _business.GetCenterReportAsync(from, to, centerId);

        await this.LogAuditAsync(_audit, "report.center", "Center", centerId, report.CenterName,
            $"من {from:yyyy-MM-dd} إلى {to:yyyy-MM-dd}، حلقات: {report.Rows.Count}");

        return Ok(report);
    }
}
