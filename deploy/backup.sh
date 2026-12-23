#!/usr/bin/env bash
# نسخة احتياطية من قاعدة البيانات (بتنحفظ 14 يوم). بيشغّلها cron كل يوم، و deploy-release.sh قبل كل تحديث.
set -euo pipefail
BACKUP_DIR="/var/backups/deliverytracker"
DB_NAME="delivery_tracker"
KEEP_DAYS=14

mkdir -p "$BACKUP_DIR"
FILE="${BACKUP_DIR}/${DB_NAME}-$(date +%Y-%m-%d_%H%M).sql.gz"

# root على نفس السيرفر بيدخل لـ MySQL بلا كلمة سر (auth_socket)
mysqldump --single-transaction --routines --default-character-set=utf8mb4 "$DB_NAME" | gzip > "$FILE"
chmod 600 "$FILE"

find "$BACKUP_DIR" -name "${DB_NAME}-*.sql.gz" -mtime +${KEEP_DAYS} -delete
echo "$(date '+%F %T') ✓ $FILE ($(du -h "$FILE" | cut -f1))"
