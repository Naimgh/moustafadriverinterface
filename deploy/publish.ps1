# =====================================================================
#  رفع نسخة جديدة على السيرفر (من الكمبيوتر عندك، PowerShell)
#
#     cd C:\NaimFiles\claudProject\deliverytracker\DeliveryTracker-Phase1\DeliveryTracker
#     .\deploy\publish.ps1 -Server 1.2.3.4
#
#  بيعمل build لـ Linux، بيرفع الملف، وبيبدّل النسخة على السيرفر (مع نسخة احتياطية قبل).
#  أوّل مرّة بس: إذا قلّك "running scripts is disabled" شغّل:
#     Set-ExecutionPolicy -Scope CurrentUser RemoteSigned
# =====================================================================
param(
    [Parameter(Mandatory = $true)] [string] $Server,
    [string] $User = "root"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root "src\DeliveryTracker.Web\DeliveryTracker.Web.csproj"
$out = Join-Path $root "publish\linux-x64"
$archive = Join-Path $root "publish\deliverytracker-release.tar.gz"

Write-Host "==> Build للـ Linux (self-contained: ما بدّو .NET على السيرفر)" -ForegroundColor Cyan
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
dotnet publish $project -c Release -r linux-x64 --self-contained true -o $out
if ($LASTEXITCODE -ne 0) { throw "الـ build ما زبط" }

# إعدادات الكمبيوتر المحلي (فيها كلمة سر MySQL عندك) ما بتطلع على السيرفر
Get-ChildItem $out -Filter "appsettings.Development*.json" | Remove-Item -Force

Write-Host "==> ضغط الملفات" -ForegroundColor Cyan
if (Test-Path $archive) { Remove-Item $archive -Force }
tar -czf $archive -C $out .
if ($LASTEXITCODE -ne 0) { throw "الضغط ما زبط" }

Write-Host "==> رفع على $Server" -ForegroundColor Cyan
scp $archive "${User}@${Server}:/tmp/deliverytracker-release.tar.gz"
if ($LASTEXITCODE -ne 0) { throw "الرفع ما زبط" }

Write-Host "==> تبديل النسخة على السيرفر" -ForegroundColor Cyan
ssh "${User}@${Server}" "/opt/deliverytracker/deploy-release.sh /tmp/deliverytracker-release.tar.gz"
if ($LASTEXITCODE -ne 0) { throw "التبديل على السيرفر ما زبط (شوف الرسالة فوق)" }

Write-Host "✓ خلص. افتح الموقع وجرّب." -ForegroundColor Green
