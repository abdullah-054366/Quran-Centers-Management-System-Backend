using System.Security.Claims;
using Business_Layer;
using Data_Access_Layer.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace QuranCenterManager_API.Controllers;

/// <summary>
/// أفضل خمسة طلاب في الحلقة. مدير المنصّة خارج القائمة: بيانات الطلاب ملك المركز.
/// </summary>
[ApiController]
[Route("api/Leaderboard")]
[Authorize(Roles = "CenterAdmin,Teacher,Student")]
public class LeaderboardController : ControllerBase
{
    private static readonly string[] Periods = ["currentWeek", "lastWeek", "lastMonth"];

    private readonly LeaderboardBusinessLayer _business;

    public LeaderboardController(LeaderboardBusinessLayer business)
    {
        _business = business;
    }

    [HttpGet(Name = "GetLeaderboard")]
    public async Task<ActionResult<List<LeaderboardDTO>>> Get(
        [FromQuery] string period = "lastWeek",
        [FromQuery] int? halaqaId = null)
    {
        if (!Periods.Contains(period))
            return BadRequest("فترة غير معروفة.");

        if (!int.TryParse(User.FindFirst("centerId")?.Value, out var centerId) || centerId < 1)
            return Forbid();

        int? teacherId = null;

        // المعلّم يرى حلقاته هو. والطالب يرى حلقته: نقيّد بها صراحةً حتى لا
        // يكشف حلقات أخرى بتمرير halaqaId مختلف.
        if (User.IsInRole("Teacher"))
        {
            if (!int.TryParse(User.FindFirst("teacherId")?.Value, out var parsedTeacherId) || parsedTeacherId < 1)
                return Forbid();
            teacherId = parsedTeacherId;
        }
        else if (User.IsInRole("Student"))
        {
            if (!int.TryParse(User.FindFirst("studentId")?.Value, out var studentId) || studentId < 1)
                return Forbid();

            halaqaId = await _business.GetStudentHalaqaAsync(studentId);
            if (halaqaId is null)
                return Ok(new List<LeaderboardDTO>());
        }

        return Ok(await _business.GetAsync(period, centerId, halaqaId, teacherId));
    }
}
