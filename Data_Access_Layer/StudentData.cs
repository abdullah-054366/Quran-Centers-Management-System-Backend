// Data_Access_Layer/StudentData.cs
using Data_Access_Layer.Data;
using Data_Access_Layer.DTOs;
using Microsoft.EntityFrameworkCore;

namespace Data_Access_Layer
{
    public class StudentData
    {
        private readonly HalaqaDbContext _context;

        public StudentData(HalaqaDbContext context)
        {
            _context = context;
        }

        /// <summary>
        /// ينشئ حساب طالب وسجلّه وعضويته في الحلقة داخل معاملة واحدة.
        /// النطاق يُفرض هنا لا في المتحكّم: المعلّم في حلقته، ومسؤول المركز في مركزه.
        /// </summary>
        public async Task<StudentCreateResult> CreateStudent(StudentWriteDTO input, int? centerId, int? teacherId)
        {
            var email = input.Email.Trim().ToLowerInvariant();

            var halaqa = await _context.Halaqats.AsNoTracking()
                .FirstOrDefaultAsync(h => h.HalaqaId == input.HalaqaId);

            if (halaqa is null)
                return StudentCreateResult.Fail("الحلقة غير موجودة.");

            // لا نكشف للمعلّم وجود حلقة خارج نطاقه: نفس الرسالة في الحالتين.
            if (teacherId.HasValue && halaqa.TeacherId != teacherId.Value)
                return StudentCreateResult.Fail("الحلقة غير موجودة.");

            if (centerId.HasValue && halaqa.CenterId != centerId.Value)
                return StudentCreateResult.Fail("الحلقة غير موجودة.");

            if (!halaqa.IsActive)
                return StudentCreateResult.Fail("الحلقة موقوفة، فعّلها قبل إضافة طلاب إليها.");

            if (await _context.Users.AnyAsync(u => u.Email == email))
                return StudentCreateResult.Fail("البريد الإلكتروني مستخدم في حساب آخر.");

            var roleId = await _context.Roles
                .Where(role => role.RoleName.ToLower() == "student")
                .Select(role => (int?)role.RoleId)
                .FirstOrDefaultAsync();

            if (!roleId.HasValue)
                return StudentCreateResult.Fail("دور الطالب غير معرّف في النظام.");

            var today = DateOnly.FromDateTime(DateTime.UtcNow);

            await using var transaction = await _context.Database.BeginTransactionAsync();

            var user = new Models.User
            {
                RoleId = roleId.Value,
                CenterId = halaqa.CenterId,
                FirstName = input.FirstName.Trim(),
                LastName = input.LastName.Trim(),
                Email = email,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(input.Password),
                PhoneNumber = string.IsNullOrWhiteSpace(input.PhoneNumber) ? null : input.PhoneNumber.Trim(),
                IsActive = input.IsActive
            };

            var student = new Models.Student
            {
                User = user,
                CenterId = halaqa.CenterId,
                IsActive = input.IsActive,
                JoinedAt = today
            };

            _context.Students.Add(student);
            await _context.SaveChangesAsync();

            _context.HalaqaStudents.Add(new Models.HalaqaStudent
            {
                CenterId = halaqa.CenterId,
                HalaqaId = halaqa.HalaqaId,
                StudentId = student.StudentId,
                StartDate = today
            });
            await _context.SaveChangesAsync();

            await transaction.CommitAsync();

            return StudentCreateResult.Ok(new StudentDTO(
                student.StudentId, user.UserId, user.FirstName, user.LastName,
                user.Email, user.PhoneNumber, student.IsActive, student.JoinedAt));
        }

