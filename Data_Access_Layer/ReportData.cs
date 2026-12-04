using Data_Access_Layer.Data;
using Data_Access_Layer.Data.Quran;
using Data_Access_Layer.DTOs;
using Microsoft.EntityFrameworkCore;

namespace Data_Access_Layer;

/// <summary>
/// تقارير الحضور والتسميع. المدى يصل ميلادياً من العميل: التقويم الهجري
/// شأن العرض وحده، فلا يدخل الاستعلامات ولا يُخزَّن هنا.
/// </summary>
public class ReportData
{
    private const short Present = 1;
    private const short Absent = 2;
    private const short Late = 3;
    private const short Excused = 4;

    private const short TypeMemorization = 0;
    private const short TypeReview = 1;

    /// <summary>صف تسميع مختزل: ما يلزم لحساب الأسطر وعدّ الجلسات.</summary>
    private sealed record RecitationRow(int StudentId, short Type, short Surah, short FromAyah, short ToAyah, Guid? SessionId);

    private readonly HalaqaDbContext _context;

    public ReportData(HalaqaDbContext context)
    {
        _context = context;
    }

    private static double Pages(double lines) => Math.Round(QuranLines.ToPages(lines), 1);

    private static int Rate(int attended, int expected) =>
        expected > 0 ? (int)Math.Round(attended * 100.0 / expected) : 0;

    /// <summary>"0,2,4" → أيام الأسبوع (الأحد 0 … السبت 6). الفارغ لا ينتج يوماً.</summary>
    private static HashSet<int> ParseDays(string? value) =>
        (value ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(part => int.TryParse(part, out var day) ? day : -1)
            .Where(day => day >= 0 && day <= 6)
            .ToHashSet();

    /// <summary>
    /// مرّات انعقاد الحلقة فعلاً في مدى: نعدّ التواريخ التي يوافق يومُ أسبوعها
    /// أيامَ الحلقة. لا نقسم على أربعة أسابيع — الشهر قد يحوي خمس جُمَع وأربعة إثنينات.
    /// </summary>
    private static int CountSessionDays(DateOnly from, DateOnly to, HashSet<int> days)
    {
        if (days.Count == 0 || to < from) return 0;

        var count = 0;
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            if (days.Contains((int)day.DayOfWeek)) count += 1;
        }
        return count;
    }

