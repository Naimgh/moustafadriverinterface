# رفع التطبيق على سيرفر Live (خطوة بخطوة)

الخطة: سيرفر Linux صغير عند **Hetzner** (Ubuntu 24.04)، عليه:

- **التطبيق** (بيشتغل لحالو، وبيرجع إذا وقع أو انعمل restart للسيرفر)
- **MySQL** (قاعدة البيانات على نفس السيرفر)
- **nginx** + شهادة **HTTPS مجانية** (Let's Encrypt، بتتجدّد لحالها)
- **نسخة احتياطية يومية** لقاعدة البيانات (بتنحفظ 14 يوم) + نسخة قبل كل تحديث
- جدار ناري وتحديثات أمان تلقائية

كل هيدا بيعملو سكربت واحد (`deploy/setup-server.sh`). إنت بس بتنسخ أوامر.

---

## الخطوة 0: قبل ما تبلّش

- [ ] التطبيق شغّال عندك بلا أخطاء، **وكل الـ Migrations معمولين** (آخر وحدة `AddImportAliases`).
      إذا في تغيير بالجداول ما إلو Migration، التطبيق ما بيشتغل على السيرفر.
- [ ] Windows 10 أو 11 (فيه `ssh` و `scp` و `tar` جاهزين).
- [ ] بطاقة دفع (Visa/Mastercard) أو PayPal لـ Hetzner.
- [ ] (منصوح فيه) **دومين**، مثلاً `orders.yourcompany.com`. بلا دومين التطبيق بيشتغل بس بلا HTTPS (مش آمن لكلمات السر).

---

## الخطوة 1: مفتاح SSH (مرّة وحدة على الكمبيوتر)

المفتاح بيخلّيك تفوت عالسيرفر بلا كلمة سر، وأأمن بكتير.

افتح **PowerShell** واكتب:

```powershell
ssh-keygen -t ed25519
```

كبّس Enter على كل الأسئلة (فيك تحط كلمة سر للمفتاح إذا بدك). بعدين:

```powershell
Get-Content $env:USERPROFILE\.ssh\id_ed25519.pub
```

انسخ السطر اللي بيطلع (بيبلّش بـ `ssh-ed25519`). رح تحطّو بـ Hetzner.

> ⚠️ ملف `id_ed25519` (بلا `.pub`) هو المفتاح السرّي: لا تبعتو لحدا.

---

## الخطوة 2: السيرفر على Hetzner

1. اعمل حساب على **https://console.hetzner.com** (ممكن يطلبوا تأكيد هوية أو دفعة صغيرة أوّل مرّة).
2. **New Project** ← سمّيه `DeliveryTracker`.
3. **Add Server**:
   - **Location:** أوروبا، مثلاً **Helsinki** أو **Nuremberg** (الأقرب للبنان).
   - **Image:** **Ubuntu 24.04**.
   - **Type:** **Shared vCPU** ← **x86** (مش Arm) ← **Cost-Optimized** ← أصغر خطة (2 vCPU، 4 GB RAM).
   - **Networking:** خلّي **Public IPv4** و **IPv6** مفعّلين.
   - **SSH keys:** **Add SSH key** ← الصق السطر من الخطوة 1.
   - **Backups:** (اختياري، تقريباً +20% من السعر) نسخة كاملة للسيرفر كل يوم. منصوح فيه.
   - **Name:** `deliverytracker`.
4. **Create & Buy now**. بعد دقيقة بيطلع **IP** السيرفر (مثلاً `65.21.10.20`). احفظو.

---

## الخطوة 3: الدومين (إذا عندك)

بموقع الشركة اللي شاري منها الدومين، بالـ **DNS**، زيد:

| Type | Name | Value |
| --- | --- | --- |
| A | `orders` | IP السيرفر |

(بيصير `orders.yourcompany.com`). استنّى 5 لـ 30 دقيقة. لتتأكّد:

```powershell
nslookup orders.yourcompany.com
```

لازم يطلع IP السيرفر.

---

## الخطوة 4: أوّل دخول عالسيرفر

```powershell
ssh root@65.21.10.20
```

أوّل مرّة بيسألك `Are you sure you want to continue connecting?` ← اكتب `yes`.
إذا فتت، بيطلع `root@deliverytracker:~#`. اكتب `exit` لترجع.

---

## الخطوة 5: تجهيز السيرفر (مرّة وحدة، ~5 دقايق)

من فولدر المشروع على الكمبيوتر:

```powershell
cd C:\NaimFiles\claudProject\deliverytracker\DeliveryTracker-Phase1\DeliveryTracker
scp -r deploy root@65.21.10.20:/root/
ssh root@65.21.10.20 "bash /root/deploy/setup-server.sh orders.yourcompany.com you@email.com"
```

- غيّر الـ IP والدومين والإيميل (الإيميل لـ Let's Encrypt، بيبعتولك إذا في مشكلة بالشهادة).
- **بلا دومين:** `ssh root@65.21.10.20 "bash /root/deploy/setup-server.sh"`

آخر شي لازم تشوف: `خلص تجهيز السيرفر ✓`.

السكربت بيعمل قاعدة بيانات بكلمة سر قوية عشوائية، ومحفوظة بالسيرفر بس (`/etc/deliverytracker/env`)، مش بالكود.

---

## الخطوة 6: رفع التطبيق

```powershell
cd C:\NaimFiles\claudProject\deliverytracker\DeliveryTracker-Phase1\DeliveryTracker
.\deploy\publish.ps1 -Server 65.21.10.20
```

- أوّل مرّة إذا قلّك `running scripts is disabled`:
  `Set-ExecutionPolicy -Scope CurrentUser RemoteSigned` وأعد.
- بياخد كم دقيقة (بيعمل build ويرفع ~100 MB).
- آخر شي: `✓ التطبيق شغّال بالنسخة الجديدة.` و `✓ خلص`.

---

## الخطوة 7: افتح الموقع

- مع دومين: **https://orders.yourcompany.com**
- بلا دومين: **http://65.21.10.20**

بتطلع صفحة **«اعمل حساب المدير»** (قاعدة البيانات على السيرفر جديدة وفاضية). بعدين:

- [ ] الإعدادات: اسم الشركة، العملة، العمولة، المنطقة الزمنية (`Asia/Beirut`)، والمناطق.
- [ ] الدرايفرية.
- [ ] المستخدمين (الموظفين).
- [ ] جرّب من الموبايل.

---

## كل ما تعدّل شي بالكود

1. جرّبو عندك، واعمل Migration إذا غيّرت جداول.
2. ```powershell
   .\deploy\publish.ps1 -Server 65.21.10.20
   ```

بس. بياخد نسخة احتياطية قبل، وبيطبّق الـ Migrations لحالو.

---

## النسخ الاحتياطي

- كل يوم الساعة 3 الصبح، بـ `/var/backups/deliverytracker/` (آخر 14 يوم)، وقبل كل تحديث.
- **نزّل نسخة على الكمبيوتر** (منصوح فيه كل أسبوع، إذا السيرفر راح بتضل عندك):

  ```powershell
  scp "root@65.21.10.20:/var/backups/deliverytracker/*.sql.gz" C:\Backups\
  ```

- **رجّع نسخة** (بيمسح الموجود هلّق!):

  ```bash
  ssh root@65.21.10.20
  ls /var/backups/deliverytracker/
  systemctl stop deliverytracker
  gunzip < /var/backups/deliverytracker/delivery_tracker-2026-12-22_0300.sql.gz | mysql delivery_tracker
  systemctl start deliverytracker
  ```

---

## إذا في مشكلة

| بتشوف | شو تعمل |
| --- | --- |
| **502 Bad Gateway** | التطبيق مش شغّال. شوف السجل (تحت). |
| ما بيفتح أبداً | تأكّد من الـ IP، ومن الدومين بـ `nslookup`. |
| HTTPS ما زبط بالخطوة 5 | الدومين مش موجّه بعد. استنّى وأعد الخطوة 5 (آمن تعيدها). |
| `Permission denied (publickey)` | المفتاح بـ Hetzner مش نفس اللي بالكمبيوتر. |

أوامر مفيدة (بعد `ssh root@IP`):

```bash
systemctl status deliverytracker          # شغّال؟
journalctl -u deliverytracker -n 100      # آخر 100 سطر من السجل
journalctl -u deliverytracker -f          # السجل مباشر (Ctrl+C للخروج)
systemctl restart deliverytracker         # إعادة تشغيل
tail -n 20 /var/log/deliverytracker-backup.log   # النسخ الاحتياطي
```

إذا علقت، ابعتلي آخر سطور السجل.

---

## شو بالفولدر `deploy`

| ملف | شو بيعمل |
| --- | --- |
| `setup-server.sh` | تجهيز السيرفر مرّة وحدة (برامج، قاعدة بيانات، جدار ناري، HTTPS، نسخ احتياطي). |
| `publish.ps1` | من Windows: build + رفع + تبديل النسخة. |
| `deploy-release.sh` | على السيرفر: نسخة احتياطية، تبديل الملفات، تشغيل (بيشغّلو `publish.ps1`). |
| `backup.sh` | نسخة احتياطية من MySQL (يومياً + قبل كل تحديث). |
| `deliverytracker.service` | خدمة systemd: التطبيق بيشتغل لحالو وبيرجع إذا وقع. |
| `nginx-site.conf` | nginx قدّام التطبيق (مع WebSockets لـ Blazor). |
