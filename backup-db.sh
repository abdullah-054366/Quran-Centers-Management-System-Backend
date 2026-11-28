#!/usr/bin/env bash
# نسخ احتياطي لقاعدة halaqa_db من حاوية Docker إلى مجلد backups/
# يعمل يدوياً أو تلقائياً كل ليلة عبر cron — انظر setup-backup-cron.sh
set -euo pipefail

# مجلد السكربت نفسه، حتى يعمل من cron أياً كان مجلد التشغيل
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
BACKUP_DIR="${BACKUP_DIR:-$SCRIPT_DIR/backups}"
KEEP="${KEEP:-14}"                        # عدد النسخ المحفوظة
CONTAINER="${CONTAINER:-halaqa-postgres}"
DB_USER="${DB_USER:-halaqa_admin}"
DB_NAME="${DB_NAME:-halaqa_db}"

log() { echo "[$(date '+%F %T')] $*"; }

mkdir -p "$BACKUP_DIR"
STAMP="$(date +%Y%m%d_%H%M%S)"
TMP="$BACKUP_DIR/.halaqa_db_${STAMP}.part"
FILE="$BACKUP_DIR/halaqa_db_${STAMP}.sql.gz"

# نكتب إلى ملف مؤقّت أوّلاً: لو فشل pg_dump في منتصفه لا تبقى نسخة ناقصة
if ! docker exec "$CONTAINER" pg_dump -U "$DB_USER" -d "$DB_NAME" | gzip -9 > "$TMP"; then
  rm -f "$TMP"
  log "فشل النسخ الاحتياطي (pg_dump)"
  exit 1
fi

# تحقّق أن النسخة ليست فارغة — فشل صامت يُنتج ملفاً صغيراً
SIZE="$(stat -c %s "$TMP")"
if [ "$SIZE" -lt 1024 ]; then
  rm -f "$TMP"
  log "فشل: حجم النسخة $SIZE بايت فقط — غير صحيحة"
  exit 1
fi

mv "$TMP" "$FILE"
log "تم: $FILE ($(du -h "$FILE" | cut -f1))"

# تدوير: احتفظ بأحدث KEEP نسخة واحذف ما قبلها
ls -1t "$BACKUP_DIR"/halaqa_db_*.sql* 2>/dev/null | tail -n +$((KEEP + 1)) | while read -r old; do
  rm -f "$old"
  log "حُذفت نسخة قديمة: $(basename "$old")"
done

# نسخة خارج الخادم (اختياري) — فعّلها بضبط BACKUP_REMOTE
# مثال: BACKUP_REMOTE="user@backup-host:/backups/halaqa"
if [ -n "${BACKUP_REMOTE:-}" ]; then
  if scp -q -o BatchMode=yes "$FILE" "$BACKUP_REMOTE/"; then
    log "نُسخت خارج الخادم: $BACKUP_REMOTE"
  else
    log "تحذير: فشل النسخ خارج الخادم — النسخة المحلية سليمة"
  fi
fi