    /// <summary>اليوم بتوقيت الرياض: لا نحاسب أحداً على يوم لم يأتِ بعد.</summary>
    private static DateOnly RiyadhToday() => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(3));

    /// <summary>أعضاء الحلقة الحاليون مع أسمائهم.</summary>
    private Task<List<(int StudentId, string Name, DateOnly StartDate)>> MembersAsync(int halaqaId) =>
        (from link in _context.HalaqaStudents.AsNoTracking()
         where link.HalaqaId == halaqaId && link.EndDate == null
         join student in _context.Students.AsNoTracking() on link.StudentId equals student.StudentId
         where student.IsActive
         join user in _context.Users.AsNoTracking() on student.UserId equals user.UserId
         orderby user.FirstName
         select new ValueTuple<int, string, DateOnly>(
             student.StudentId,
             (user.FirstName + " " + (user.LastName ?? "")).Trim(),
             link.StartDate))
        .ToListAsync();

    public async Task<HalaqaReportDTO?> GetHalaqaReportAsync(
        int halaqaId, DateOnly from, DateOnly to, int centerId, int? teacherId)
    {
        var halaqa = await _context.Halaqats.AsNoTracking()
            .Where(item => item.HalaqaId == halaqaId && item.CenterId == centerId)
            .Where(item => !teacherId.HasValue || item.TeacherId == teacherId.Value)
            .Select(item => new { item.HalaqaId, item.HalaqaName, item.TeacherId, item.Days })
            .FirstOrDefaultAsync();

        if (halaqa is null) return null;

        var report = new HalaqaReportDTO
        {
            HalaqaId = halaqa.HalaqaId,
            HalaqaName = halaqa.HalaqaName,
            From = from,
            To = to,
            CenterName = await _context.Centers.AsNoTracking()
                .Where(center => center.CenterId == centerId)
                .Select(center => center.CenterName)
                .FirstOrDefaultAsync() ?? "",
            TeacherName = halaqa.TeacherId == null ? null : await _context.Teachers.AsNoTracking()
                .Where(teacher => teacher.TeacherId == halaqa.TeacherId)
                .Join(_context.Users.AsNoTracking(), teacher => teacher.UserId, user => user.UserId,
                    (teacher, user) => (user.FirstName + " " + (user.LastName ?? "")).Trim())
                .FirstOrDefaultAsync()
        };

        var members = await MembersAsync(halaqaId);
        if (members.Count == 0) return report;

        var studentIds = members.Select(member => member.StudentId).ToList();

        var attendance = await _context.Attendances.AsNoTracking()
            .Where(record => record.HalaqaId == halaqaId
                && record.AttendanceDate >= from && record.AttendanceDate <= to)
            .Select(record => new { record.StudentId, record.AttendanceDate, record.Status })
            .ToListAsync();

        // المقام أيام انعقاد الحلقة لا أيام التسجيل. فمعلّم سجّل يومين في شهر
        // كانت حلقته تنعقد فيه ثلاثة عشر يوماً، كان يُظهر طلابه بمئة في المئة.
        // ونأخذ الأكبر من المجدول والمسجَّل: التسجيل الاستثنائي في يوم عطلة
        // انعقادٌ حدث فعلاً وإن لم يكن مجدولاً.
        var halaqaDays = ParseDays(halaqa.Days);
        var lastDay = to < RiyadhToday() ? to : RiyadhToday();
        var recordedDays = attendance.Select(record => record.AttendanceDate).Distinct().Count();
        var sessionDays = Math.Max(CountSessionDays(from, lastDay, halaqaDays), recordedDays);

        var records = await _context.MemorizationRecords.AsNoTracking()
            .Where(record => studentIds.Contains(record.StudentId)
                && record.RecordDate >= from && record.RecordDate <= to)
            .Select(record => new RecitationRow(
                record.StudentId, record.Type, record.SurahNumber,
                record.FromAyah, record.ToAyah, record.SessionId))
            .ToListAsync();

        foreach (var member in members)
        {
            var mine = attendance.Where(record => record.StudentId == member.StudentId).ToList();
            var myRecords = records.Where(record => record.StudentId == member.StudentId).ToList();

            var present = mine.Count(record => record.Status == Present);
            var late = mine.Count(record => record.Status == Late);

            var memberFrom = member.StartDate > from ? member.StartDate : from;
            var expectedForMember = Math.Max(
                CountSessionDays(memberFrom, lastDay, halaqaDays),
                mine.Select(record => record.AttendanceDate).Distinct().Count());

            var row = new ReportStudentRowDTO
            {
                StudentId = member.StudentId,
                Name = member.Name,
                Present = present,
                Late = late,
                Absent = mine.Count(record => record.Status == Absent),
                Excused = mine.Count(record => record.Status == Excused),
                // الطالب لا يُحاسب على ما سبق انضمامه للحلقة.
                SessionDays = expectedForMember,
                AttendanceRate = Rate(present + late, expectedForMember),
                MemorizationPages = Pages(LinesOf(myRecords, TypeMemorization)),
                ReviewPages = Pages(LinesOf(myRecords, TypeReview)),
                // الجلسة صفوف تتشارك SessionId؛ وصف بلا معرّف جلسة قديم فيُعدّ جلسة.
                Sessions = myRecords.Where(record => record.SessionId.HasValue)
                               .Select(record => record.SessionId!.Value).Distinct().Count()
                           + myRecords.Count(record => !record.SessionId.HasValue)
            };

            report.Rows.Add(row);
        }

        report.Totals = new ReportTotalsDTO
        {
            Students = report.Rows.Count,
            SessionDays = sessionDays,
            AttendanceRate = Rate(
                report.Rows.Sum(row => row.Present + row.Late),
                report.Rows.Sum(row => row.SessionDays)),
            MemorizationPages = Math.Round(report.Rows.Sum(row => row.MemorizationPages), 1),
            ReviewPages = Math.Round(report.Rows.Sum(row => row.ReviewPages), 1),
            Sessions = report.Rows.Sum(row => row.Sessions)
        };

        return report;
    }

    private static double LinesOf(List<RecitationRow> records, short type) =>
        records.Where(record => record.Type == type)
               .Sum(record => QuranLines.LinesBetween(record.Surah, record.FromAyah, record.Surah, record.ToAyah));

    public async Task<CenterReportDTO> GetCenterReportAsync(DateOnly from, DateOnly to, int centerId)
    {
        var report = new CenterReportDTO
        {
            From = from,
            To = to,
            CenterName = await _context.Centers.AsNoTracking()
                .Where(center => center.CenterId == centerId)
                .Select(center => center.CenterName)
                .FirstOrDefaultAsync() ?? ""
        };

        var halaqat = await _context.Halaqats.AsNoTracking()
            .Where(halaqa => halaqa.CenterId == centerId && halaqa.IsActive)
            .OrderBy(halaqa => halaqa.HalaqaName)
            .Select(halaqa => new { halaqa.HalaqaId, halaqa.HalaqaName, halaqa.TeacherId })
            .ToListAsync();

        var attendedTotal = 0;
        var expectedTotal = 0;

        foreach (var halaqa in halaqat)
        {
            var detail = await GetHalaqaReportAsync(halaqa.HalaqaId, from, to, centerId, null);
            if (detail is null) continue;

            report.Rows.Add(new ReportHalaqaRowDTO
            {
                HalaqaId = halaqa.HalaqaId,
                HalaqaName = halaqa.HalaqaName,
                TeacherName = detail.TeacherName,
                Students = detail.Totals.Students,
                SessionDays = detail.Totals.SessionDays,
                AttendanceRate = detail.Totals.AttendanceRate,
                MemorizationPages = detail.Totals.MemorizationPages,
                ReviewPages = detail.Totals.ReviewPages
            });

            attendedTotal += detail.Rows.Sum(row => row.Present + row.Late);
            expectedTotal += detail.Rows.Sum(row => row.SessionDays);
        }

        report.Totals = new ReportTotalsDTO
        {
            Students = report.Rows.Sum(row => row.Students),
            SessionDays = report.Rows.Sum(row => row.SessionDays),
            // نسبة المركز تُحسب من المجاميع لا كمتوسّط نِسَب: حلقة بثلاثين طالباً
            // لا تساوي حلقة بستّة في وزنها.
            AttendanceRate = Rate(attendedTotal, expectedTotal),
            MemorizationPages = Math.Round(report.Rows.Sum(row => row.MemorizationPages), 1),
            ReviewPages = Math.Round(report.Rows.Sum(row => row.ReviewPages), 1)
        };

        return report;
    }
}
