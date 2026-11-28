#!/usr/bin/env bash
# يُشغَّل مرّة واحدة على الخادم: يجدول نسخة احتياطية كل ليلة 3:00 فجراً.
# إعادة تشغيله آمنة — يستبدل المهمة القديمة ولا يكرّرها.
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
BACKUP_SCRIPT="$SCRIPT_DIR/backup-db.sh"
LOG_FILE="$SCRIPT_DIR/backups/backup.log"

if [ ! -f "$BACKUP_SCRIPT" ]; then
  echo "لم يُعثر على backup-db.sh في $SCRIPT_DIR"
  exit 1
fi

chmod +x "$BACKUP_SCRIPT"
mkdir -p "$SCRIPT_DIR/backups"

# لتشغيل نسخة خارج الخادم أضف قبل المسار:  BACKUP_REMOTE=user@host:/path
CRON_LINE="0 3 * * * $BACKUP_SCRIPT >> $LOG_FILE 2>&1"

TMP="$(mktemp)"
crontab -l 2>/dev/null | grep -v 'backup-db.sh' > "$TMP" || true
echo "$CRON_LINE" >> "$TMP"
crontab "$TMP"
rm -f "$TMP"

echo "تمّت الجدولة. المهام الحالية:"
crontab -l | grep 'backup-db.sh'
echo
echo "السجل: $LOG_FILE"
echo "للتجربة فوراً:  $BACKUP_SCRIPT"
