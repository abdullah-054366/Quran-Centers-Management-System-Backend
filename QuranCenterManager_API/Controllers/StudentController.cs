using Business_Layer;
using Data_Access_Layer.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace QuranCenterManager_API.Controllers
{

    [ApiController]
    [Route("api/Students")]
    public class StudentController : Controller
    {

        private readonly StudentBusinessLayer _business;
        private readonly AuditBusinessLayer _audit;

        public StudentController(StudentBusinessLayer business, AuditBusinessLayer audit)
        {
            _business = business;
            _audit = audit;
        }
        // GET: StudentController

        [HttpGet("All", Name = "GetAllStudents")]
        [Authorize(Roles = "PlatformAdmin,Admin,CenterAdmin,Teacher")]
        public async Task<ActionResult> GetAllStudents()
        {
            if (!TryGetStudentScope(out var centerId, out var teacherId, out _))
                return Forbid();

            var StudentsList = await _business.GetAllStudents(centerId, teacherId);

            if(StudentsList == null)
            {
                return BadRequest();
            }

            return Ok(StudentsList);
        }

        [HttpGet("{id}", Name = "GetStudentById")]
        [Authorize(Roles = "PlatformAdmin,Admin,CenterAdmin,Teacher,Student")]
        public async Task<ActionResult> GetStudentById(int id)
        {
            if (id < 1)
                return BadRequest("Invalid student ID.");

            if (!TryGetStudentScope(out var centerId, out var teacherId, out var studentId))
                return Forbid();

            var Student = await _business.GetStudentById(id, centerId, teacherId, studentId);

            if (Student== null)
            {
                return NotFound();
            }

            return Ok(Student);
        }



        /// <summary>
        /// إضافة طالب: المعلّم في حلقته ومسؤول المركز في مركزه.
        /// مدير المنصّة خارج القائمة عمداً — بيانات الطلاب ملك المركز لا المنصّة.
        /// </summary>
        [HttpPost(Name = "CreateStudent")]
        [Authorize(Roles = "CenterAdmin,Teacher")]
        public async Task<ActionResult<StudentDTO>> CreateStudent([FromBody] StudentWriteDTO input)
        {
            if (input is null)
                return BadRequest("لا توجد بيانات.");

            if (string.IsNullOrWhiteSpace(input.FirstName))
                return BadRequest("اسم الطالب مطلوب.");

            if (string.IsNullOrWhiteSpace(input.Email))
                return BadRequest("البريد الإلكتروني مطلوب.");

            if (string.IsNullOrWhiteSpace(input.Password) || input.Password.Length < 8)
                return BadRequest("كلمة المرور لا تقل عن 8 أحرف.");

            if (input.HalaqaId < 1)
                return BadRequest("اختر الحلقة.");

            if (!TryGetStudentScope(out var centerId, out var teacherId, out _))
                return Forbid();

            var result = await _business.CreateStudent(input, centerId, teacherId);

            if (result.Student is null)
                return BadRequest(result.Error ?? "تعذّر إنشاء الطالب.");

            await this.LogAuditAsync(_audit, "student.create", "Student", result.Student.StudentId,
                $"{result.Student.FirstName} {result.Student.LastName}".Trim(),
                $"الحلقة: {input.HalaqaId}");

            return CreatedAtRoute("GetStudentById", new { id = result.Student.StudentId }, result.Student);
        }

        private bool TryGetStudentScope(out int? centerId, out int? teacherId, out int? studentId)
        {
            centerId = null;
            teacherId = null;
            studentId = null;

            if (User.IsInRole("PlatformAdmin") || User.IsInRole("Admin"))
                return true;

            if (User.IsInRole("CenterAdmin"))
            {
                if (!int.TryParse(User.FindFirst("centerId")?.Value, out var parsedCenterId)
                    || parsedCenterId < 1)
                    return false;

                centerId = parsedCenterId;
                return true;
            }

            if (User.IsInRole("Teacher"))
            {
                if (!int.TryParse(User.FindFirst("teacherId")?.Value, out var parsedTeacherId)
                    || parsedTeacherId < 1)
                    return false;

                teacherId = parsedTeacherId;
                return true;
            }

            if (User.IsInRole("Student"))
            {
                if (!int.TryParse(User.FindFirst("studentId")?.Value, out var parsedStudentId)
                    || parsedStudentId < 1)
                    return false;

                studentId = parsedStudentId;
                return true;
            }

            return false;
        }

        // GET: StudentController/Delete/5
        [HttpDelete("{id}" , Name = "DeleteStudent")]
        [Authorize(Roles = "PlatformAdmin,Admin,CenterAdmin")]
        public async Task<ActionResult> DeleteStudent(int id)
        {
            if (id < 1)
                return BadRequest("Invalid student ID.");

            if (!TryGetStudentScope(out var centerId, out _, out _))
                return Forbid();

            var result = await _business.DeleteStudent(id, centerId);
            if (!result)
            {
                return BadRequest();
            }
            return Ok();
        }




    }
}
