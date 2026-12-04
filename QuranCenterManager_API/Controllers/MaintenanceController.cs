using Business_Layer;
using Data_Access_Layer.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace QuranCenterManager_API.Controllers;

/// <summary>
/// محو بيانات المنصّة كلها. لا رجعة فيه، فثلاثة حرّاس قبله:
/// الدور، وعبارة تأكيد مكتوبة بالحرف، وكلمة مرور الفاعل.
/// </summary>
[ApiController]
[Route("api/Maintenance")]
[Authorize(Roles = "PlatformAdmin")]
public class MaintenanceController : ControllerBase
{
    // تُكتب بالحرف. لا «نعم» ولا «موافق»: ما يُكتب بالكامل لا يُنقر سهواً.
    private const string ConfirmPhrase = "محو كل البيانات";

    private readonly MaintenanceBusinessLayer _maintenance;
    private readonly AuditBusinessLayer _audit;
    private readonly ILogger<MaintenanceController> _logger;

    public MaintenanceController(
        MaintenanceBusinessLayer maintenance,
        AuditBusinessLayer audit,
        ILogger<MaintenanceController> logger)
    {
        _maintenance = maintenance;
        _audit = audit;
        _logger = logger;
    }

    [HttpPost("wipe", Name = "WipeAllData")]
    [EnableRateLimiting("BackupLimiter")]
    public async Task<IActionResult> Wipe([FromBody] WipeRequestDTO? input)
    {
        if (input is null)
            return BadRequest("لا توجد بيانات.");

        if (!string.Equals(input.Confirm?.Trim(), ConfirmPhrase, StringComparison.Ordinal))
            return BadRequest($"اكتب «{ConfirmPhrase}» بالحرف لتأكيد المحو.");

        var userId = this.GetUserId();
        if (userId is null)
            return Forbid();

        if (string.IsNullOrWhiteSpace(input.Password)
            || !await _maintenance.VerifyPasswordAsync(userId.Value, input.Password))
        {
            // لا نفرّق بين كلمة خاطئة وحساب غير صالح: الفرق يفيد المهاجم وحده.
            return BadRequest("كلمة المرور غير صحيحة.");
        }

        try
        {
            var result = await _maintenance.WipeAllAsync(userId.Value);

            var details = $"مراكز: {result.Centers}، حلقات: {result.Halaqat}، طلاب: {result.Students}، "
                + $"مدرسون: {result.Teachers}، حضور: {result.AttendanceRecords}، "
                + $"حفظ: {result.MemorizationRecords}، خطط: {result.Plans}، حسابات: {result.UsersDeleted}";

            // سجل التدقيق يبقى بعد المحو، فهذا السطر هو الأثر الوحيد على ما كان.
            await this.LogAuditAsync(_audit, "database.wipe", "Database", null, "كل بيانات المنصّة", details);

            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to wipe platform data");
            // المعاملة تُرجَع كاملة، فلا يبقى نصف محو.
            return StatusCode(500, "تعذّر المحو. لم يُحذف شيء.");
        }
    }
}
