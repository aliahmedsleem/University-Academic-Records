# University Academic Records — UARMS

نظام سجلات أكاديمية جامعية يعمل كتطبيق سطح مكتب شبكي للـ Windows باستخدام C# و.NET 10 وWPF وASP.NET Core.
النسخة السابقة (Flask/React) محفوظة في `archive/flask-react-2026-12-21`.

## الحالة الحالية
- واجهة عربية RTL تعمل بكامل حجم الشاشة، قابلة لتغيير الحجم، مع شاشة دخول وإدارة حسابات.
- الخادم هو الطرف الوحيد المتصل بقاعدة البيانات. SQLite لنسخة التطوير وSQL Server متاح بإعداد الاتصال.
- صلاحيات مدير النظام، شعبة التسجيل، اللجنة الامتحانية، ومشاهدة فقط. إدارة الحسابات محصورة بمدير النظام.
- كلمات المرور لا تخزن كنص صريح، وتُنشأ أول بيانات المدير من وحدة التحكم المحلية دون كلمة افتراضية في المستودع.
- الفروع والأقسام والطلبة وربط الحسابات بالفروع ورفع قوائم الأسماء عبر معاينة Excel دون اعتماد درجات رسمية.
- التفاصيل والصلاحيات: [سير العمل الأكاديمي](docs/academic-workflow.md). لا توجد بعد وظائف اعتماد الدرجات أو الترحيل الإنتاجي.

## تنصيب نسخة Windows

حزم العميل والسيرفر المستقلة متوفرة من GitHub Releases/Actions بعد نجاح الاختبارات. راجع [دليل التنصيب الشبكي](docs/windows-installation.md). نسخة تجربة وليست اعتماداً إنتاجياً بعد.

## التشغيل لأول مرة (Windows / PowerShell)

```powershell
dotnet restore UARMS.slnx
dotnet build UARMS.slnx
dotnet test tests/UARMS.Tests/UARMS.Tests.csproj
dotnet dev-certs https --trust
dotnet run --project src/UARMS.Server --launch-profile https -- --initialize-admin
```

أدخل اسم المدير (الافتراضي admin عند الضغط على Enter) وكلمة مرور من اختيارك (12 حرفاً على الأقل، تشمل حرفاً كبيراً وصغيراً ورقماً ورمزاً) وأكدها.
كلمة المرور لا تظهر أثناء الكتابة. الأمر يرفض تغيير أي مدير موجود.
ثم شغّل الخادم:

```powershell
dotnet run --project src/UARMS.Server --launch-profile https
```

افتح نافذة ثانية:

```powershell
dotnet run --project src/UARMS.Desktop
```

عنوان التطوير الافتراضي `https://localhost:7243`؛ سجل دخولك بحساب المدير الذي أنشأته.
من إدارة المستخدمين يمكنك إنشاء حسابات تجريبية وتحديد صلاحياتها.

## التحقق من SQL Server

```powershell
Get-Service -Name 'MSSQL*' -ErrorAction SilentlyContinue
Get-Command sqllocaldb -ErrorAction SilentlyContinue
```

لا يشترط SQL Server لاختبار هذه المرحلة. إذا كان مثبّتاً، راجع [إعداد قاعدة البيانات](docs/database.md).
القواعد التجريبية ليست بيانات رسمية ولا يجب نشرها أو رفعها إلى GitHub. قراءة [المعمارية](docs/architecture.md) ومستند قاعدة البيانات ضرورية قبل النشر.
