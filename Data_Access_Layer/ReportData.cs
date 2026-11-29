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

    /// <summary>أعضاء الحلقة الحاليون مع أسمائهم.</summary>
    private Task<List<(int StudentId, string Name)>> MembersAsync(int halaqaId) =>
        (from link in _context.HalaqaStudents.AsNoTracking()
         where link.HalaqaId == halaqaId && link.EndDate == null
         join student in _context.Students.AsNoTracking() on link.StudentId equals student.StudentId
         where student.IsActive
         join user in _context.Users.AsNoTracking() on student.UserId equals user.UserId
         orderby user.FirstName
         select new ValueTuple<int, string>(student.StudentId, (user.FirstName + " " + (user.LastName ?? "")).Trim()))
        .ToListAsync();

    public async Task<HalaqaReportDTO?> GetHalaqaReportAsync(
        int halaqaId, DateOnly from, DateOnly to, int centerId, int? teacherId)
    {
        var halaqa = await _context.Halaqats.AsNoTracking()
            .Where(item => item.HalaqaId == halaqaId && item.CenterId == centerId)
            .Where(item => !teacherId.HasValue || item.TeacherId == teacherId.Value)
            .Select(item => new { item.HalaqaId, item.HalaqaName, item.TeacherId })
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

        // أيام انعقاد الحلقة فعلاً: اليوم الذي لم يُسجَّل فيه شيء لم ينعقد،
        // فلا يُحسب غياباً على أحد.
        var sessionDays = attendance.Select(record => record.AttendanceDate).Distinct().Count();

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

            var row = new ReportStudentRowDTO
            {
                StudentId = member.StudentId,
                Name = member.Name,
                Present = present,
                Late = late,
                Absent = mine.Count(record => record.Status == Absent),
                Excused = mine.Count(record => record.Status == Excused),
                SessionDays = sessionDays,
                AttendanceRate = Rate(present + late, sessionDays),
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
            AttendanceRate = Rate(report.Rows.Sum(row => row.Present + row.Late), sessionDays * report.Rows.Count),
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
            expectedTotal += detail.Totals.SessionDays * detail.Totals.Students;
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
