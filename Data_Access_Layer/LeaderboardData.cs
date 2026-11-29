using Data_Access_Layer.Data;
using Data_Access_Layer.Data.Quran;
using Data_Access_Layer.DTOs;
using Microsoft.EntityFrameworkCore;

namespace Data_Access_Layer;

/// <summary>
/// أفضل خمسة طلاب في كل حلقة. الترتيب داخل الحلقة لا داخل المركز، لأن طلاب
/// الحلقة الواحدة متقاربو المستوى فالمقارنة بينهم وحدها عادلة.
/// </summary>
public class LeaderboardData
{
    private const int TopCount = 5;
    /// <summary>أقل من هذا العدد تصير «أفضل خمسة» قائمة بالجميع إلا واحداً.</summary>
    private const int MinStudents = 6;

    private readonly HalaqaDbContext _context;

    public LeaderboardData(HalaqaDbContext context)
    {
        _context = context;
    }

    /// <summary>حدود الفترة بتوقيت الخادم (Asia/Riyadh). الأسبوع من الأحد إلى السبت.</summary>
    public static (DateOnly From, DateOnly To) ResolvePeriod(string period)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var sundayOffset = (int)today.DayOfWeek; // الأحد = 0
        var thisSunday = today.AddDays(-sundayOffset);

