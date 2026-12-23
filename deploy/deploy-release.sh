#!/usr/bin/env bash
# =====================================================================
#  تنزيل نسخة جديدة من التطبيق (بيشغّلو publish.ps1 لحالو)
#     /opt/deliverytracker/deploy-release.sh /tmp/deliverytracker-release.tar.gz
#  1) نسخة احتياطية من قاعدة البيانات أوّل (قبل أي Migration)
#  2) بيوقّف التطبيق، بيبدّل الملفات، وبيرجّع يشغّلو
# =====================================================================
set -euo pipefail

ARCHIVE="${1:?اعطيني مكان ملف الـ tar.gz}"
APP_NAME="deliverytracker"
APP_DIR="/opt/${APP_NAME}"
NEW_DIR="${APP_DIR}/app.new"
OLD_DIR="${APP_DIR}/app.previous"

echo "==> نسخة احتياطية قبل التحديث"
"${APP_DIR}/backup.sh" || echo "تنبيه: النسخة الاحتياطية ما زبطت (يمكن أوّل مرّة وقاعدة البيانات فاضية)."

echo "==> فكّ النسخة الجديدة"
rm -rf "$NEW_DIR"
mkdir -p "$NEW_DIR"
tar -xzf "$ARCHIVE" -C "$NEW_DIR"
chmod +x "$NEW_DIR/DeliveryTracker.Web"

echo "==> تبديل الملفات"
systemctl stop "$APP_NAME" || true
rm -rf "$OLD_DIR"
[[ -d "${APP_DIR}/app" ]] && mv "${APP_DIR}/app" "$OLD_DIR"
mv "$NEW_DIR" "${APP_DIR}/app"
chown -R "$APP_NAME:$APP_NAME" "${APP_DIR}/app"

echo "==> تشغيل"
systemctl start "$APP_NAME"
sleep 5
if systemctl is-active --quiet "$APP_NAME"; then
  echo "✓ التطبيق شغّال بالنسخة الجديدة."
  rm -f "$ARCHIVE"
else
  echo "✗ التطبيق ما اشتغل. آخر سطور السجل:" >&2
  journalctl -u "$APP_NAME" -n 40 --no-pager >&2
  echo "للرجوع للنسخة القديمة:  systemctl stop $APP_NAME && rm -rf ${APP_DIR}/app && mv $OLD_DIR ${APP_DIR}/app && systemctl start $APP_NAME" >&2
  exit 1
fi
