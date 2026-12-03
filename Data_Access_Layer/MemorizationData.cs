using Data_Access_Layer.Data;
using Data_Access_Layer.DTOs;
using Data_Access_Layer.Models;
using Microsoft.EntityFrameworkCore;

namespace Data_Access_Layer
{
    public class MemorizationData
    {
        private readonly HalaqaDbContext _context;

        public MemorizationData(HalaqaDbContext context)
        {
            _context = context;
        }

        public async Task<List<MemorizationStudentDTO>> GetStudentsForTeacher(int teacherId)
        {
            var teacherCenterId = await _context.Teachers
                .AsNoTracking()
                .Where(teacher => teacher.TeacherId == teacherId && teacher.IsActive)
                .Select(teacher => (int?)teacher.CenterId)
                .FirstOrDefaultAsync();

            if (!teacherCenterId.HasValue)
                return new List<MemorizationStudentDTO>();

            return await _context.HalaqaStudents
                .AsNoTracking()
                .Where(membership => membership.EndDate == null
                    && membership.CenterId == teacherCenterId.Value
                    && membership.Student.IsActive
                    && membership.Student.CenterId == teacherCenterId.Value
                    && membership.Halaqa.IsActive
                    && membership.Halaqa.CenterId == teacherCenterId.Value
                    && membership.Halaqa.TeacherId == teacherId)
                .Select(membership => new MemorizationStudentDTO
                {
                    StudentId = membership.StudentId,
                    StudentName = membership.Student.User.FirstName + " " + membership.Student.User.LastName,
                    HalaqaName = membership.Halaqa.HalaqaName
                })
                .OrderBy(student => student.StudentName)
                .ToListAsync();
        }

        public async Task<List<MemorizationRecordDTO>> GetMemorizationRecords(
            int? centerId = null,
            int? teacherId = null,
            int? studentId = null,
            DateOnly? fromDate = null,
            DateOnly? toDate = null)
        {
            // بلا فلاتر تاريخ: آخر 200 سجل فقط. مع فلاتر التاريخ: حد أمان أكبر.
            var hasFilters = fromDate.HasValue || toDate.HasValue;
            var limit = hasFilters ? 5000 : 200;

            return await _context.MemorizationRecords
                .AsNoTracking()
                .Where(record => (!centerId.HasValue || record.CenterId == centerId.Value)
                    && (!teacherId.HasValue || _context.HalaqaStudents.Any(membership =>
                        membership.StudentId == record.StudentId
                        && membership.EndDate == null
                        && membership.CenterId == record.CenterId
                        && membership.Halaqa.IsActive
                        && membership.Halaqa.TeacherId == teacherId.Value))
                    && (!studentId.HasValue || record.StudentId == studentId.Value)
                    && (!fromDate.HasValue || record.RecordDate >= fromDate.Value)
                    && (!toDate.HasValue || record.RecordDate <= toDate.Value))
                .OrderByDescending(record => record.RecordDate)
                .ThenByDescending(record => record.CreatedAt)
                .Take(limit)
                .Select(record => new MemorizationRecordDTO
                {
                    MemorizationRecordId = record.MemorizationRecordId,
                    StudentId = record.StudentId,
                    StudentName = record.Student.User.FirstName + " " + record.Student.User.LastName,
                    TeacherName = record.Teacher.User.FirstName + " " + record.Teacher.User.LastName,
                    Type = record.Type,
                    SurahNumber = record.SurahNumber,
                    FromAyah = record.FromAyah,
                    ToAyah = record.ToAyah,
                    RecordDate = record.RecordDate,
                    Notes = record.Notes,
                    SessionId = record.SessionId
                })
                .ToListAsync();
        }

        private const int StudentLockNamespace = 7301;

        // حالات الحضور: 1 حاضر، 2 غائب، 3 متأخر، 4 مستأذن.
        private const short PresentStatus = 1;
        private const short AbsentStatus = 2;
        private const short LateStatus = 3;
        private const short ExcusedStatus = 4;

        // عدد الجلسات = جلسات SessionId المختلفة + كل سجل قديم بلا SessionId (يُحسب جلسة مستقلة).
        private static int CountSessions(IEnumerable<Guid?> sessionIds)
        {
            var list = sessionIds.ToList();
            return list.Where(id => id.HasValue).Select(id => id!.Value).Distinct().Count()
                + list.Count(id => !id.HasValue);
        }

        private async Task<List<int>> GetAllowedStudentIds(int teacherId, int centerId, List<int> studentIds)
        {
            return await _context.HalaqaStudents
                .AsNoTracking()
                .Where(membership => studentIds.Contains(membership.StudentId)
                    && membership.EndDate == null
                    && membership.CenterId == centerId
                    && membership.Student.IsActive
                    && membership.Student.CenterId == centerId
                    && membership.Halaqa.IsActive
                    && membership.Halaqa.CenterId == centerId
                    && membership.Halaqa.TeacherId == teacherId)
                .Select(membership => membership.StudentId)
                .Distinct()
                .ToListAsync();
        }

