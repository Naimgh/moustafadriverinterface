#!/usr/bin/env bash
# =====================================================================
#  تجهيز سيرفر Ubuntu 24.04 جديد لتطبيق متابعة الطلبيات (مرّة وحدة)
#
#  الاستعمال (على السيرفر، كـ root):
#     bash setup-server.sh orders.example.com you@example.com
#
#  - الدومين لازم يكون موجّه (A record) على IP السيرفر قبل، حتى ينعمل HTTPS.
#    إذا لسا مش موجّه: شغّل السكربت عادي، وبعدين أعد شغّلو بس يصير موجّه.
#  - فيك تعيد تشغيلو بأمان: ما بيغيّر كلمة سر قاعدة البيانات إذا كانت معمولة.
# =====================================================================
set -euo pipefail

DOMAIN="${1:-}"
EMAIL="${2:-}"

APP_NAME="deliverytracker"
APP_DIR="/opt/${APP_NAME}"
DATA_DIR="/var/lib/${APP_NAME}"
BACKUP_DIR="/var/backups/${APP_NAME}"
ENV_DIR="/etc/${APP_NAME}"
ENV_FILE="${ENV_DIR}/env"
DB_NAME="delivery_tracker"
DB_USER="delivery_app"
SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

say() { echo -e "\n\033[1;34m==> $*\033[0m"; }

if [[ $EUID -ne 0 ]]; then
  echo "شغّل السكربت كـ root (أو بـ sudo)." >&2
  exit 1
fi

say "تحديث النظام وتنزيل البرامج (nginx, MySQL, certbot, ...)"
export DEBIAN_FRONTEND=noninteractive
apt-get update -y
apt-get upgrade -y
apt-get install -y nginx mysql-server certbot python3-certbot-nginx ufw \
  unattended-upgrades libicu74 fonts-dejavu-core tzdata openssl

say "الساعة على توقيت بيروت (للنسخ الاحتياطي والسجلات)"
timedatectl set-timezone Asia/Beirut || true

say "تحديثات أمان تلقائية"
dpkg-reconfigure -f noninteractive unattended-upgrades || true

say "Swap (ذاكرة احتياطية) إذا الـ RAM صغيرة"
if ! swapon --show | grep -q '/swapfile'; then
  fallocate -l 2G /swapfile && chmod 600 /swapfile && mkswap /swapfile && swapon /swapfile
  grep -q '^/swapfile' /etc/fstab || echo '/swapfile none swap sw 0 0' >> /etc/fstab
fi

say "الجدار الناري: بس SSH و HTTP و HTTPS"
ufw allow OpenSSH
ufw allow 'Nginx Full'
ufw --force enable

say "مستخدم النظام والفولدرات"
id -u "$APP_NAME" &>/dev/null || useradd --system --home "$APP_DIR" --shell /usr/sbin/nologin "$APP_NAME"
mkdir -p "$APP_DIR/app" "$DATA_DIR/keys" "$BACKUP_DIR" "$ENV_DIR"
chown -R "$APP_NAME:$APP_NAME" "$APP_DIR" "$DATA_DIR"
chmod 700 "$DATA_DIR/keys"
chmod 700 "$BACKUP_DIR"

say "قاعدة البيانات MySQL"
systemctl enable --now mysql
if [[ ! -f "$ENV_FILE" ]]; then
  DB_PASS="$(openssl rand -base64 48 | tr -dc 'A-Za-z0-9' | head -c 28)"
  mysql <<SQL
CREATE DATABASE IF NOT EXISTS \`${DB_NAME}\` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
CREATE USER IF NOT EXISTS '${DB_USER}'@'localhost' IDENTIFIED BY '${DB_PASS}';
ALTER USER '${DB_USER}'@'localhost' IDENTIFIED BY '${DB_PASS}';
GRANT ALL PRIVILEGES ON \`${DB_NAME}\`.* TO '${DB_USER}'@'localhost';
FLUSH PRIVILEGES;
SQL

  # الإعدادات السرّية بملف بس root بيقراه (مش بالكود)
  umask 077
  cat > "$ENV_FILE" <<ENV
ASPNETCORE_ENVIRONMENT=Production
ASPNETCORE_URLS=http://127.0.0.1:5000
ConnectionStrings__Default=Server=localhost;Port=3306;Database=${DB_NAME};User=${DB_USER};Password=${DB_PASS};
Database__MigrateOnStartup=true
DataProtection__KeysPath=${DATA_DIR}/keys
ReverseProxy__Enabled=true
ENV
  chmod 600 "$ENV_FILE"
  echo "انعملت قاعدة البيانات. كلمة السر محفوظة بـ $ENV_FILE"
else
  echo "الإعدادات موجودة من قبل ($ENV_FILE)، ما غيّرنا شي."
fi

say "سكربتات التحديث والنسخ الاحتياطي"
install -m 750 "$SCRIPT_DIR/deploy-release.sh" "$APP_DIR/deploy-release.sh"
install -m 750 "$SCRIPT_DIR/backup.sh" "$APP_DIR/backup.sh"
cat > /etc/cron.d/${APP_NAME}-backup <<CRON
# نسخة احتياطية من قاعدة البيانات كل يوم الساعة 3 الصبح (بتوقيت بيروت)
0 3 * * * root ${APP_DIR}/backup.sh >> /var/log/${APP_NAME}-backup.log 2>&1
CRON

say "خدمة التطبيق (بتشتغل لحالها وبترجع إذا وقعت أو إذا انعمل restart للسيرفر)"
install -m 644 "$SCRIPT_DIR/deliverytracker.service" /etc/systemd/system/${APP_NAME}.service
systemctl daemon-reload
systemctl enable ${APP_NAME}

say "nginx"
SERVER_NAME="${DOMAIN:-_}"
sed "s/__DOMAIN__/${SERVER_NAME}/g" "$SCRIPT_DIR/nginx-site.conf" > /etc/nginx/sites-available/${APP_NAME}
ln -sf /etc/nginx/sites-available/${APP_NAME} /etc/nginx/sites-enabled/${APP_NAME}
rm -f /etc/nginx/sites-enabled/default
nginx -t
systemctl reload nginx

if [[ -n "$DOMAIN" && -n "$EMAIL" ]]; then
  say "شهادة HTTPS مجانية (Let's Encrypt) لـ $DOMAIN"
  if certbot --nginx -d "$DOMAIN" --redirect --agree-tos -m "$EMAIL" --non-interactive; then
    echo "HTTPS جاهز. التجديد تلقائي."
  else
    echo "ما زبط HTTPS. تأكّد إنو الدومين $DOMAIN موجّه على IP هالسيرفر، واستنّى شوي، وأعد شغّل السكربت." >&2
  fi
else
  echo "ما في دومين: التطبيق رح يشتغل على http://IP-السيرفر بس (بلا HTTPS). لمّا يصير عندك دومين أعد شغّل السكربت معو."
fi

say "خلص تجهيز السيرفر ✓"
echo "الخطوة الجاية: من الكمبيوتر عندك شغّل deploy\\publish.ps1 لترفع التطبيق."
