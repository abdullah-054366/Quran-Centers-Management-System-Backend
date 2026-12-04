using Data_Access_Layer.Data;
using Data_Access_Layer.DTOs;
using Microsoft.EntityFrameworkCore;

namespace Data_Access_Layer;

/// <summary>
/// عمليات صيانة لا رجعة فيها. منفصلة عن بقية الطبقات عمداً: ما يمحو كل شيء
/// لا يسكن بجوار ما يقرأ إعداداً.
/// </summary>
public class MaintenanceData
{
    private readonly HalaqaDbContext _context;

    public MaintenanceData(HalaqaDbContext context)
    {
        _context = context;
    }

    /// <summary>يتحقّق من كلمة مرور الفاعل نفسه قبل عملية مدمّرة.</summary>
    public async Task<bool> VerifyPasswordAsync(int userId, string password)
    {
        var hash = await _context.Users.AsNoTracking()
            .Where(user => user.UserId == userId && user.IsActive)
            .Select(user => user.PasswordHash)
            .FirstOrDefaultAsync();

        return !string.IsNullOrWhiteSpace(hash) && BCrypt.Net.BCrypt.Verify(password, hash);
    }

    /// <summary>
    /// يمحو بيانات المنصّة كلها ويُصفّر العدّادات، ويُبقي: الأدوار، وإعدادات
    /// المنصّة، وسجل التدقيق، وحساب الفاعل وحده.
    /// </summary>
    public async Task<WipeResultDTO> WipeAllAsync(int keepUserId)
    {
        var result = new WipeResultDTO
        {
            Centers = await _context.Centers.CountAsync(),
            Halaqat = await _context.Halaqats.CountAsync(),
            Students = await _context.Students.CountAsync(),
            Teachers = await _context.Teachers.CountAsync(),
            AttendanceRecords = await _context.Attendances.CountAsync(),
            MemorizationRecords = await _context.MemorizationRecords.CountAsync(),
            Plans = await _context.MemorizationPlans.CountAsync(),
            UsersDeleted = await _context.Users.CountAsync(user => user.UserId != keepUserId)
        };

        await using var transaction = await _context.Database.BeginTransactionAsync();

        // فكّ ارتباط الحسابات بالمراكز قبل التفريغ، وإلا منع القيد تفريغ المراكز.
        // ولا نستعمل CASCADE: هو يمتدّ إلى Users فيمحو حساب الفاعل نفسه.
        await _context.Database.ExecuteSqlRawAsync(@"UPDATE ""Users"" SET ""CenterId"" = NULL;");

        // تفريغ الجداول مجتمعة يتولّى ترتيب المفاتيح الأجنبية،
        // وRESTART IDENTITY يُصفّر العدّادات فيبدأ أول مركز من 1.
        await _context.Database.ExecuteSqlRawAsync(@"
            TRUNCATE
              ""Attendances"", ""MemorizationRecords"", ""MemorizationPlans"",
              ""HalaqaStudents"", ""Halaqat"", ""Students"", ""Teachers"",
              ""CenterSettings"", ""Centers""
            RESTART IDENTITY;");

        await _context.Database.ExecuteSqlRawAsync(
            @"DELETE FROM ""Users"" WHERE ""UserId"" <> {0};", keepUserId);

        await transaction.CommitAsync();
        return result;
    }
}