        public async Task<List<StudentDTO>> GetAllStudents(int? centerId = null, int? teacherId = null)
        {
            return await (from s in _context.Students.AsNoTracking()
                          join u in _context.Users.AsNoTracking() on s.UserId equals u.UserId
                          where (!centerId.HasValue || s.CenterId == centerId.Value)
                              && (!teacherId.HasValue || _context.HalaqaStudents.Any(membership =>
                                  membership.StudentId == s.StudentId
                                  && membership.EndDate == null
                                  && _context.Halaqats.Any(halaqa =>
                                      halaqa.HalaqaId == membership.HalaqaId
                                      && halaqa.CenterId == membership.CenterId
                                      && halaqa.IsActive
                                      && halaqa.TeacherId == teacherId.Value)))
                          orderby u.FirstName
                          // الحلقة الحالية إن وُجدت: الاسم لعرضه، والأيام لتهيئة الخطّة.
                          let membership = _context.HalaqaStudents.AsNoTracking()
                              .Where(link => link.StudentId == s.StudentId && link.EndDate == null)
                              .OrderByDescending(link => link.StartDate)
                              .FirstOrDefault()
                          let halaqa = membership == null
                              ? null
                              : _context.Halaqats.AsNoTracking().FirstOrDefault(h => h.HalaqaId == membership.HalaqaId)
                          select new StudentDTO(
                              s.StudentId, s.UserId, u.FirstName, u.LastName,
                              u.Email, u.PhoneNumber, s.IsActive, s.JoinedAt)
                          {
                              HalaqaId = halaqa == null ? null : halaqa.HalaqaId,
                              HalaqaName = halaqa == null ? null : halaqa.HalaqaName,
                              HalaqaDays = halaqa == null ? null : halaqa.Days
                          })
                         .ToListAsync();
        }



        public async Task<StudentDTO?> GetStudentById(
            int id,
            int? centerId = null,
            int? teacherId = null,
            int? studentId = null)
        {
            return await (
                from s in _context.Students.AsNoTracking()
                join u in _context.Users.AsNoTracking()
                    on s.UserId equals u.UserId
                where s.StudentId == id
                    && (!centerId.HasValue || s.CenterId == centerId.Value)
                    && (!studentId.HasValue || s.StudentId == studentId.Value)
                    && (!teacherId.HasValue || _context.HalaqaStudents.Any(membership =>
                        membership.StudentId == s.StudentId
                        && membership.EndDate == null
                        && _context.Halaqats.Any(halaqa =>
                            halaqa.HalaqaId == membership.HalaqaId
                            && halaqa.CenterId == membership.CenterId
                            && halaqa.IsActive
                            && halaqa.TeacherId == teacherId.Value)))
                let membership = _context.HalaqaStudents
                    .Where(m => m.StudentId == s.StudentId && m.EndDate == null)
                    .OrderByDescending(m => m.HalaqaStudentId)
                    .FirstOrDefault()
                let halaqa = membership == null
                    ? null
                    : _context.Halaqats.FirstOrDefault(h => h.HalaqaId == membership.HalaqaId)
                select new StudentDTO(
                    s.StudentId,
                    s.UserId,
                    u.FirstName,
                    u.LastName,
                    u.Email,
                    u.PhoneNumber,
                    s.IsActive,
                    s.JoinedAt
                )
                {
                    // أيام انعقاد الحلقة: يحتاجها حساب نسبة الحضور ومقدار الخطّة.
                    HalaqaId = halaqa == null ? null : halaqa.HalaqaId,
                    HalaqaName = halaqa == null ? null : halaqa.HalaqaName,
                    HalaqaDays = halaqa == null ? null : halaqa.Days,
                }
            ).FirstOrDefaultAsync();
        }












        public async Task<bool> DeleteStudent(int studentId, int? centerId = null)
        {
            var student = await _context.Students.FirstOrDefaultAsync(item =>
                item.StudentId == studentId
                && (!centerId.HasValue || item.CenterId == centerId.Value));
            if (student == null)
            {
                return false;
            }
            _context.Students.Remove(student);
            await _context.SaveChangesAsync();
            return true;
        }


    }
}
