using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using Data_Access_Layer.Data;
using Data_Access_Layer.DTOs;
using Data_Access_Layer.Models;
using Microsoft.EntityFrameworkCore;

namespace Data_Access_Layer
{
    public enum PasswordChangeResult { Ok, WrongCurrent, NotFound }

    public class SettingsData
    {
        private readonly HalaqaDbContext _context;

        public SettingsData(HalaqaDbContext context)
        {
            _context = context;
        }

        // ───────── الحساب ─────────
        public Task<ProfileDTO?> GetProfile(int userId)
        {
            return _context.Users.AsNoTracking()
                .Where(u => u.UserId == userId)
                .Select(u => new ProfileDTO
                {
                    UserId = u.UserId,
                    FirstName = u.FirstName,
                    LastName = u.LastName,
                    Email = u.Email,
                    PhoneNumber = u.PhoneNumber,
                    RoleName = u.Role.RoleName,
                    CenterId = u.CenterId,
                    CenterName = u.Center != null ? u.Center.CenterName : null
                })
                .FirstOrDefaultAsync();
        }

        public async Task<ProfileDTO?> UpdateProfile(int userId, string firstName, string lastName, string? phone)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.UserId == userId);
            if (user is null) return null;

            user.FirstName = firstName;
            user.LastName = lastName;
            user.PhoneNumber = string.IsNullOrWhiteSpace(phone) ? null : phone;
            await _context.SaveChangesAsync();
            return await GetProfile(userId);
        }

        public async Task<PasswordChangeResult> ChangePassword(int userId, string current, string next)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.UserId == userId);
            if (user is null) return PasswordChangeResult.NotFound;

            if (string.IsNullOrWhiteSpace(user.PasswordHash) || !BCrypt.Net.BCrypt.Verify(current, user.PasswordHash))
                return PasswordChangeResult.WrongCurrent;

            user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(next);
            user.RefreshTokenHash = null;
            user.RefreshTokenExpiresAt = null;
            user.RefreshTokenRevokedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();
            return PasswordChangeResult.Ok;
        }

        public async Task<bool> LogoutAll(int userId)
        {
            var user = await _context.Users.FirstOrDefaultAsync(u => u.UserId == userId);
            if (user is null) return false;

            user.RefreshTokenHash = null;
            user.RefreshTokenExpiresAt = null;
            user.RefreshTokenRevokedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();
            return true;
        }

        // ───────── إعدادات المركز ─────────
        public async Task<CenterSettingsDTO?> GetCenterSettings(int centerId)
        {
            var center = await _context.Centers.AsNoTracking().FirstOrDefaultAsync(c => c.CenterId == centerId);
            if (center is null) return null;

            var s = await _context.CenterSettings.AsNoTracking().FirstOrDefaultAsync(x => x.CenterId == centerId)
                    ?? new CenterSetting { CenterId = centerId };

            return new CenterSettingsDTO
            {
                CenterId = center.CenterId,
                CenterName = center.CenterName,
                CenterCode = center.CenterCode,
                CodeEnabled = center.CodeEnabled,
                Phone = s.Phone,
                Address = s.Address,
                DefaultDays = s.DefaultDays,
                DefaultStartTime = s.DefaultStartTime,
                DefaultEndTime = s.DefaultEndTime,
                LateAfterMinutes = s.LateAfterMinutes,
                ExcusedCountsAsAttended = s.ExcusedCountsAsAttended,
                LeaderboardEnabled = s.LeaderboardEnabled,
                Calendar = Calendars.Contains(s.Calendar) ? s.Calendar : null,
                PlatformCalendar = (await GetPlatformSettings()).Calendar
            };
        }

        public async Task<CenterSettingsDTO?> UpdateCenterSettings(int centerId, CenterSettingsUpdateDTO input)
        {
            var center = await _context.Centers.FirstOrDefaultAsync(c => c.CenterId == centerId);
            if (center is null) return null;

            if (!string.IsNullOrWhiteSpace(input.CenterName))
                center.CenterName = input.CenterName.Trim();

            var s = await _context.CenterSettings.FirstOrDefaultAsync(x => x.CenterId == centerId);
            if (s is null)
            {
                s = new CenterSetting { CenterId = centerId };
                _context.CenterSettings.Add(s);
            }

            s.Phone = string.IsNullOrWhiteSpace(input.Phone) ? null : input.Phone.Trim();
            s.Address = string.IsNullOrWhiteSpace(input.Address) ? null : input.Address.Trim();
            s.DefaultDays = input.DefaultDays ?? s.DefaultDays;
            s.DefaultStartTime = input.DefaultStartTime ?? s.DefaultStartTime;
            s.DefaultEndTime = input.DefaultEndTime ?? s.DefaultEndTime;
            s.LateAfterMinutes = input.LateAfterMinutes;
            s.ExcusedCountsAsAttended = input.ExcusedCountsAsAttended;
            s.LeaderboardEnabled = input.LeaderboardEnabled;
            // غياب الحقل (عميل قديم) لا يمسح اختيار المركز.
            if (input.Calendar is not null)
                s.Calendar = Calendars.Contains(input.Calendar) ? input.Calendar : null;
            s.UpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);

            await _context.SaveChangesAsync();
            return await GetCenterSettings(centerId);
        }

        public async Task<bool> SetSelfRegistration(int centerId, bool enabled)
        {
            var center = await _context.Centers.FirstOrDefaultAsync(c => c.CenterId == centerId);
            if (center is null) return false;
            center.CodeEnabled = enabled;
            await _context.SaveChangesAsync();
            return true;
        }

        // ───────── إعدادات المنصّة ─────────

        private static readonly string[] Calendars = ["gregorian", "hijri"];

        public async Task<PlatformSettingsDTO> GetPlatformSettings()
        {
            var calendar = await _context.PlatformSettings.AsNoTracking()
                .Where(setting => setting.PlatformSettingId == 1)
                .Select(setting => setting.Calendar)
                .FirstOrDefaultAsync();

            return new PlatformSettingsDTO
            {
                Calendar = Calendars.Contains(calendar) ? calendar! : "gregorian"
            };
        }

        public async Task<PlatformSettingsDTO> GetEffectiveCalendar(int? centerId)
        {
            if (centerId is > 0)
            {
                var centerCalendar = await _context.CenterSettings.AsNoTracking()
                    .Where(setting => setting.CenterId == centerId.Value)
                    .Select(setting => setting.Calendar)
                    .FirstOrDefaultAsync();
                if (Calendars.Contains(centerCalendar))
                    return new PlatformSettingsDTO { Calendar = centerCalendar! };
            }
            return await GetPlatformSettings();
        }

        public async Task<PlatformSettingsDTO> UpdatePlatformSettings(PlatformSettingsDTO input)
        {
            var calendar = Calendars.Contains(input.Calendar) ? input.Calendar : "gregorian";

            var row = await _context.PlatformSettings.FirstOrDefaultAsync(s => s.PlatformSettingId == 1);
            if (row is null)
            {
                row = new Models.PlatformSetting { PlatformSettingId = 1 };
                _context.PlatformSettings.Add(row);
            }

            row.Calendar = calendar;
            // العمود timestamp بلا منطقة، وNpgsql يرفض Kind=Utc عليه.
            row.UpdatedAt = DateTime.SpecifyKind(DateTime.UtcNow, DateTimeKind.Unspecified);
            await _context.SaveChangesAsync();

            return new PlatformSettingsDTO { Calendar = calendar };
        }

        // ───────── حالة النظام ─────────
        public async Task<SystemStatusDTO> GetSystemStatus(string environmentName)
        {
            var status = new SystemStatusDTO
            {
                Version = Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "1.0",
                Environment = environmentName,
                ServerTimeUtc = DateTime.UtcNow,
                StartedAtUtc = Process.GetCurrentProcess().StartTime.ToUniversalTime()
            };

            ReadHostHealth(status);

            try
            {
                status.DatabaseOk = await _context.Database.CanConnectAsync();
                if (!status.DatabaseOk) return status;

                status.Users = await _context.Users.CountAsync();
                status.ActiveUsers = await _context.Users.CountAsync(u => u.IsActive);
                status.Centers = await _context.Centers.CountAsync();
                status.ActiveCenters = await _context.Centers.CountAsync(c => c.IsActive);
                status.Teachers = await _context.Teachers.CountAsync();
                status.Students = await _context.Students.CountAsync();
                status.Halaqat = await _context.Halaqats.CountAsync();
                status.MemorizationRecords = await _context.MemorizationRecords.CountAsync();
                status.AttendanceRecords = await _context.Attendances.CountAsync();

                try
                {
                    status.AuditEntries = await _context.AuditLogs.CountAsync();
                    status.LastAuditAt = await _context.AuditLogs.MaxAsync(a => (DateTime?)a.CreatedAt);
                }
                catch { /* جدول التدقيق قد لا يكون منشأً بعد */ }

                try
                {
                    status.DatabaseSizeBytes = await _context.Database
                        .SqlQueryRaw<long>("SELECT pg_database_size(current_database()) AS \"Value\"")
                        .FirstOrDefaultAsync();
                }
                catch { /* ليست PostgreSQL أو لا صلاحية */ }

                await ReadDatabaseHealthAsync(status);
            }
            catch
            {
                status.DatabaseOk = false;
            }

            return status;
        }

        /// <summary>
        /// صحّة النظام وحدها: قراءات الجهاز وقياسان خفيفان على القاعدة، بلا أي COUNT.
        /// تُستدعى دورياً من لوحة الرئيسية، فثمنها يجب أن يبقى شبه معدوم مهما كبرت الجداول.
        /// </summary>
        public async Task<SystemStatusDTO> GetSystemHealth()
        {
            var status = new SystemStatusDTO
            {
                ServerTimeUtc = DateTime.UtcNow,
                StartedAtUtc = Process.GetCurrentProcess().StartTime.ToUniversalTime()
            };

            ReadHostHealth(status);

            try
            {
                status.DatabaseOk = await _context.Database.CanConnectAsync();
                if (status.DatabaseOk) await ReadDatabaseHealthAsync(status);
            }
            catch
            {
                status.DatabaseOk = false;
            }

            return status;
        }

        /// <summary>زمن الاستجابة وعدد الاتصالات؛ استعلامات ثابتة الكلفة لا تمسح جدولاً.</summary>
        private async Task ReadDatabaseHealthAsync(SystemStatusDTO status)
        {
            try
            {
                var watch = Stopwatch.StartNew();
                await _context.Database.SqlQueryRaw<int>("SELECT 1 AS \"Value\"").FirstOrDefaultAsync();
                watch.Stop();
                status.DatabaseLatencyMs = (int)watch.ElapsedMilliseconds;
            }
            catch { /* القياس وحده فشل؛ لا يُبطل بقية الحالة */ }

            try
            {
                status.DatabaseConnections = await _context.Database
                    .SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM pg_stat_activity WHERE datname = current_database()")
                    .FirstOrDefaultAsync();

                status.DatabaseMaxConnections = await _context.Database
                    .SqlQueryRaw<int>("SELECT setting::int AS \"Value\" FROM pg_settings WHERE name = 'max_connections'")
                    .FirstOrDefaultAsync();
            }
            catch { /* ليست PostgreSQL أو لا صلاحية */ }
        }

        /// <summary>
        /// قراءات صحّة الجهاز. داخل Docker يعرض /proc أرقام المضيف لا الحاوية،
        /// وهذا هو المطلوب للإجابة عن «هل الخادم مضغوط». كل قراءة مستقلة:
        /// فشل إحداها يترك حقلها null ولا يُسقط البقية.
        /// </summary>
        private static void ReadHostHealth(SystemStatusDTO status)
        {
            status.ProcessorCount = Environment.ProcessorCount;

            try
            {
                status.ApiMemoryBytes = Process.GetCurrentProcess().WorkingSet64;
            }
            catch { /* غير متاح */ }

            try
            {
                // "0.52 0.58 0.59 1/345 12345" — لينكس فقط
                if (File.Exists("/proc/loadavg"))
                {
                    var parts = File.ReadAllText("/proc/loadavg").Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 3)
                    {
                        status.LoadAverage1 = ParseDouble(parts[0]);
                        status.LoadAverage5 = ParseDouble(parts[1]);
                        status.LoadAverage15 = ParseDouble(parts[2]);
                    }
                }
            }
            catch { /* غير متاح */ }

            try
            {
                // "MemTotal:  16318236 kB" — MemAvailable أدقّ من MemFree لأنها
                // تحسب ما يمكن استرجاعه من الذاكرة المؤقتة.
                if (File.Exists("/proc/meminfo"))
                {
                    foreach (var line in File.ReadLines("/proc/meminfo"))
                    {
                        if (line.StartsWith("MemTotal:", StringComparison.Ordinal))
                            status.HostMemoryTotalBytes = ParseMemInfoBytes(line);
                        else if (line.StartsWith("MemAvailable:", StringComparison.Ordinal))
                            status.HostMemoryAvailableBytes = ParseMemInfoBytes(line);

                        if (status.HostMemoryTotalBytes.HasValue && status.HostMemoryAvailableBytes.HasValue)
                            break;
                    }
                }
            }
            catch { /* غير متاح */ }

            try
            {
                var root = Path.GetPathRoot(AppContext.BaseDirectory);
                if (!string.IsNullOrEmpty(root))
                {
                    var drive = new DriveInfo(root);
                    if (drive.IsReady)
                    {
                        status.DiskTotalBytes = drive.TotalSize;
                        status.DiskFreeBytes = drive.AvailableFreeSpace;
                    }
                }
            }
            catch { /* غير متاح */ }
        }

        private static double? ParseDouble(string text) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;

        private static long? ParseMemInfoBytes(string line)
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length >= 2 && long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var kb)
                ? kb * 1024
                : null;
        }
    }
}