        public async Task<MemorizationDailyUsageDTO?> GetDailyUsage(int teacherId, int studentId, DateOnly date)
        {
            var centerId = await _context.Teachers
                .AsNoTracking()
                .Where(teacher => teacher.TeacherId == teacherId && teacher.IsActive)
                .Select(teacher => (int?)teacher.CenterId)
                .FirstOrDefaultAsync();

            if (!centerId.HasValue)
                return null;

            var allowed = await GetAllowedStudentIds(teacherId, centerId.Value, new List<int> { studentId });
            if (!allowed.Contains(studentId))
                return null;

            var rows = await _context.MemorizationRecords
                .AsNoTracking()
                .Where(record => record.StudentId == studentId && record.RecordDate == date)
                .Select(record => new { record.Type, record.SessionId })
                .ToListAsync();

            return new MemorizationDailyUsageDTO
            {
                StudentId = studentId,
                Date = date.ToString("yyyy-MM-dd"),
                MemorizationCount = CountSessions(rows.Where(r => r.Type == MemorizationRules.TypeMemorization).Select(r => r.SessionId)),
                ReviewCount = CountSessions(rows.Where(r => r.Type == MemorizationRules.TypeReview).Select(r => r.SessionId)),
                MemorizationLimit = MemorizationRules.MaxMemorizationPerDay,
                ReviewLimit = MemorizationRules.MaxReviewPerDay
            };
        }

        /// <summary>
        /// بوّابة الحضور: لا حفظ ولا مراجعة إلا لطالب حضوره مسجَّل حاضراً أو متأخراً
        /// في تاريخ التسجيل. يُرجع رسالة المنع، وإلا null.
        /// </summary>
        private async Task<string?> FindAttendanceConflictAsync(List<MemorizationRecordWriteDTO> records)
        {
            var pairs = records
                .Select(record => new { record.StudentId, record.RecordDate })
                .Distinct()
                .ToList();

            if (pairs.Count == 0) return null;

            var studentIds = pairs.Select(pair => pair.StudentId).Distinct().ToList();
            var dates = pairs.Select(pair => pair.RecordDate).Distinct().ToList();

            // كل حضور مسجَّل لهذه الأزواج، لا الغياب وحده: غياب غير مسجَّل يمنع أيضاً.
            var attendance = await _context.Attendances.AsNoTracking()
                .Where(record => studentIds.Contains(record.StudentId) && dates.Contains(record.AttendanceDate))
                .Select(record => new { record.StudentId, record.AttendanceDate, record.Status })
                .ToListAsync();

            foreach (var pair in pairs)
            {
                var day = attendance
                    .Where(record => record.StudentId == pair.StudentId && record.AttendanceDate == pair.RecordDate)
                    .ToList();

                if (day.Count == 0)
                {
                    return $"لم يُسجَّل حضور الطالب في {pair.RecordDate:yyyy-MM-dd}، فلا يمكن تسجيل حفظ أو مراجعة له. سجّل الحضور أولاً.";
                }

                // حاضر أو متأخر يكفي؛ ما عدا ذلك منع.
                if (day.Any(record => record.Status == PresentStatus || record.Status == LateStatus)) continue;

                var blocking = day[0].Status;
                var state = blocking == ExcusedStatus ? "مستأذن" : blocking == AbsentStatus ? "غائب" : "غير حاضر";
                return $"الطالب مسجَّل {state} في {pair.RecordDate:yyyy-MM-dd}، فلا يمكن تسجيل حفظ أو مراجعة له. صحّح الحضور أولاً إن كان حاضراً.";
            }

            return null;
        }