        return period switch
        {
            "lastWeek" => (thisSunday.AddDays(-7), thisSunday.AddDays(-1)),
            "lastMonth" => LastMonth(today),
            _ => (thisSunday, today), // currentWeek
        };
    }

    private static (DateOnly, DateOnly) LastMonth(DateOnly today)
    {
        var firstOfThis = new DateOnly(today.Year, today.Month, 1);
        var firstOfLast = firstOfThis.AddMonths(-1);
        return (firstOfLast, firstOfThis.AddDays(-1));
    }

    /// <summary>حلقة الطالب الحالية، أو null إن لم يكن في حلقة.</summary>
    public Task<int?> GetStudentHalaqaAsync(int studentId)
    {
        return _context.HalaqaStudents.AsNoTracking()
            .Where(link => link.StudentId == studentId && link.EndDate == null)
            .OrderByDescending(link => link.StartDate)
            .Select(link => (int?)link.HalaqaId)
            .FirstOrDefaultAsync();
    }

    public async Task<List<LeaderboardDTO>> GetAsync(string period, int centerId, int? halaqaId, int? teacherId)
    {
        var enabled = await _context.CenterSettings
            .Where(setting => setting.CenterId == centerId)
            .Select(setting => (bool?)setting.LeaderboardEnabled)
            .FirstOrDefaultAsync();

        // لا صف إعدادات بعد = الافتراضي مفعّل
        if (enabled == false) return new List<LeaderboardDTO>();

        var excusedCounts = await _context.CenterSettings
            .Where(setting => setting.CenterId == centerId)
            .Select(setting => setting.ExcusedCountsAsAttended)
            .FirstOrDefaultAsync();

        var (from, to) = ResolvePeriod(period);

        var halaqat = await _context.Halaqats.AsNoTracking()
            .Where(halaqa => halaqa.CenterId == centerId && halaqa.IsActive)
            .Where(halaqa => !halaqaId.HasValue || halaqa.HalaqaId == halaqaId.Value)
            .Where(halaqa => !teacherId.HasValue || halaqa.TeacherId == teacherId.Value)
            .Select(halaqa => new { halaqa.HalaqaId, halaqa.HalaqaName })
            .ToListAsync();

        var boards = new List<LeaderboardDTO>();

        foreach (var halaqa in halaqat)
        {
            boards.Add(await BuildAsync(halaqa.HalaqaId, halaqa.HalaqaName, period, from, to, excusedCounts));
        }

        return boards;
    }

    private async Task<LeaderboardDTO> BuildAsync(
        int halaqaId, string halaqaName, string period, DateOnly from, DateOnly to, bool excusedCounts)
    {
        var board = new LeaderboardDTO
        {
            HalaqaId = halaqaId,
            HalaqaName = halaqaName,
            Period = period,
            From = from,
            To = to
        };

        // أعضاء الحلقة الحاليون: من لم تنتهِ عضويته
        var members = await (from link in _context.HalaqaStudents.AsNoTracking()
                             where link.HalaqaId == halaqaId && link.EndDate == null
                             join student in _context.Students.AsNoTracking() on link.StudentId equals student.StudentId
                             where student.IsActive
                             join user in _context.Users.AsNoTracking() on student.UserId equals user.UserId
                             select new
                             {
                                 student.StudentId,
                                 Name = (user.FirstName + " " + (user.LastName ?? "")).Trim()
                             }).ToListAsync();

        board.EligibleStudents = members.Count;

        if (members.Count < MinStudents)
        {
            board.Notice = "تظهر القائمة في حلقة فيها 6 طلاب فأكثر.";
            return board;
        }

        var studentIds = members.Select(member => member.StudentId).ToList();

        var attendance = await _context.Attendances.AsNoTracking()
            .Where(record => record.HalaqaId == halaqaId
                && record.AttendanceDate >= from && record.AttendanceDate <= to)
            .Select(record => new { record.StudentId, record.AttendanceDate, record.Status })
            .ToListAsync();

        // أيام انعقاد الحلقة فعلاً، لا أيام التقويم: اليوم الذي لم يُسجَّل فيه شيء لم ينعقد.
        var sessionDays = attendance.Select(record => record.AttendanceDate).Distinct().Count();

        var attendedBy = attendance
            .Where(record => record.Status == 1 || record.Status == 3 || (excusedCounts && record.Status == 4))
            .GroupBy(record => record.StudentId)
            .ToDictionary(group => group.Key, group => group.Select(item => item.AttendanceDate).Distinct().Count());

        var records = await _context.MemorizationRecords.AsNoTracking()
            .Where(record => studentIds.Contains(record.StudentId)
                && record.RecordDate >= from && record.RecordDate <= to)
            .Select(record => new { record.StudentId, record.SurahNumber, record.FromAyah, record.ToAyah })
            .ToListAsync();

        var linesBy = new Dictionary<int, double>();
        foreach (var record in records)
        {
            var lines = QuranLines.LinesBetween(record.SurahNumber, record.FromAyah, record.SurahNumber, record.ToAyah);
            linesBy[record.StudentId] = linesBy.GetValueOrDefault(record.StudentId) + lines;
        }

        var maxLines = linesBy.Count > 0 ? linesBy.Values.Max() : 0;

        if (sessionDays == 0 && maxLines <= 0)
        {
            board.Notice = "لا نشاط مسجّل في هذه الفترة.";
            return board;
        }

        var scored = members.Select(member =>
        {
            var attended = attendedBy.GetValueOrDefault(member.StudentId);
            var lines = linesBy.GetValueOrDefault(member.StudentId);

            // كل عنصر يُطبَّع إلى 0..1 ثم يُوزَن: الحضور 40 والتسميع 60.
            var attendanceRatio = sessionDays > 0 ? (double)attended / sessionDays : 0;
            var pagesRatio = maxLines > 0 ? lines / maxLines : 0;

            return new LeaderboardEntryDTO
            {
                StudentId = member.StudentId,
                Name = member.Name,
                AttendedDays = attended,
                SessionDays = sessionDays,
                Pages = Math.Round(QuranLines.ToPages(lines), 1),
                Score = (int)Math.Round(attendanceRatio * 40 + pagesRatio * 60)
            };
        })
        .Where(entry => entry.Score > 0) // من لا نشاط له لا يُعرض في قائمة تميّز
        .OrderByDescending(entry => entry.Score)
        .ThenByDescending(entry => entry.Pages)
        .ThenBy(entry => entry.Name, StringComparer.Ordinal)
        .Take(TopCount)
        .ToList();

        for (var index = 0; index < scored.Count; index++)
            scored[index].Rank = index + 1;

        board.Top = scored;

        if (scored.Count == 0)
            board.Notice = "لا نشاط مسجّل في هذه الفترة.";

        return board;
    }
}