        public async Task<MemorizationSaveResult> SaveMemorizationRecords(
            List<MemorizationRecordWriteDTO> records,
            int teacherId,
            int userId)
        {
            var notAllowed = new MemorizationSaveResult
            {
                Status = MemorizationSaveStatus.NotAllowed,
                Message = "الطالب لا يتبع حلقة نشطة مرتبطة بحسابك."
            };

            var teacher = await _context.Teachers
                .AsNoTracking()
                .Where(item => item.TeacherId == teacherId
                    && item.UserId == userId
                    && item.IsActive)
                .Select(item => new { item.TeacherId, item.CenterId })
                .FirstOrDefaultAsync();

            if (teacher == null)
                return notAllowed;

            var studentIds = records.Select(record => record.StudentId).Distinct().OrderBy(id => id).ToList();
            var allowedStudentIds = await GetAllowedStudentIds(teacherId, teacher.CenterId, studentIds);

            if (studentIds.Any(studentId => !allowedStudentIds.Contains(studentId)))
                return notAllowed;

            // طالب سُجِّل غائباً أو مستأذناً في ذلك اليوم لم يكن حاضراً ليُسمّع:
            // التسجيل له خطأ إدخال غالباً (اختيار اسم قريب من اسم آخر).
            // الغياب غير المسجَّل أصلاً لا يمنع، فلا نُلزم المعلّم بالحضور أولاً.
            var blocked = await FindAttendanceConflictAsync(records);
            if (blocked is not null)
            {
                return new MemorizationSaveResult
                {
                    Status = MemorizationSaveStatus.NotAllowed,
                    Message = blocked
                };
            }

            await using var transaction = await _context.Database.BeginTransactionAsync();

            // قفل لكل طالب حتى نهاية المعاملة: يمنع طلبين متزامنين من تجاوز الحد معاً.
            // الترتيب التصاعدي يمنع التعارض (deadlock) بين طلبين على طلاب متشابهين.
            foreach (var studentId in studentIds)
            {
                await _context.Database.ExecuteSqlRawAsync(
                    "SELECT pg_advisory_xact_lock({0}, {1})", StudentLockNamespace, studentId);
            }

            // جلسة واردة بمعرّف محفوظ = تعديل لا تكرار: المعلّم يصحّح ما سجّله فتُستبدل
            // صفوفها. والشرط أن تكون صفوفها القديمة لنفس (الطالب، التاريخ، النوع) الوارد
            // وداخل مركز المعلّم؛ وإلا فالمعرّف يخصّ تسجيلاً آخر فنرفض.
            // وإعادة إرسال الجلسة نفسها بلا تغيير (نقر مزدوج) تصير بلا أثر لا خطأً.
            var incomingSessionIds = records
                .Where(record => record.SessionId.HasValue)
                .Select(record => record.SessionId!.Value)
                .Distinct()
                .ToList();

            var replacedRows = new List<MemorizationRecord>();

            if (incomingSessionIds.Count > 0)
            {
                replacedRows = await _context.MemorizationRecords
                    .Where(record => record.SessionId != null && incomingSessionIds.Contains(record.SessionId.Value))
                    .ToListAsync();

                var incomingKeys = records
                    .Where(record => record.SessionId.HasValue)
                    .GroupBy(record => record.SessionId!.Value)
                    .ToDictionary(
                        group => group.Key,
                        group => (
                            StudentId: group.First().StudentId,
                            RecordDate: group.First().RecordDate,
                            Type: group.First().Type));

                foreach (var row in replacedRows)
                {
                    if (row.CenterId != teacher.CenterId
                        || !incomingKeys.TryGetValue(row.SessionId!.Value, out var owner)
                        || row.StudentId != owner.StudentId
                        || row.RecordDate != owner.RecordDate
                        || row.Type != owner.Type)
                    {
                        return new MemorizationSaveResult
                        {
                            Status = MemorizationSaveStatus.DuplicateSession,
                            Message = "معرّف الجلسة مستخدم لتسجيل آخر."
                        };
                    }
                }
            }

            var replacedSessionIds = replacedRows
                .Where(row => row.SessionId.HasValue)
                .Select(row => row.SessionId!.Value)
                .ToHashSet();

            // فحص الحد اليومي لكل (طالب، تاريخ، نوع) مقابل ما هو محفوظ فعلاً في قاعدة البيانات.
            var groups = records
                .GroupBy(record => new { record.StudentId, record.RecordDate, record.Type })
                .ToList();

            foreach (var group in groups)
            {
                var key = group.Key;
                var existing = await _context.MemorizationRecords
                    .AsNoTracking()
                    .Where(record => record.StudentId == key.StudentId
                        && record.RecordDate == key.RecordDate
                        && record.Type == key.Type)
                    .Select(record => record.SessionId)
                    .ToListAsync();

                // الجلسة المستبدلة لا تُحتسب مرّتين: ستُحذف قبل الإدخال في المعاملة نفسها.
                var remaining = existing
                    .Where(id => !(id.HasValue && replacedSessionIds.Contains(id.Value)))
                    .ToList();

                var incomingSessions = CountSessions(group.Select(record => record.SessionId));

                if (CountSessions(remaining) + incomingSessions > MemorizationRules.MaxPerDay(key.Type))
                {
                    return new MemorizationSaveResult
                    {
                        Status = MemorizationSaveStatus.LimitReached,
                        Message = MemorizationRules.LimitMessage(key.Type)
                    };
                }
            }

            var entities = records.Select(record => new MemorizationRecord
            {
                CenterId = teacher.CenterId,
                StudentId = record.StudentId,
                TeacherId = teacher.TeacherId,
                Type = record.Type,
                SurahNumber = record.SurahNumber,
                FromAyah = record.FromAyah,
                ToAyah = record.ToAyah,
                RecordDate = record.RecordDate,
                Notes = record.Notes,
                CreatedByUserId = userId,
                Source = MemorizationRules.SourceManual,
                SessionId = record.SessionId
            }).ToList();

            // الحذف قبل الإدخال صريحاً وفي المعاملة نفسها: استبدال ذرّي لا يترك فراغاً.
            if (replacedRows.Count > 0)
            {
                _context.MemorizationRecords.RemoveRange(replacedRows);
                await _context.SaveChangesAsync();
            }

            await _context.MemorizationRecords.AddRangeAsync(entities);
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return new MemorizationSaveResult
            {
                Status = MemorizationSaveStatus.Saved,
                SavedCount = entities.Count
            };
        }
    }
}
